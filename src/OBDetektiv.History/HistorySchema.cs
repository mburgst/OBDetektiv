using System.Globalization;
using Microsoft.Data.Sqlite;

namespace OBDetektiv.History;

internal static class HistorySchema
{
    public const int Original=1, WithReferences=2, WithVisits=3, WithVisitVersions=4, WithManeuverChecks=5;

    public static int Version(SqliteConnection connection,SqliteTransaction? transaction=null)
    {
        using var command=connection.CreateCommand();
        command.Transaction=transaction;
        command.CommandText="PRAGMA user_version";
        return Convert.ToInt32(command.ExecuteScalar(),CultureInfo.InvariantCulture);
    }

    public static bool IsSupported(int version)=>version is Original or WithReferences or WithVisits or WithVisitVersions or WithManeuverChecks;

    public static void Initialize(SqliteConnection connection,SqliteTransaction? transaction=null)
        =>ExecuteResource(connection,transaction,"schema.sql");

    public static void EnableReferences(SqliteConnection connection,SqliteTransaction transaction)
    {
        if (Version(connection, transaction) is WithReferences or WithVisits or WithVisitVersions or WithManeuverChecks) return;
        RequireKnown(connection,Original,transaction);
        ExecuteResource(connection,transaction,"schema-v1-to-v2.sql");
    }

    // Migrate on the first visit save, in the same transaction as the write.
    public static void EnableVisits(SqliteConnection connection, SqliteTransaction transaction)
    {
        int version = Version(connection, transaction);
        if (version >= WithVisitVersions) return;
        if (version < WithVisits)
        {
            EnableReferences(connection, transaction);
            RequireKnown(connection, WithReferences, transaction);
            ExecuteResource(connection, transaction, "schema-v2-to-v3.sql");
        }
        RequireKnown(connection, WithVisits, transaction);
        ExecuteResource(connection, transaction, "schema-v3-to-v4.sql");
    }

    public static void EnableManeuverChecks(SqliteConnection connection, SqliteTransaction transaction)
    {
        if (Version(connection, transaction) == WithManeuverChecks) return;
        EnableVisits(connection, transaction);
        RequireKnown(connection, WithVisitVersions, transaction);
        ExecuteResource(connection, transaction, "schema-v4-to-v5.sql");
    }

    public static void RequireKnown(SqliteConnection connection,int version,SqliteTransaction? transaction=null)
    {
        if(!IsSupported(version))throw new InvalidDataException("Nicht unterstütztes Datenbankschema.");
        using var reference=new SqliteConnection("Data Source=:memory:;Foreign Keys=True;Pooling=False");
        reference.Open();
        Initialize(reference);
        if (version >= WithReferences) ExecuteResource(reference, null, "schema-v1-to-v2.sql");
        if (version >= WithVisits) ExecuteResource(reference, null, "schema-v2-to-v3.sql");
        if (version >= WithVisitVersions) ExecuteResource(reference, null, "schema-v3-to-v4.sql");
        if (version >= WithManeuverChecks) ExecuteResource(reference, null, "schema-v4-to-v5.sql");
        if(!Definition(connection,transaction).SequenceEqual(Definition(reference,null)))
            throw new InvalidDataException("Unbekannte Datenbankstruktur.");
    }

    private static string[] Definition(SqliteConnection connection,SqliteTransaction? transaction)
    {
        using var command=connection.CreateCommand();
        command.Transaction=transaction;
        command.CommandText="SELECT type,name,tbl_name,sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type,name";
        using var reader=command.ExecuteReader();
        var rows=new List<string>();
        while(reader.Read())rows.Add(string.Join("\n",reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.IsDBNull(3)?"":reader.GetString(3)));
        return rows.ToArray();
    }

    private static void ExecuteResource(SqliteConnection connection,SqliteTransaction? transaction,string file)
    {
        using var stream=typeof(HistorySchema).Assembly.GetManifestResourceStream("OBDetektiv.History."+file)
            ??throw new InvalidOperationException("Datenbankschema fehlt.");
        using var reader=new StreamReader(stream);
        using var command=connection.CreateCommand();
        command.Transaction=transaction;
        command.CommandText=reader.ReadToEnd();
        command.ExecuteNonQuery();
    }
}
