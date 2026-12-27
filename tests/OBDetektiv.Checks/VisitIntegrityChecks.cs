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
        }
        finally { dir.Delete(true); }
    }
}
