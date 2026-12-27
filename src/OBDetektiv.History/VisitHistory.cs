using Microsoft.Data.Sqlite;
using OBDetektiv.Core;

namespace OBDetektiv.History;

public sealed record VisitIndex(Guid Id, string? ProfileId, DateTimeOffset Started, DateTimeOffset SavedUtc,
    long Revision, VisitOrigin Origin, string Vehicle)
{
    public long? RestoredFrom { get; init; }
    public string VersionDisplay => $"Stand {Revision} · {SavedUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss}" +
        (RestoredFrom is { } source ? $" · aus Stand {source}" : "");
    public string Display => $"{Started.ToLocalTime():dd.MM.yyyy HH:mm} · {VinMask.Apply(Vehicle)} · " +
        $"{VisitSnapshot.OriginText(Origin)} · {Id.ToString("N")[..8]} · Stand {Revision}";
}

public sealed record StoredVisit(VisitIndex Index, VisitSnapshot Snapshot);

public sealed partial class HistoryStore
{
    private const string VisitColumns = "id, vehicle_id, started_utc, saved_utc, revision, origin, vehicle_label";

    private static string CurrentColumns(int schema) =>
        VisitColumns + (schema >= HistorySchema.WithVisitVersions ? ", restored_from" : ", NULL");

    private static VisitIndex ReadIndex(SqliteDataReader row)
    {
        if (!Guid.TryParseExact(row.GetString(0), "N", out var id) || id == Guid.Empty ||
            !Enum.TryParse<VisitOrigin>(row.GetString(5), out var origin) || !Enum.IsDefined(origin) ||
            row.GetInt64(4) <= 0 || row.GetString(6).Length > VisitReport.MaxVehicle)
            throw new InvalidDataException("Ungültiger Termineintrag.");
        return new(id, row.IsDBNull(1) ? null : Key(row.GetString(1)), Date(row.GetString(2)),
            Date(row.GetString(3)), row.GetInt64(4), origin, row.GetString(6))
            { RestoredFrom = row.IsDBNull(7) ? null : row.GetInt64(7) };
    }

    // Listing a profile never creates or upgrades a database or reads a recording.
    public IReadOnlyList<VisitIndex> Visits(string? profileId)
    {
        if (!File.Exists(DatabasePath)) return [];
        using var connection = Open(create: false);
        int schema = HistorySchema.Version(connection);
        if (schema < HistorySchema.WithVisits) return [];
        using var query = Command(connection, $"""
            SELECT {CurrentColumns(schema)} FROM visits WHERE vehicle_id IS $profile ORDER BY saved_utc DESC, id
            """, ("$profile", profileId == null ? null : Key(profileId)));
        return ReadIndices(query);
    }

    private static List<VisitIndex> ReadIndices(SqliteCommand query)
    {
        using var reader = query.ExecuteReader();
        var result = new List<VisitIndex>();
        while (reader.Read()) result.Add(ReadIndex(reader));
        return result;
    }

    public StoredVisit LoadVisit(Guid id, string? profileId, long? revision = null)
    {
        if (revision is < 1) throw new ArgumentOutOfRangeException(nameof(revision));
        using var connection = Open(create: false);
        using var transaction = connection.BeginTransaction(deferred: true);
        int schema = HistorySchema.Version(connection, transaction);
        if (schema < HistorySchema.WithVisits)
            throw new InvalidDataException("Noch keine gespeicherten Termine vorhanden.");
        var stored = ReadCurrent(transaction, schema, id, profileId, revision);
        if (stored == null && revision is { } number && schema >= HistorySchema.WithVisitVersions)
            stored = ReadVersion(transaction, id, profileId, number);
        if (stored is not { } row) throw new InvalidDataException("Kein lesbarer Termin für dieses Profil gefunden.");
        transaction.Commit();
        return DecodeVisit(row.Index, row.Payload);
    }

    private static (VisitIndex Index, byte[] Payload)? ReadCurrent(
        SqliteTransaction transaction, int schema, Guid id, string? profileId, long? revision)
    {
        using var query = Command(transaction.Connection!, $"""
            SELECT {CurrentColumns(schema)}, payload FROM visits
            WHERE id=$id AND vehicle_id IS $profile AND ($revision IS NULL OR revision=$revision)
              AND typeof(payload)='blob' AND length(payload) BETWEEN 1 AND $limit
            """, ("$id", id.ToString("N")), ("$profile", profileId == null ? null : Key(profileId)),
            ("$revision", revision), ("$limit", VisitCodec.MaxBytes));
        query.Transaction = transaction;
        using var reader = query.ExecuteReader();
        return reader.Read() ? (ReadIndex(reader), reader.GetFieldValue<byte[]>(8)) : null;
    }

    private static StoredVisit DecodeVisit(VisitIndex index, byte[] payload)
    {
        var visit = VisitCodec.Decode(payload);
        if (visit.Id != index.Id || visit.ProfileId != index.ProfileId || visit.Started != index.Started ||
            visit.Origin != index.Origin || visit.Vehicle != index.Vehicle)
            throw new InvalidDataException("Termin und gespeicherte Zuordnung widersprechen sich.");
        return new(index, visit);
    }

    private static InvalidOperationException VisitConflict() =>
        new("Der gespeicherte Stand hat sich geändert. Lokale Änderungen bleiben im geöffneten Termin.");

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

        var saved = WriteVisit(transaction, snapshot, bytes, expectedRevision);
        transaction.Commit();
        return saved;
    }

    private static VisitIndex WriteVisit(SqliteTransaction transaction, VisitSnapshot snapshot, byte[] bytes,
        long expectedRevision, long? restoredFrom = null)
    {
        if (expectedRevision != 0) ArchiveCurrent(transaction, snapshot.Id, snapshot.ProfileId, expectedRevision);
        var now = DateTimeOffset.UtcNow;
        long revision = checked(expectedRevision + 1);
        // An update cannot reassign a visit, recreate a removed one or overwrite another window's changes.
        string sql = expectedRevision == 0 ? """
            INSERT INTO visits(id, vehicle_id, started_utc, saved_utc, revision, origin, vehicle_label, payload, restored_from)
            VALUES($id, $profile, $started, $now, $revision, $origin, $label, $bytes, $source)
            ON CONFLICT(id) DO NOTHING
            """ : """
            UPDATE visits SET saved_utc=$now, revision=$revision, origin=$origin, vehicle_label=$label, payload=$bytes, restored_from=$source
            WHERE id=$id AND vehicle_id IS $profile AND started_utc=$started AND revision=$revision-1
              AND (origin='Empty' OR origin=$origin OR $source IS NOT NULL)
            """;
        using var command = Command(transaction.Connection!, sql,
            ("$id", snapshot.Id.ToString("N")), ("$profile", snapshot.ProfileId), ("$started", Utc(snapshot.Started)),
            ("$now", Utc(now)), ("$revision", revision), ("$origin", snapshot.Origin.ToString()),
            ("$label", snapshot.Vehicle), ("$bytes", bytes), ("$source", restoredFrom));
        command.Transaction = transaction;
        if (command.ExecuteNonQuery() != 1)
            throw VisitConflict();
        return new(snapshot.Id, snapshot.ProfileId, snapshot.Started, now, revision, snapshot.Origin, snapshot.Vehicle)
            { RestoredFrom = restoredFrom };
    }
}
