using OBDetektiv.Core;

namespace OBDetektiv.History;

public sealed record CruiseGuideInfo(string ProfileId, string Basis, long Revision, DateTimeOffset UpdatedAt, string Title)
{
    public string Display => $"{UpdatedAt.ToLocalTime():dd.MM.yyyy HH:mm} · {Title}";
}

public sealed record StoredCruiseGuide(CruiseGuideInfo Info, byte[] Snapshot, string Answers);

public sealed partial class HistoryStore : ICruiseGuideHistory
{
    private const int MaxGuideBytes = 50 * 1024 * 1024;

    public IEnumerable<GraGuideSource> EarlierCruiseGuides(string profileId, string basis)
    {
        using var connection = Open(create: false);
        if (HistorySchema.Version(connection) < HistorySchema.WithCruiseGuides) yield break;
        using var command = Command(connection, """
            SELECT basis, answers, length(snapshot), snapshot FROM cruise_guides
            WHERE vehicle_id=$id AND basis<>$basis AND updated_utc < COALESCE(
                (SELECT updated_utc FROM cruise_guides WHERE vehicle_id=$id AND basis=$basis), '9999')
            ORDER BY updated_utc DESC, basis LIMIT 33
            """, ("$id", Key(profileId)), ("$basis", Basis(basis)));
        using var row = command.ExecuteReader();
        while (row.Read())
        {
            if (row[0] is string key && row[1] is string { Length: <= 256 } answers &&
                row[2] is long and > 0 and <= MaxGuideBytes && row[3] is byte[] snapshot)
                yield return new(key, snapshot, answers);
            else
                yield return new("", [], "");
        }
    }

    public IReadOnlyList<CruiseGuideInfo> CruiseGuides(string profileId)
    {
        string id = Key(profileId);
        using var connection = Open(create: false);
        if (HistorySchema.Version(connection) < HistorySchema.WithCruiseGuides) return [];
        using var command = Command(connection, """
            SELECT basis, revision, updated_utc, title FROM cruise_guides
            WHERE vehicle_id=$id ORDER BY updated_utc DESC, basis
            """, ("$id", id));
        using var rows = command.ExecuteReader();
        var result = new List<CruiseGuideInfo>();
        while (rows.Read())
        {
            if (rows[1] is not long revision || revision < 1)
                throw new InvalidDataException("Ungültige Version der Tempomatprüfung.");
            result.Add(new(id, Basis(rows.GetString(0)), revision, Date(rows.GetString(2)), Text(rows.GetString(3), 100)));
        }
        return result;
    }

    public StoredCruiseGuide LoadCruiseGuide(string profileId, string basis)
    {
        string id = Key(profileId);
        using var connection = Open(create: false);
        using var command = Command(connection, """
            SELECT revision, updated_utc, title, answers, length(snapshot), snapshot FROM cruise_guides
            WHERE vehicle_id=$id AND basis=$basis
            """, ("$id", id), ("$basis", Basis(basis)));
        using var row = command.ExecuteReader();
        if (!row.Read()) throw new InvalidDataException("Keine passende Tempomatprüfung für dieses Profil.");
        if (row[0] is not long revision || revision < 1 || row[3] is not string { Length: <= 256 } answers ||
            row.GetInt64(4) is < 1 or > MaxGuideBytes || row[5] is not byte[] snapshot)
            throw new InvalidDataException("Ungültiger Prüfverlauf.");
        return new(new(id, basis, revision, Date(row.GetString(1)), Text(row.GetString(2), 100)), snapshot, answers);
    }

    public CruiseGuideInfo SaveCruiseGuide(string profileId, string basis, string title, string answers,
        long expectedRevision, byte[]? initialSnapshot)
    {
        string id = Key(profileId);
        title = Text(title, 100);
        if (answers.Length > 256 || expectedRevision < 0 ||
            (expectedRevision == 0 ? initialSnapshot is not { Length: > 0 and <= MaxGuideBytes } : initialSnapshot != null))
            throw new InvalidDataException("Ungültiger Prüfverlauf.");
        var now = DateTimeOffset.UtcNow;
        using var connection = Open(create: false);
        using var transaction = connection.BeginTransaction();
        RequireVehicle(connection, id, transaction);
        HistorySchema.EnableCruiseGuides(connection, transaction);
        string sql = expectedRevision == 0 ? """
            INSERT INTO cruise_guides(vehicle_id,basis,revision,updated_utc,title,snapshot,answers)
            VALUES($id,$basis,1,$now,$title,$snapshot,$answers)
            ON CONFLICT(vehicle_id,basis) DO NOTHING
            """ : """
            UPDATE cruise_guides SET revision=revision+1, updated_utc=$now, answers=$answers
            WHERE vehicle_id=$id AND basis=$basis AND revision=$expected
            """;
        using var command = Command(connection, sql, ("$id", id), ("$basis", Basis(basis)),
            ("$now", Utc(now)), ("$answers", answers));
        command.Transaction = transaction;
        if (initialSnapshot != null)
        {
            command.Parameters.AddWithValue("$title", title);
            command.Parameters.AddWithValue("$snapshot", initialSnapshot);
        }
        else command.Parameters.AddWithValue("$expected", expectedRevision);
        var saved = new CruiseGuideInfo(id, basis, checked(expectedRevision + 1), now, title);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Der Prüfverlauf wurde inzwischen geändert. Bitte den gespeicherten Stand erneut öffnen.");
        transaction.Commit();
        return saved;
    }

    private static string Basis(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitUpper)
        ? value : throw new InvalidDataException("Ungültige Prüfgrundlage.");
}
