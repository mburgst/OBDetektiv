using Microsoft.Data.Sqlite;
using OBDetektiv.Core;

namespace OBDetektiv.History;

public sealed partial class HistoryStore
{
    public CountercheckResources GetCountercheckResources(string profileId)
    {
        string id = Key(profileId);
        using var connection = Open(create: false);
        using var transaction = connection.BeginTransaction(deferred: true);
        RequireVehicle(connection, id, transaction);
        return ReadResources(transaction, id);
    }

    public void SaveCountercheckResources(string profileId, CountercheckResources resources, CountercheckResources expected)
    {
        string id = Key(profileId);
        resources.Validate();
        using var connection = Open(create: false);
        using var transaction = connection.BeginTransaction();
        RequireVehicle(connection, id, transaction);
        var current = ReadResources(transaction, id);
        if (current == resources) return;
        if (current != expected)
            throw new InvalidOperationException("Die Gegenproben-Einstellungen wurden geändert. Bitte den Vergleich erneut öffnen.");

        HistorySchema.EnableCountercheckSettings(connection, transaction);
        bool reset = resources == new CountercheckResources();
        string sql = reset ? "DELETE FROM countercheck_settings WHERE vehicle_id=$id" : """
            INSERT INTO countercheck_settings(vehicle_id,minutes,sources) VALUES($id,$minutes,$sources)
            ON CONFLICT(vehicle_id) DO UPDATE SET minutes=excluded.minutes, sources=excluded.sources
            """;
        using var command = Command(connection, sql, ("$id", id));
        command.Transaction = transaction;
        if (!reset)
        {
            command.Parameters.AddWithValue("$minutes", (object?)resources.Minutes ?? DBNull.Value);
            command.Parameters.AddWithValue("$sources", (int)resources.Available);
        }
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static CountercheckResources ReadResources(SqliteTransaction transaction, string? profileId)
    {
        var connection = transaction.Connection!;
        if (profileId == null || HistorySchema.Version(connection, transaction) < HistorySchema.WithCountercheckSettings)
            return new();
        using var query = Command(connection,
            "SELECT minutes,sources FROM countercheck_settings WHERE vehicle_id=$id", ("$id", Key(profileId)));
        query.Transaction = transaction;
        using var reader = query.ExecuteReader();
        if (!reader.Read()) return new();
        if (reader[0] is not (DBNull or long) || reader[1] is not long sources)
            throw new InvalidDataException("Ungültige Einstellungen für Gegenproben.");
        var result = new CountercheckResources(reader.IsDBNull(0) ? null : checked((int)reader.GetInt64(0)),
            (CountercheckSource)checked((int)sources));
        result.Validate();
        return result;
    }
}
