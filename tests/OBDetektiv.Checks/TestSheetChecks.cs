using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Text;

internal static class TestSheetChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action,string label)
        {
            try { action(); } catch(InvalidDataException) { check(true,label); return; }
            check(false,label);
        }
        var original=SupplyReplay.Example();
        string json=ReportJson.Serialize(original);
        SupplyReplay Parse(string document)=>SupplyReplay.Parse(Encoding.UTF8.GetBytes(document));
        SupplyReplay Load(SupplyReview input)=>Parse(ReportJson.Serialize(input));
        var demo=Parse(json);
        check(demo is {Source:"simulation",FirstStop:2,Min:11.79m,Max:12.60m,Gaps:1,MissingTimes:3}
            && demo.Points[3].Stop==false && demo.Points[2].State=="voltage-timeout","Later in-range reading never erases a stop or fills a gap");
        check(NavigationCatalog.Search("Spannungsarchiv").Single().Index==5,"Search finds offline supply review");
        check(!Load(original with {Summary="<script>untrusted</script>"}).Html().Contains("untrusted"),"Ignore imported supply summary");
        Invalid(()=>Parse(json.Insert(1,"\"summary\":\"fake\",")),"Reject duplicate supply fields");
        Invalid(()=>Parse(json.Insert(1,"\"permission\":true,")),"Reject embedded authorization");
        Invalid(()=>Parse(json.Replace("review.v1","review.v2")),"Reject unknown voltage schema");
        Invalid(()=>Load(original with {Source="unknown"}),"Reject unknown voltage source");
        Invalid(()=>Load(original with {Source="hardware-probe"}),"Reject ELM timeout in J2534 file");
        Invalid(()=>Load(original with {Min=null}),"Recalculate minimum");
        Invalid(()=>Load(original with {Max=24}),"Recalculate maximum");
        Invalid(()=>Load(original with {Points=[]}),"Reject empty voltage series");
        Invalid(()=>Load(original with {Points=Enumerable.Repeat(original.Points[0],17).ToArray()}),"Voltage replay bounded to 16");
        Invalid(()=>SupplyReplay.Parse(new byte[SupplyReplay.MaxBytes+1]),"Voltage archive byte limit");
        var utc=DateTimeOffset.Parse("2026-01-02T03:04:05Z");
        var within=new SupplyPoint(utc,11.8m,"within-development-limits");
        SupplyReview Series(params SupplyPoint[] points)=>new(ElmReading.Live,points,points.Min(p=>p.Volts),points.Max(p=>p.Volts),"");
        var bounds=Series(within,new SupplyPoint(utc.AddSeconds(1),15.5m,within.State));
        check(Load(bounds) is {Source:"offline-unverified",FirstStop:null,TimeConflict:false,MissingTimes:0},"Both voltage limits are inclusive, import always unverified");
        check(Load(bounds with {Source="hardware-probe"}).Label.Contains("J2534"),"J2534 export compatible");
        check(Load(Series(within,within with {Utc=utc.AddMinutes(-1)})) is {TimeConflict:true,Points:[{Number:1},{Number:2}]},
            "Timestamp conflict retains file order");
        check(Load(Series(within with {State="close-failed"})).NextCheck.Contains("ungeklärt"),"Close failure separate from voltage quality");
        check(Load(Series(new SupplyPoint(null,null,"voltage-unsupported"))) is {Min:null,Max:null,Gaps:1,FirstStop:1},"Missing voltage stays unknown");
        check(Load(Series(within with {Volts=0m,State="voltage-out-of-range"})) is {Min:0m,Gaps:0,FirstStop:1},"Explicit zero distinct from missing");
        Invalid(()=>Load(Series(within with {Volts=11.799m})),"No rounding into voltage range");
        Invalid(()=>Load(Series(within with {State="voltage-out-of-range"})),"No false stop metadata");
        Invalid(()=>Load(Series(within with {State="voltage-timeout",Volts=null})),"No timestamp on gap");
        Invalid(()=>Load(Series(within with {Utc=utc.ToOffset(TimeSpan.FromHours(2))})),"Non-UTC rejected");
        Invalid(()=>Parse(ReportJson.Serialize(bounds).Replace("+00:00","")),"No local timestamp assumption");
        var a=GraCycleLab.Example("same","A");
        var b=GraCycleLab.Example("same","B");
        GraCycle WithoutSet(GraCycle c)=>c with {Capture=c.Capture with
            {Sequences=c.Capture.Sequences.Where(s=>s.Bindings[0].Step!="set").ToArray()}};
        var partial=GraCycles.Compare(WithoutSet(a),WithoutSet(b));
        check(partial.Plan is {Complete:10,Planned:12,Open.Length:2} && partial.NextCheck.Contains("01 SET") &&
            partial.Plan.Open[1].Contains("16 SET"),"Two omitted SET tracks are open even with matching recorded values");
        var gap=GraCycleLab.Run("gap");
        check(gap.Plan.Complete==11 && gap.Plan.Open.Single().Contains("B prüfen · während (timeout)"),"Target precise slot, phase and quality");
        var sw=GraCycleLab.Run("software");
        check(sw.Plan.Complete==5 && sw.Plan.Open.Length==7 && sw.Plan.Open.All(s=>s.Contains("gesperrt")),"Blocked motor tracks never count as coverage");
        var incomplete=GraCycleLab.Run("partial");
        check(incomplete.Plan.Complete==10 && incomplete.Plan.Open.Any(s=>s.Contains("Unterschied während"))
            && incomplete.Plan.Open.Any(s=>s.Contains("danach (timeout)")),"Retain known disagreement and missing phase in plan");
        var brake=b.Capture.Sequences[0];
        var separate=b with {Capture=b.Capture with {Sequences=[brake with {Bindings=[brake.Bindings[0]]},
            brake with {Bindings=[brake.Bindings[1]]},..b.Capture.Sequences.Skip(1)]}};
        check(GraCycles.Compare(a,separate).NextCheck.Contains("Gemeinsame Antwort"),"Separate brake channels never imply paired observation");
        check(GraCycles.Compare(b,a).Plan.FunctionContext.Contains("Ausfall für A"),"Reported failure follows slot, not chronological assumption");
        check(GraCycles.Compare(a,b with {Context=b.Context with {ReportedCruise="unknown"}}).Plan.FunctionContext.Contains("unbekannt"),"Unknown symptom preserved");
        string html=OfflineTestSheet.Cruise(GraCycles.Compare(a with {Context=a.Context with {CycleId="<script>alert(1)</script>"}},b));
        check(html.Contains("&lt;script&gt;") && !html.Contains("<script>") && html.Contains("default-src 'none'") &&
            html.Contains("SIMULATION") && !html.Contains("62F187") && !html.Contains("DEMO-M"),"Test sheet escapes inputs, excludes raw identity, no external content");
        check(OfflineTestSheet.Cruise(incomplete).Contains("Teildifferenz") && demo.Html().Contains("11,79 V"),"Printable unresolved and low observations");
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".html");
        Invalid(()=>OfflineEvidenceFiles.SaveHtml(path+".json",html),"Require HTML extension");
        OfflineEvidenceFiles.SaveHtml(path,html);
        try
        {
            try { OfflineEvidenceFiles.SaveHtml(path,demo.Html());check(false,"Overwrite was allowed"); }
            catch(IOException){check(File.ReadAllText(path)==html,"Private test sheet cannot be overwritten");}
        }
        finally { File.Delete(path); }
    }
}
