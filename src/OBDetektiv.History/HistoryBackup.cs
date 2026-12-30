using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace OBDetektiv.History;

public record BackupReceipt(string Path,long Bytes,string Sha256,int SchemaVersion,string Privacy);
public record BackupInspection(int SchemaVersion,string Integrity,string Privacy);

// Snapshot the SQLite database, not its individual files (which may have WAL data).
// Never restore over an active or existing database. No vehicle access.
public static class HistoryBackup
{
    private static SqliteConnection Open(string path,SqliteOpenMode mode)
    {
        var c=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Mode=mode,Pooling=false,ForeignKeys=true,DefaultTimeout=5}.ToString());
        try{c.Open();return c;}catch{c.Dispose();throw;}
    }
    // SQLite 3.55 skips CHECK expressions during integrity_check on a read-only
    // connection. Keep Verify read-only and use the same schema and snapshot.
    // Mirror the CHECKs from schema.sql through schema-v7-to-v8.sql. SQL NULL
    // is permitted by CHECK, e.g. for mileage, restored_from and minutes.
    private static void CheckStoredValues(SqliteCommand command, int version, bool readOnly)
    {
        void Require(string sql)
        {
            command.CommandText = sql;
            if (command.ExecuteScalar() != null)
                throw new InvalidDataException("SQLite-Integritätsprüfung fehlgeschlagen.");
        }

        // SQLite affinity can accept fractional numbers in INTEGER columns and blobs
        // in TEXT columns. Both verification and copying must reject rows the control
        // reader cannot consume, even when SQLite reports a successful integrity_check.
        if (version >= HistorySchema.WithMeasurementControls)
            Require("""
                SELECT 1 FROM measurement_controls
                WHERE typeof(context)<>'text' OR length(context)<>64
                    OR typeof(revision)<>'integer' OR revision<=0
                    OR typeof(frame)<>'integer' OR frame NOT BETWEEN 1 AND 3600
                    OR typeof(start_utc)<>'text' OR typeof(end_utc)<>'text' OR typeof(captured_utc)<>'text'
                    OR captured_utc NOT BETWEEN start_utc AND end_utc
                    OR typeof(channels)<>'text' OR length(channels) NOT BETWEEN 1 AND 512
                    OR typeof(pressure)<>'integer' OR pressure NOT IN (0,1) LIMIT 1
                """);
        if (version >= HistorySchema.WithCruiseGuides)
            Require("""
                SELECT 1 FROM cruise_guides
                WHERE typeof(basis)<>'text' OR length(basis)<>64 OR basis GLOB '*[^0-9A-F]*'
                    OR typeof(revision)<>'integer' OR revision<=0 OR typeof(updated_utc)<>'text'
                    OR typeof(title)<>'text' OR length(title) NOT BETWEEN 1 AND 100
                    OR typeof(snapshot)<>'blob' OR length(snapshot) NOT BETWEEN 1 AND 52428800
                    OR typeof(answers)<>'text' OR length(answers)>256 LIMIT 1
                """);
        if (!readOnly) return;

        Require("SELECT 1 FROM vehicles WHERE model_year NOT BETWEEN 1900 AND 2100 LIMIT 1");
        Require(version < HistorySchema.WithReferences
            ? "SELECT 1 FROM entries WHERE mileage_km<0 OR kind NOT IN ('telemetry','cruise','faults','maintenance') LIMIT 1"
            : "SELECT 1 FROM entries WHERE mileage_km<0 OR kind NOT IN ('telemetry','cruise','faults','maintenance','reference-scan') LIMIT 1");
        if (version < HistorySchema.WithVisits) return;
        Require("""
            SELECT 1 FROM visits WHERE revision<=0 OR origin NOT IN ('Empty','Example','Experimental','Import')
                OR length(payload) NOT BETWEEN 1 AND 16777216 LIMIT 1
            """);
        if (version < HistorySchema.WithVisitVersions) return;
        Require("""
            SELECT 1 FROM visits WHERE restored_from<=0 OR restored_from>=revision
            UNION ALL
            SELECT 1 FROM visit_versions WHERE revision<=0 OR origin NOT IN ('Empty','Example','Experimental','Import')
                OR restored_from<=0 OR restored_from>=revision OR size NOT BETWEEN 1 AND 16777216
                OR length(digest)<>32 OR length(blocks) NOT BETWEEN 32 AND 16416 OR length(blocks)%32<>0
            UNION ALL
            SELECT 1 FROM visit_blocks WHERE length(digest)<>32 OR length(data) NOT BETWEEN 1 AND 32768
            LIMIT 1
            """);
        if (version < HistorySchema.WithManeuverChecks) return;
        Require("""
            SELECT 1 FROM maneuver_checks WHERE length(basis)<>64 OR first_frame<=0 OR length(metric) NOT BETWEEN 1 AND 32
                OR higher NOT IN (0,1) OR length(cause) NOT BETWEEN 1 AND 64 OR length(note)>400
                OR outcome NOT IN ('Supports','Contradicts','Inconclusive') LIMIT 1
            """);
        if (version < HistorySchema.WithCountercheckSettings) return;
        Require("""
            SELECT 1 FROM countercheck_settings
            WHERE (minutes IS NOT NULL AND (typeof(minutes)<>'integer' OR minutes NOT BETWEEN 1 AND 1440))
                OR typeof(sources)<>'integer' OR sources NOT BETWEEN 0 AND 63 LIMIT 1
            """);
    }

    private static BackupInspection Inspect(SqliteConnection c, bool readOnly)
    {
        using var transaction=c.BeginTransaction(deferred:true);
        int version=HistorySchema.Version(c,transaction);
        HistorySchema.RequireKnown(c,version,transaction);
        using var cmd=c.CreateCommand();
        cmd.Transaction=transaction;
        cmd.CommandText="PRAGMA integrity_check";using(var r=cmd.ExecuteReader()){if(!r.Read()||r.GetString(0)!="ok"||r.Read())throw new InvalidDataException("SQLite-Integritätsprüfung fehlgeschlagen.");}
        cmd.CommandText="PRAGMA foreign_key_check";using(var r=cmd.ExecuteReader()){if(r.Read())throw new InvalidDataException("Fremdschlüsselprüfung fehlgeschlagen.");}
        CheckStoredValues(cmd, version, readOnly);
        transaction.Commit();
        return new(version,"ok","private-unencrypted; structural validation only");
    }
    public static BackupInspection Verify(string path)
    {
        using var c=Open(Path.GetFullPath(path),SqliteOpenMode.ReadOnly);return Inspect(c, readOnly:true);
    }
    internal static bool SamePath(string source,string destination,bool windows) =>
        string.Equals(source,destination,windows?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);

    internal static void RequireSingleFile(string? mode)
    {
        if(!string.Equals(mode,"delete",StringComparison.OrdinalIgnoreCase))
            throw new IOException("Backup konnte nicht in Einzeldatei-Modus gebracht werden.");
    }

    public static BackupReceipt Copy(string source,string destination)
    {
        source=Path.GetFullPath(source);destination=Path.GetFullPath(destination);
        if(SamePath(source,destination,OperatingSystem.IsWindows()))throw new IOException("Quelle und Ziel müssen unterschiedlich sein.");
        foreach(var suffix in new[]{"","-wal","-shm","-journal"})if(File.Exists(destination+suffix)||Directory.Exists(destination+suffix))throw new IOException("Ziel oder SQLite-Nebendatei existiert bereits.");
        if(!File.Exists(source))throw new FileNotFoundException("Quelldatenbank fehlt.");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        // Exclusive reservation; final rename uses no-overwrite semantics.
        using(File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
        try{
            int version;
            using(var src=Open(source,SqliteOpenMode.ReadOnly))using(var dst=Open(temp,SqliteOpenMode.ReadWrite)){
                src.BackupDatabase(dst);version=Inspect(dst, readOnly:false).SchemaVersion;
                // Ensure the copy is self-contained before closing and renaming.
                using var cmd=dst.CreateCommand();cmd.CommandText="PRAGMA journal_mode=DELETE";
                RequireSingleFile(Convert.ToString(cmd.ExecuteScalar()));
            }
            var size=new FileInfo(temp).Length;string hash;
            using(var f=File.OpenRead(temp))hash=Convert.ToHexString(SHA256.HashData(f));
            File.Move(temp,destination,false);
            return new(destination,size,hash,version,"private-unencrypted; do not share");
        }finally{foreach(var suffix in new[]{"","-wal","-shm","-journal"})if(File.Exists(temp+suffix))File.Delete(temp+suffix);}
    }
    public static BackupReceipt BeforeDeletion(string source)
    {
        var folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(source))!,"backups");
        return Copy(source,Path.Combine(folder,$"before-delete-{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}.db"));
    }
}
