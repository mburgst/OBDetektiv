using Microsoft.Data.Sqlite;
using OBDetektiv.Core;

namespace OBDetektiv.History;

public sealed record VisitIndex(Guid Id, string? ProfileId, DateTimeOffset Started, DateTimeOffset SavedUtc,
    long Revision, VisitOrigin Origin, string Vehicle)
{
    public string Display => $"{Started.ToLocalTime():dd.MM.yyyy HH:mm} · {VinMask.Apply(Vehicle)} · " +
        $"{VisitSnapshot.OriginText(Origin)} · {Id.ToString("N")[..8]} · Stand {Revision}";
}

public sealed record StoredVisit(VisitIndex Index, VisitSnapshot Snapshot);

public sealed partial class HistoryStore
{
    private const string VisitColumns = "id, vehicle_id, started_utc, saved_utc, revision, origin, vehicle_label";

    private static VisitIndex ReadIndex(SqliteDataReader row)
    {
        if (!Guid.TryParseExact(row.GetString(0), "N", out var id) || id == Guid.Empty ||
            !Enum.TryParse<VisitOrigin>(row.GetString(5), out var origin) || !Enum.IsDefined(origin) ||
            row.GetInt64(4) <= 0 || row.GetString(6).Length > VisitReport.MaxVehicle)
            throw new InvalidDataException("Ungültiger Termineintrag.");
        return new(id, row.IsDBNull(1) ? null : Key(row.GetString(1)), Date(row.GetString(2)),
            Date(row.GetString(3)), row.GetInt64(4), origin, row.GetString(6));
    }

    // Listing a profile never creates or upgrades a database or reads a recording.
    public IReadOnlyList<VisitIndex> Visits(string? profileId)
    {
        if (!File.Exists(DatabasePath)) return [];
        using var connection = Open(create: false);
        if (HistorySchema.Version(connection) < HistorySchema.WithVisits) return [];
        using var query = Command(connection, $"""
            SELECT {VisitColumns} FROM visits WHERE vehicle_id IS $profile ORDER BY saved_utc DESC, id
            """, ("$profile", profileId == null ? null : Key(profileId)));
        using var reader = query.ExecuteReader();
        var result = new List<VisitIndex>();
        while (reader.Read()) result.Add(ReadIndex(reader));
        return result;
    }

    public StoredVisit LoadVisit(Guid id, string? profileId)
    {
        using var connection = Open(create: false);
        if (HistorySchema.Version(connection) < HistorySchema.WithVisits)
            throw new InvalidDataException("Noch keine gespeicherten Termine vorhanden.");
        using var query = Command(connection, $"""
            SELECT {VisitColumns}, payload FROM visits
            WHERE id=$id AND vehicle_id IS $profile AND typeof(payload)='blob' AND length(payload) BETWEEN 1 AND $limit
            """, ("$id", id.ToString("N")), ("$profile", profileId == null ? null : Key(profileId)), ("$limit", VisitCodec.MaxBytes));
        using var reader = query.ExecuteReader();
        if (!reader.Read()) throw new InvalidDataException("Kein lesbarer Termin für dieses Profil gefunden.");
        var index = ReadIndex(reader);
        var visit = VisitCodec.Decode(reader.GetFieldValue<byte[]>(7));
        if (visit.Id != index.Id || visit.ProfileId != index.ProfileId || visit.Started != index.Started ||
            visit.Origin != index.Origin || visit.Vehicle != index.Vehicle)
            throw new InvalidDataException("Termin und gespeicherte Zuordnung widersprechen sich.");
        return new(index, visit);
    }

    // As with other private history entries, removing a visit requires a successful backup.
    public bool DeleteVisit(Guid id, string? profileId, long expectedRevision)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(expectedRevision, 1);
        if (!Visits(profileId).Any(v => v.Id == id && v.Revision == expectedRevision)) return false;
        HistoryBackup.BeforeDeletion(DatabasePath);
        using var connection = Open(create: false);
        using var command = Command(connection, """
            DELETE FROM visits WHERE id=$id AND vehicle_id IS $profile AND revision=$revision
            """, ("$id", id.ToString("N")), ("$profile", profileId == null ? null : Key(profileId)), ("$revision", expectedRevision));
        return command.ExecuteNonQuery() == 1;
    }

    public VisitIndex SaveVisit(VisitSnapshot snapshot, long expectedRevision)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedRevision);
        var bytes = VisitCodec.Encode(snapshot);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        if (snapshot.ProfileId is { } profile) RequireVehicle(connection, profile, transaction);
        HistorySchema.EnableVisits(connection, transaction);

        var now = DateTimeOffset.UtcNow;
        long revision = checked(expectedRevision + 1);
        // An update cannot reassign a visit, recreate a removed one or overwrite another window's changes.
        string sql = expectedRevision == 0 ? """
            INSERT INTO visits(id, vehicle_id, started_utc, saved_utc, revision, origin, vehicle_label, payload)
            VALUES($id, $profile, $started, $now, $revision, $origin, $label, $bytes)
            ON CONFLICT(id) DO NOTHING
            """ : """
            UPDATE visits SET saved_utc=$now, revision=$revision, origin=$origin, vehicle_label=$label, payload=$bytes
            WHERE id=$id AND vehicle_id IS $profile AND started_utc=$started AND revision=$revision-1
              AND (origin='Empty' OR origin=$origin)
            """;
        using var command = Command(connection, sql,
            ("$id", snapshot.Id.ToString("N")), ("$profile", snapshot.ProfileId), ("$started", Utc(snapshot.Started)),
            ("$now", Utc(now)), ("$revision", revision), ("$origin", snapshot.Origin.ToString()),
            ("$label", snapshot.Vehicle), ("$bytes", bytes));
        command.Transaction = transaction;
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Der gespeicherte Stand hat sich geändert. Lokale Änderungen bleiben im geöffneten Termin.");
        transaction.Commit();
        return new(snapshot.Id, snapshot.ProfileId, snapshot.Started, now, revision, snapshot.Origin, snapshot.Vehicle);
    }
}
