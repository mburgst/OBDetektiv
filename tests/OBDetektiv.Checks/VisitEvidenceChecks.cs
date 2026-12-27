using OBDetektiv.Core;
using System.Net;

internal static class VisitEvidenceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var stamp=DateTimeOffset.UnixEpoch;
        var source=ElmDataLab.Run("mil-on").Result.Data!;
        VehicleDataSnapshot Snapshot(int day,double? odometer,double? clear,double? warmups)
        {
            var values=new List<DataValue>();
            void Add(string key,double? value)
            {
                if(value.HasValue) values.Add(new("00",key,key,value,"","ok",null,null));
            }
            Add("odometer",odometer);
            Add("clear-distance",clear);
            Add("warmups",warmups);
            return source with { CapturedUtc=stamp.AddDays(day), Values=values, Tests=[], Readiness=null, FreezeFrameDtc=null };
        }
        var a=Snapshot(0,100,70,4);
        var b=Snapshot(1,150,120,5);
        var c=Snapshot(2,200,170,7);
        var empty=Snapshot(1,null,null,null);
        var saturated=Snapshot(0,100,65535,255);
        var ordered=VehicleHistory.Analyze([c,a,b]);
        check(ordered.Rows.Select(r=>r.Odometer).SequenceEqual(new double?[]{100,150,200}) &&
            ordered.Findings.Any(f=>f.Area=="Löschen" && f.Level==FindingLevel.Normal),
            "History uses capture order and comparable counters");
        foreach (var (left,right) in new[] { (saturated,b),(a,empty),(empty,c),
            (Snapshot(0,null,null,255),Snapshot(1,null,null,1)),(Snapshot(0,null,65535,null),Snapshot(1,null,1,null)) })
            check(!VehicleHistory.Analyze([left,right]).Findings.Any(f=>f.Area=="Löschen"),
                "Saturated or absent counters do not establish a reset");
        var reset=Snapshot(1,150,20,1);
        var secondReset=Snapshot(2,200,10,0);
        check(VehicleHistory.Analyze([a,reset,secondReset]).Findings.Any(f=>f.Area=="Löschen" && f.Level==FindingLevel.Abnormal),
            "Two comparable drops remain distinct from one drop");
        check(VehicleHistory.Analyze([a,Snapshot(1,300,120,5)]).Findings.Any(f=>f.Area=="Zähler"),
            "Distance and odometer mismatch retained");
        check(!VehicleHistory.Analyze([a,Snapshot(1,170,120,5)]).Findings.Any(f=>f.Area=="Zähler"),
            "Exact 20 km counter tolerance is inclusive");
        check(VehicleHistory.Analyze([a,b with { EcuName="different" }]).Findings.Any(f=>f.Area=="Software"),
            "Different reported ECU names with identical calibration ids");
        var mixed=VehicleHistory.Analyze([a,b with { Source=ElmVehicleData.Source }]);
        check(mixed.Trends.Count==0 && mixed.Findings.Any(f=>f.Area=="Herkunft" && f.Level==FindingLevel.Notice),
            "Mixed provenance stops trend calculation");
        check(VehicleHistory.Analyze([empty with { CapturedUtc=null }]).Rows.Single().CapturedUtc==null,
            "Unknown snapshot time stays unknown");

        var baseline=ElmFaultLab.Run("empty").Result with { CapturedUtc=stamp };
        var unavailable=baseline with { Report=null };
        check(FaultHistory.FromElm(unavailable,true)==null && FaultHistory.FromElm(baseline with { CapturedUtc=null },true)==null,
            "No fabricated fault history on incomplete read");
        var extra=new ElmFaultMode("07","pending","ok","",stamp,baseline.Report);
        var partial=baseline with { Additional=[extra,extra with {Command="0A",Kind="permanent",Report=null},extra with {Kind="ignored"}] };
        check(FaultHistory.FromElm(partial,true) is { Simulated:true, Sets:[{Read:true},{Read:true},{Read:false}] },
            "Only known list kinds enter fault history and missing responses remain missing");
        var report=new VisitReportInput(stamp,"synthetic","",null,true,null,null);
        string Render(VisitReportInput value)=>WebUtility.HtmlDecode(VisitReport.Render(value));
        var all=VisitReport.FromElm(baseline);
        var some=VisitReport.FromElm(partial);
        var none=VisitReport.FromElm(unavailable);
        foreach (var (sets,text) in new[] { (all,"keine Codes enthalten"),(some,"Fehlerspeicher unvollständig"),
            (none,"konnte nicht gelesen werden"), (VisitReport.FromCodes(["P0128"]),"P0128") })
            check(Render(report with { Faults=sets }).Contains(text),"Fault report conveys "+text);
        var recording=Telemetry.MakeDemo(3);
        var fixture=recording with { Source=ElmLive.Source };
        check(VisitReport.CodesForRecording(fixture,all,false) is { Count:0 } &&
            VisitReport.CodesForRecording(fixture,some,false)==null && VisitReport.CodesForRecording(fixture,none,false)==null &&
            VisitReport.CodesForRecording(fixture,null,false)==null && VisitReport.CodesForRecording(recording,all,false)==null &&
            VisitReport.CodesForRecording(fixture,all,true)==null,"Only a complete linked read can establish an empty fault list");
        foreach (var id in new[] { "good","weak","no-charge","no-start","flat","timeout" })
        {
            var battery=ElmBatteryLab.Run(id).Result;
            string html=Render(report with { Battery=battery, History=ordered });
            check(html.Contains("SIMULATION") && (battery.Findings.Count==0 || html.Contains("Batterie/Start")),
                "Battery summary keeps simulation label "+id);
        }
        var evidence=ThermostatAnalysis.Analyze(recording,new(FaultCodes:["P0128"]));
        check(evidence.Verdict==ThermostatVerdict.StuckOpenSuspected && evidence.Explanation.Contains("Gegenprüfung"),
            "Brief recording cannot corroborate a historical thermostat hint");
    }
}
