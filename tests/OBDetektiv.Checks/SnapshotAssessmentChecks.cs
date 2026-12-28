using OBDetektiv.Core;
using static OBDetektiv.Core.FindingLevel;

internal static class SnapshotAssessmentChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var sample=ElmDataLab.Run("mil-on").Result.Data!;
        void Level(string area, FindingLevel expected, params (string Key,double Value)[] readings)
        {
            var values=readings.Select(r=>new DataValue("demo",r.Key,r.Key,r.Value,"","synthetic",null,null)).ToArray();
            var snapshot=sample with {Values=values};
            var finding=VehicleDataAnalysis.Analyze(snapshot).SingleOrDefault(f=>f.Area==area);
            check(finding?.Level==expected,$"Snapshot {area} {string.Join("/",readings.Select(r=>r.Value))} expects {expected}, got {finding?.Level}");
        }

        foreach(var (trim,expected) in new[]{(-21,Abnormal),(-20,Notice),(-10,Normal),(10,Normal),(20,Notice),(21,Abnormal)})
            Level("Gemischkorrektur",expected,("ltft1",1),("ltft2",trim));
        foreach(var (delta,expected) in new[]{(-26,Notice),(-25,Normal),(25,Normal),(26,Notice)})
            Level("AGR",expected,("rpm",501),("egr-error",delta));
        foreach(var (baro,expected) in new[]{(69,Abnormal),(70,Normal),(106,Normal),(107,Abnormal)})
            Level("Luftdruck",expected,("baro",baro));
        foreach(var (delta,expected) in new[]{(-7,Notice),(-6,Normal),(6,Normal),(7,Notice)})
            Level("Luftdruck",expected,("baro",100),("map",100+delta),("rpm",0));
        Level("Luftdruck",Normal,("baro",100),("map",70),("rpm",800));
        Level("Luftdruck",Normal,("baro",100),("rpm",0));
        foreach(var key in new[]{"clear-distance","mil-distance"})
        {
            foreach(var (delta,expected) in new[]{(1,Normal),(2,Abnormal),(64534,Abnormal),(64535,Normal)})
                Level("Kilometerstand",expected,("odometer",1000),(key,1000+delta));
            Level("Kilometerstand",NotAssessable,(key,65535));
            Level("Kilometerstand",NotAssessable,(key,12));
        }
        foreach(var (count,state) in new[]{(0,Normal),(1,Notice)})
        {
            var data=sample with { Readiness=sample.Readiness! with {MilRequested=false,ReportedDtcCount=count},
                Tests=[new("demo","Synthetic","01",0,count,0,10,null)], FreezeFrame=[], EcuName=null };
            var review=VehicleDataAnalysis.Analyze(data);
            check(review.Single(f=>f.Area=="Motorkontrollleuchte").Level==state &&
                review.Single(f=>f.Area.StartsWith("Bordprüfungen")).Level==state &&
                review.Single(f=>f.Area=="Freeze Frame").Level==Notice,"Counter without pass limit and stored trigger "+count);
        }
        foreach(var kind in new[]{"pending","permanent","unknown"})
        {
            var mode=new ElmFaultMode("demo",kind,"no-data","Missing",null,null);
            foreach(var outcome in new[]{"no-data","unsupported","timeout"})
                check(ElmFaults.Describe(mode with { State=outcome }).Contains("Keine Aussage"),"Unconfirmed "+kind+" "+outcome);
            var empty=mode with { State="positive-response",Report=ObdFaults.ParseHex("4300") };
            var code=empty with { Report=ObdFaults.ParseHex("43010128") };
            check(ElmFaults.Describe(empty).Contains("0 Codes") && ElmFaults.Describe(code).Contains("P0128"),
                "Show confirmed list and empty response separately for "+kind);
        }
    }
}
