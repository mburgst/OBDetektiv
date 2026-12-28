using Microsoft.Data.Sqlite;
using OBDetektiv.Core;
using OBDetektiv.History;

internal static class StoredEvidenceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject<T>(Action action,string reason) where T:Exception
        {
            try { action(); }
            catch (T) { check(true,"Reject "+reason); return; }
            check(false,"Expected rejection of "+reason);
        }

        foreach (var time in new[]{"","2026-01-02T03:04:05","2026-01-02T03:04:05+0100","2026-01-02T03:04:05?01:00",
            "2026-01-02T03:04:05+01.00","2026-02-31T03:04:05Z","2026-01-02T03:04:05-16:00"})
            Reject<InvalidDataException>(()=>HistoryStore.ParseCapture(time),"capture date or offset "+time);
        var instant=HistoryStore.ParseCapture("2026-01-02T03:04:05Z");
        check(HistoryStore.ParseCapture("2026-01-02T04:04:05+01:00")==instant &&
            HistoryStore.ParseCapture("2026-01-01T22:04:05-05:00")==instant,"Capture offsets preserve instant");

        var dir=Directory.CreateTempSubdirectory("OBDetektiv-evidence-tests-");
        try
        {
            string FileName(string name)=>Path.Combine(dir.FullName,name);
            var path=FileName("samples.db");
            var db=new HistoryStore(path);
            var unknown=Guid.NewGuid().ToString("N");
            Reject<FileNotFoundException>(()=>HistoryBackup.Copy(path,FileName("copy.db")),"absent copy source");
            Reject<IOException>(()=>HistoryBackup.Copy(path,path),"same backup path");
            Reject<InvalidDataException>(()=>db.ArchiveReference(unknown,ReferenceScans.Demo(false),null,"Fixture"),"missing profile store");
            check(db.DossierReferenceEntries(unknown).Count==0 && !File.Exists(path),"No implicit creation on dossier lookup");
            foreach (var year in new[]{1899,2101})
                Reject<InvalidDataException>(()=>db.AddVehicle("test","M","E",year,"T"),"model year "+year);
            foreach (var label in new[]{null," ","a\tb",new string('x',101)})
                Reject<InvalidDataException>(()=>db.AddVehicle(label!,"M","E",2000,"T"),"invalid label");
            Reject<InvalidDataException>(()=>db.DeleteEntry("bad"),"invalid entry ID");
            check(!db.DeleteEntry(unknown),"Unknown entry cannot be removed from a new store");
            check(!new HistoryStore(FileName("empty.db")).DeleteVehicle(unknown),"Unknown profile does not exist");

            var id=db.AddVehicle(" Synthetic ","M","E",1900,"T").Id;
            check(db.AddVehicle("second","M","E",2100,"T").ModelYear==2100,"Upper model year bound");
            foreach(var limit in new[]{0,5001})
                Reject<ArgumentOutOfRangeException>(()=>db.Entries(id,limit),"row limit "+limit);
            Reject<KeyNotFoundException>(()=>db.Get(unknown),"nonexistent session");
            Reject<InvalidDataException>(()=>db.ArchiveReference(id,ReferenceScans.Demo(false),null,"test",-1),"negative mileage");
            foreach(var ids in new string[][]{null!,[],[id],Enumerable.Repeat(id,33).ToArray()})
                Reject<InvalidDataException>(()=>db.ReviewReferenceHistory(ids),"reference count");
            Reject<InvalidDataException>(()=>db.Add(id,HistoryStore.ReferenceKind,"{}","test"),"reference without context");
            Reject<InvalidDataException>(()=>db.Import(id,HistoryStore.ReferenceKind,FileName("absent"),"test"),"unbound reference import");
            Reject<InvalidDataException>(()=>db.Add(id,"telemetry","null","test"),"null recording");
            var large=FileName("oversize");
            using(var file=File.Create(large)) file.SetLength(HistoryStore.MaxPayload+1);
            Reject<InvalidDataException>(()=>db.Import(id,"telemetry",large,"test"),"oversized file");
            Reject<InvalidDataException>(()=>db.Add(id,"maintenance",new string('ä',HistoryStore.MaxPayload/2+1),"test"),"UTF-8 byte limit");
            check(db.Entries(id,5000).Count==0,"Invalid input left no entries");

            string Insert(int minute, double? coolant)
            {
                var demo=Telemetry.MakeDemo(1);
                var frame=demo.Frames.Single();
                var values=frame.Values.Select(v=>{
                    var n=v.Id=="coolant" ? coolant : v.Value;
                    return v with {Value=n,Quality=n.HasValue?"external-unverified":"external-missing"};
                }).ToArray();
                var data=demo with {Source=ExternalMeasurements.Source, Frames=[new(instant.AddMinutes(minute),values)]};
                return db.Add(id,"telemetry",ReportJson.Serialize(data),"Synthetic external measurement").Id;
            }
            var a=Insert(0,null);
            var b=Insert(1,80);
            var c=Insert(2,null);
            var d=Insert(3,90);
            foreach (var (before,after,change) in new (string,string,double?)[]{(a,b,null),(b,c,null),(a,c,null),(b,d,10)})
            {
                var result=db.Compare(before,after);
                var value=System.Text.Json.JsonSerializer.SerializeToElement(result.Result).GetProperty("meanChange");
                check(result.Source==ExternalMeasurements.Source && (change is null ?
                    value.ValueKind==System.Text.Json.JsonValueKind.Null : value.GetDouble()==change),
                    "A missing temperature never becomes a zero delta");
            }
            Reject<InvalidDataException>(()=>db.ReviewReferencePlan(a,"cruise"),"telemetry used as a reference");
            // Corrupt only metadata in this disposable database and verify the stored payload is cross-checked.
            using (var connection=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false}.ToString()))
            {
                connection.Open();
                using var edit=connection.CreateCommand();
                edit.CommandText="UPDATE entries SET source='simulation' WHERE id=$a; UPDATE entries SET captured_utc=$stamp WHERE id=$b";
                edit.Parameters.AddWithValue("$a",a);
                edit.Parameters.AddWithValue("$b",b);
                edit.Parameters.AddWithValue("$stamp",instant.AddDays(1).ToString("O"));
                check(edit.ExecuteNonQuery()==2,"Set up isolated inconsistent metadata");
            }
            Reject<InvalidDataException>(()=>db.Get(a),"payload and source mismatch");
            Reject<InvalidDataException>(()=>db.Get(b),"payload and time mismatch");
            check(db.Get(d).Item.Source==ExternalMeasurements.Source,"Unaffected external observation retains its source");
        }
        finally { dir.Delete(true); }
    }
}
