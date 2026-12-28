using Microsoft.Data.Sqlite;
using OBDetektiv.History;

internal static class BackupConstraintChecks
{
    internal static void Verify(string root, Action<bool,string> check)
    {
        string path = Path.Combine(root,"schema-constraints.db");
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {DataSource=path,ForeignKeys=true,Pooling=false}.ToString());
        db.Open();
        using var command = db.CreateCommand();
        void Sql(string sql)
        {
            command.CommandText=sql;
            command.ExecuteNonQuery();
        }
        void Upgrade(Action<SqliteConnection,SqliteTransaction> migrate)
        {
            using var transaction = db.BeginTransaction();
            migrate(db,transaction);
            transaction.Commit();
        }
        void Reject(Action operation, string description)
        {
            try { operation(); }
            catch (InvalidDataException ex)
            {
                check(ex.Message.Contains("Integritätsprüfung"), description);
                return;
            }
            check(false, description);
        }
        void Refuse(string table,string invalid,string restore)
        {
            var version=HistorySchema.Version(db);
            check(HistoryBackup.Verify(path).SchemaVersion==version,"Valid structural backup v"+version);
            Sql("PRAGMA ignore_check_constraints=ON");
            try { Sql($"UPDATE {table} SET {invalid}"); }
            finally { Sql("PRAGMA ignore_check_constraints=OFF"); }
            var destination = Path.Combine(root, "rejected-backup.db");
            var value = $"{table} {invalid} (v{version})";
            Reject(() => HistoryBackup.Verify(path), "Read-only verification rejects " + value);
            Reject(() => HistoryBackup.Copy(path, destination), "Backup copy rejects " + value);
            check(!File.Exists(destination), "No invalid backup published for " + value);
            Sql($"UPDATE {table} SET {restore}");
            check(HistoryBackup.Verify(path).Integrity=="ok","Repaired test row in "+table);
        }
        HistorySchema.Initialize(db);
        Sql("""
            INSERT INTO vehicles VALUES('p','Example','Demo','?',1900,'?','');
            INSERT INTO entries VALUES('e','p','maintenance','','','',NULL,'','');
            """);
        Refuse("entries","kind='reference-scan'","kind='maintenance'");
        Upgrade(HistorySchema.EnableReferences);
        Sql("UPDATE entries SET kind='reference-scan'");
        Refuse("entries","mileage_km=-1","mileage_km=NULL");
        Upgrade(HistorySchema.EnableVisits);
        Sql("""
            INSERT INTO visits VALUES('t','p','','',2,'Example','',zeroblob(1),NULL);
            INSERT INTO visit_versions VALUES('t',1,'','Example','',NULL,1,zeroblob(32),zeroblob(32));
            INSERT INTO visit_blocks VALUES('t',zeroblob(32),zeroblob(1));
            """);
        Refuse("visits","revision=0","revision=2");
        Refuse("visits","payload=zeroblob(0)","payload=zeroblob(1)");
        Refuse("visits","origin='unknown'","origin='Example'");
        Refuse("visits","restored_from=2","restored_from=1");
        Refuse("visit_versions","blocks=zeroblob(33)","blocks=zeroblob(32)");
        Refuse("visit_versions","digest=zeroblob(31)","digest=zeroblob(32)");
        Refuse("visit_blocks","data=zeroblob(32769)","data=zeroblob(32768)");
        Upgrade(HistorySchema.EnableManeuverChecks);
        Sql("INSERT INTO maneuver_checks VALUES('t',hex(zeroblob(32)),1,'map',1,'test','Inconclusive','','')");
        Refuse("maneuver_checks","higher=2","higher=1");
        Refuse("maneuver_checks","outcome='unknown'","outcome='Contradicts'");
        Refuse("maneuver_checks","note=hex(zeroblob(201))","note=hex(zeroblob(200))");
        Upgrade(HistorySchema.EnableCountercheckSettings);
        Sql("INSERT INTO countercheck_settings VALUES('p',NULL,0)");
        Refuse("countercheck_settings","minutes=1.5","minutes=1440");
        Refuse("countercheck_settings","sources=64","sources=63");
        Upgrade(HistorySchema.EnableMeasurementControls);
        Sql("""
            INSERT INTO measurement_controls VALUES('p',hex(zeroblob(32)),'t',2,
                '2026-01-01T10:00:00Z','2026-01-01T11:00:00Z',1,'2026-01-01T10:00:00Z','map',0);
            """);
        Refuse("measurement_controls","context='short'","context=hex(zeroblob(32))");
        Refuse("measurement_controls","context=zeroblob(64)","context=hex(zeroblob(32))");
        Refuse("measurement_controls","revision=0","revision=1");
        Refuse("measurement_controls","revision=1.5","revision=1");
        Refuse("measurement_controls","frame=0","frame=3600");
        Refuse("measurement_controls","frame=3601","frame=1");
        Refuse("measurement_controls","frame=1.5","frame=1");
        Refuse("measurement_controls","end_utc=zeroblob(1)","end_utc='2026-01-01T11:00:00Z'");
        Refuse("measurement_controls","captured_utc='2026-01-01T09:59:59Z'","captured_utc=end_utc");
        Refuse("measurement_controls","captured_utc='2026-01-01T11:00:01Z'","captured_utc=start_utc");
        Refuse("measurement_controls","channels=''","channels=hex(zeroblob(256))");
        Refuse("measurement_controls","channels=zeroblob(3)","channels='map'");
        Refuse("measurement_controls","channels=hex(zeroblob(257))","channels='map'");
        Refuse("measurement_controls","pressure=2","pressure=1");
    }
}
