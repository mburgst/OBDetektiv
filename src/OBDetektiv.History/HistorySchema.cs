using System.Globalization;
using Microsoft.Data.Sqlite;

namespace OBDetektiv.History;

internal static class HistorySchema
{
    public const int Original=1, WithReferences=2, WithVisits=3, WithVisitVersions=4, WithManeuverChecks=5,
        WithCountercheckSettings=6, WithMeasurementControls=7, WithCruiseGuides=8;

    public static int Version(SqliteConnection connection,SqliteTransaction? transaction=null)
    {
        using var command=connection.CreateCommand();
        command.Transaction=transaction;
        command.CommandText="PRAGMA user_version";
        return Convert.ToInt32(command.ExecuteScalar(),CultureInfo.InvariantCulture);
    }

    public static bool IsSupported(int version) => version is >= Original and <= WithCruiseGuides;

    public static void Initialize(SqliteConnection connection,SqliteTransaction? transaction=null)
        =>ExecuteResource(connection,transaction,"schema.sql");

    public static void EnableReferences(SqliteConnection connection, SqliteTransaction transaction) =>
        EnableThrough(connection, transaction, WithReferences);

    public static void EnableVisits(SqliteConnection connection, SqliteTransaction transaction) =>
        EnableThrough(connection, transaction, WithVisitVersions);

    public static void EnableManeuverChecks(SqliteConnection connection, SqliteTransaction transaction) =>
        EnableThrough(connection, transaction, WithManeuverChecks);

    public static void EnableCountercheckSettings(SqliteConnection connection, SqliteTransaction transaction) =>
        EnableThrough(connection, transaction, WithCountercheckSettings);

    public static void EnableMeasurementControls(SqliteConnection connection, SqliteTransaction transaction) =>
        EnableThrough(connection, transaction, WithMeasurementControls);

    public static void EnableCruiseGuides(SqliteConnection connection, SqliteTransaction transaction) =>
        EnableThrough(connection, transaction, WithCruiseGuides);

    // Check the existing schema before upgrading in the transaction of the first write.
    private static void EnableThrough(SqliteConnection connection, SqliteTransaction transaction, int target)
    {
        int current = Version(connection, transaction);
        if (current >= target) return;
        RequireKnown(connection, current, transaction);
        Migrate(connection, transaction, current, target);
    }

    private static void Migrate(SqliteConnection connection, SqliteTransaction? transaction, int current, int target)
    {
        for (int version = current; version < target; version++)
            ExecuteResource(connection, transaction, $"schema-v{version}-to-v{version + 1}.sql");
    }

    public static void RequireKnown(SqliteConnection connection,int version,SqliteTransaction? transaction=null)
    {
        if(!IsSupported(version))throw new InvalidDataException("Nicht unterstütztes Datenbankschema.");
        using var reference=new SqliteConnection("Data Source=:memory:;Foreign Keys=True;Pooling=False");
        reference.Open();
        Initialize(reference);
        Migrate(reference, null, Original, version);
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
        while(reader.Read())rows.Add(DefinitionRow(reader));
        return rows.ToArray();
    }

    internal static string DefinitionRow(SqliteDataReader reader) =>
        string.Join("\n",reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.IsDBNull(3)?"":reader.GetString(3));

    internal static string ReadResource(string file)
    {
        using var stream=typeof(HistorySchema).Assembly.GetManifestResourceStream("OBDetektiv.History."+file)
            ??throw new InvalidOperationException("Datenbankschema fehlt.");
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void ExecuteResource(SqliteConnection connection,SqliteTransaction? transaction,string file)
    {
        using var command=connection.CreateCommand();
        command.Transaction=transaction;
        command.CommandText=ReadResource(file);
        command.ExecuteNonQuery();
    }
}
