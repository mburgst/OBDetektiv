using Microsoft.Data.Sqlite;
using OBDetektiv.Core;
using OBDetektiv.History;

internal static class VisitIntegrityChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action, string why)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,why); return; }
            throw new Exception("Unexpected acceptance: " + why);
        }
        var dir = Directory.CreateTempSubdirectory("OBDetektiv-visit-integrity-");
        try
        {
            var path=Path.Combine(dir.FullName,"fixture.db");
            var store=new HistoryStore(path);
            var visit=new VisitSnapshot(Guid.NewGuid(),null,DateTimeOffset.UnixEpoch,VisitOrigin.Empty,
                "","first","","","",null,"",null,null,null,null);
            check(store.VisitVersions(visit.Id,null).Count==0 && !File.Exists(path),"Listing never creates a visit database");
            var missing = new HistoryStore(Path.Combine(dir.FullName, "missing.db"));
            var id = Guid.NewGuid().ToString("N");
            var manual = DiagnosticDossier.NewCruise(SignalMatrix.Template, "unknown");
            Reject(() => missing.BindDossierVehicle(manual, id), "Binding requires an existing vehicle database");
            Reject(() => missing.AttachDossierReference(manual, id), "A reference needs an assigned case");
            Reject(() => missing.AttachDossierReference(manual with { VehicleProfileId = id }, id),
                "A reference cannot be loaded from a missing database");
            check(!File.Exists(missing.DatabasePath), "Failed associations do not create an empty database");
            var oldPath = Path.Combine(dir.FullName, "original.db");
            var old = new HistoryStore(oldPath);
            old.AddVehicle("test", "test", "test", 2010, "unknown");
            var before = File.ReadAllBytes(oldPath);
            check(old.VisitVersions(visit.Id, null).Count == 0, "Original history has no archived visits");
            Reject(() => old.LoadVisit(visit.Id, null), "Original history contains no visit payload");
            Reject(() => old.RestoreVisitVersion(visit.Id, null, 1, 2), "Cannot restore from the original history schema");
            check(File.ReadAllBytes(oldPath).SequenceEqual(before), "Visit queries do not migrate an old database");
            try { old.LoadVisit(visit.Id, null, 0); check(false, "Zero visit number"); }
            catch (ArgumentOutOfRangeException) { check(true, "Revision numbering starts at one"); }
            foreach (var number in new[] { 0, 2, 3 })
            {
                try { old.InspectVisitVersions(visit.Id, null, number, 2); check(false, "Invalid revision pair"); }
                catch (InvalidOperationException) { check(true, "Reject invalid comparison order " + number); }
                try { old.RestoreVisitVersion(visit.Id, null, number, 2); check(false, "Invalid restore target"); }
                catch (InvalidOperationException) { check(true, "Reject invalid restore order " + number); }
            }
            try { HistoryBackup.Copy(oldPath, oldPath); check(false, "Backup to same file"); }
            catch (IOException) { check(true, "Backup cannot replace its own source"); }
            foreach (var stamp in new[] { "2026-03-19T13:42:00.123", "2026-03-19T13:42:00+0100",
                "2026-03-19T13:42:00-11X00", "2026-02-31T12:00:00Z" })
                Reject(() => HistoryStore.ParseCapture(stamp), "Invalid capture time " + stamp);
            check(HistoryStore.ParseCapture("2026-03-19T13:42:00-04:00") ==
                HistoryStore.ParseCapture("2026-03-19T17:42:00Z"), "Explicit negative offset preserves the instant");
            store.SaveVisit(visit,0);
            store.SaveVisit(visit with { Notes="current" },1);

            // Simulate storage damage in this disposable fixture only. No PRAGMA applies to a reader.
            using var connection=new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=path, Pooling=false, ForeignKeys=false }.ToString());
            connection.Open();
            using var sql=connection.CreateCommand();
            void Execute(string statement)
            {
                sql.CommandText=statement;
                sql.ExecuteNonQuery();
            }
            Execute("PRAGMA ignore_check_constraints=ON");
            foreach (var (column,value) in new (string,object)[] {
                ("id","missing"), ("id",Guid.Empty.ToString("N")), ("origin","other"), ("origin","77"),
                ("revision",0L), ("vehicle_label",new string('x',VisitReport.MaxVehicle+1)) })
            {
                sql.CommandText="SELECT "+column+" FROM visits";
                object original=sql.ExecuteScalar()!;
                void Set(object entry)
                {
                    sql.Parameters.Clear();
                    sql.Parameters.AddWithValue("$value",entry);
                    Execute("UPDATE visits SET "+column+"=$value");
                }
                Set(value);
                Reject(()=>store.Visits(null),"Corrupt visit index: "+column);
                Set(original);
            }
            sql.Parameters.Clear();
            foreach (var (change,undo) in new[] {
                ("origin='Import'","origin='Empty'"), ("vehicle_label='changed'","vehicle_label=''"),
                ("started_utc='2026-01-02T00:00:00.0000000+00:00'","started_utc='1970-01-01T00:00:00.0000000+00:00'") })
            {
                Execute("UPDATE visits SET "+change);
                Reject(()=>store.LoadVisit(visit.Id,null),"Current index and payload disagree: "+change);
                Execute("UPDATE visits SET "+undo);
            }
            // The column values can be individually well formed but still contradict the payload.
            var foreignId = Guid.NewGuid();
            Execute($"UPDATE visits SET id='{foreignId:N}'");
            Reject(() => store.LoadVisit(foreignId, null), "Valid but conflicting visit id");
            Execute($"UPDATE visits SET id='{visit.Id:N}',vehicle_id='{id}'");
            Reject(() => store.LoadVisit(visit.Id, id), "Valid but conflicting vehicle id");
            Reject(() => HistoryBackup.Verify(path), "Reject a database with an orphaned visit");
            Execute("UPDATE visits SET vehicle_id=NULL");
            check(HistoryBackup.Verify(path).Integrity == "ok", "Fixture valid again after restoring vehicle link");
            Execute("CREATE TEMP TABLE pristine AS SELECT * FROM visit_versions");
            foreach (var change in new[] { "size=0","size=16777217","size=1","size=size+1","blocks=zeroblob(0)",
                "blocks=zeroblob(33)","blocks=zeroblob(16417)","blocks=zeroblob(32)","digest=zeroblob(31)",
                "digest=zeroblob(32)","vehicle_label='changed'","origin='Example'" })
            {
                Execute("UPDATE visit_versions SET "+change);
                Reject(()=>store.LoadVisit(visit.Id,null,1),"Archive refuses "+change);
                check(store.LoadVisit(visit.Id,null).Snapshot.Notes=="current","Archive damage leaves current visit readable");
                Execute("DELETE FROM visit_versions; INSERT INTO visit_versions SELECT * FROM pristine");
            }
            check(store.LoadVisit(visit.Id,null,1).Snapshot.Notes=="first","Pristine version remains readable after restoring fixture");
            var vehicle=store.AddVehicle("test","test","test",2010,"unknown");
            var demo=store.Add(vehicle.Id,"telemetry",ReportJson.Serialize(Telemetry.MakeDemo(4)),"synthetic");
            foreach (var topic in new[] { "coolant","battery" })
                check(HistoryAdvice.Review(store,demo.Id,topic) is { Historical:true, Report:not null },
                    "Recorded telemetry is historical for "+topic);
            var cruise=store.Add(vehicle.Id,"cruise",ReportJson.Serialize(new CruiseSession(Scenario.NoData).Report()),"synthetic");
            check(HistoryAdvice.Review(store,cruise.Id,"cruise").Historical,"No-data cruise session remains historical");
            Reject(()=>HistoryAdvice.Review(store,cruise.Id,"battery"),"Incompatible history topic");
            Reject(()=>HistoryFaultCases.Create(store,demo.Id,cruise.Id),"Different entry types cannot establish a fault timeline");
            // Unknown future schemas cannot be opened, copied or silently converted.
            Execute("PRAGMA user_version=999");
            Reject(() => HistoryBackup.Verify(path), "Unknown schema cannot be certified");
            try { store.Vehicles(); check(false, "Unknown schema opened"); }
            catch (NotSupportedException) { check(true, "Unknown schema refused before reading vehicles"); }
        }
        finally { dir.Delete(true); }
    }
}
