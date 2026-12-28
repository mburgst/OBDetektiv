using OBDetektiv.Core;

internal static class ReportIntegrityChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject<T>(Action action,string reason) where T:Exception
        {
            try { action(); }
            catch (T) { check(true,"Reject "+reason); return; }
            check(false,"Expected rejection of "+reason);
        }

        var item=new ServiceItem("Synthetic",100,1,new DateOnly(2024,1,31),0);
        foreach (var bad in new ServiceItem[]{null!,item with {IntervalKm=99},item with {IntervalKm=500001},
            item with {IntervalMonths=0},item with {IntervalMonths=241},item with {LastKm=-1},
            item with {LastKm=2000001},item with {LastDate=DateOnly.MaxValue}})
            Reject<InvalidDataException>(()=>ServicePlan.Validate([bad]),"invalid service entry");
        Reject<InvalidDataException>(()=>ServicePlan.Validate(Enumerable.Repeat(item,ServicePlan.MaxItems+1).ToArray()),"service row limit");
        Reject<InvalidDataException>(()=>ServicePlan.Parse("null"),"empty maintenance input");
        foreach(var index in new[]{-1,1})
            Reject<ArgumentOutOfRangeException>(()=>ServicePlan.MarkDone([item],index,new DateOnly(2024,2,29),20),"service index");
        var end=item with {IntervalKm=500000,LastKm=2000000,IntervalMonths=240,LastDate=DateOnly.MaxValue.AddMonths(-240)};
        check(ServicePlan.Validate([end]).Single()==end && ServicePlan.Due(end,null,DateOnly.MaxValue).DaysLeft==0,
            "Last representable calendar deadline remains allowed");
        check(ServicePlan.Due(item,1,new DateOnly(2024,2,29)).DaysLeft==0,"Month-end deadline clamps to leap day");
        var dossier=DiagnosticDossier.Demo();
        var report=DiagnosticDossier.Review(dossier);
        var rev=report.EvidenceRevision;
        var step=report.Steps.First().Id;
        var initial=new DossierNote(rev,step,"reviewed","Synthetic");
        var data=Telemetry.MakeDemo(1);
        void Invalid(DossierInput d,string reason)=>Reject<InvalidDataException>(()=>DiagnosticDossier.Review(d),reason);
        foreach (var bad in new DossierInput[]{null!,dossier with {Schema="older"},dossier with {Source="unknown"},
            dossier with {Symptom=" "},dossier with {Symptom=new string('x',501)},dossier with {Signals=null},
            dossier with {Telemetry=data},dossier with {Topic="unknown"},dossier with {Topic="coolant",Signals=null},
            dossier with {Topic="battery",Telemetry=data},dossier with {DigitalCaptures=[null!]},
            dossier with {Notes=[initial,initial]},dossier with {Notes=Enumerable.Repeat(initial,201).ToArray()}})
            Invalid(bad,"mixed or structurally invalid dossier input");
        foreach(var note in new DossierNote[]{null!,initial with {EvidenceRevision=null!},initial with {EvidenceRevision=rev[..63]},
            initial with {EvidenceRevision=new string('G',64)},initial with {StepId=""},initial with {StepId=new string('x',121)},
            initial with {Disposition="closed"},initial with {Text="\t"},initial with {Text=new string('x',1001)}})
            Invalid(dossier with {Notes=[note]},"invalid annotation");
        Reject<InvalidDataException>(()=>DiagnosticDossier.Parse(null!),"null input");
        Reject<InvalidDataException>(()=>DiagnosticDossier.Parse("null"),"empty dossier");
        Reject<InvalidDataException>(()=>DiagnosticDossier.Parse(new string(' ',DiagnosticDossier.MaxBytes+1)),"oversized dossier");
        var annotated=dossier;
        foreach(var reviewStep in report.Steps)
            annotated=DiagnosticDossier.Annotate(annotated,rev,reviewStep.Id,"reviewed","Synthetic");
        var complete=DiagnosticDossier.Review(annotated);
        check(complete.NextUnreviewed==null && DiagnosticDossier.Summary(complete).Contains("keine Reparaturbestätigung"),
            "Fully annotated dossier does not prove a repair");
        var changed=annotated with { Symptom="Synthetic second observation" };
        var current=DiagnosticDossier.Review(changed);
        check(current.StaleNotes==report.Steps.Count && current.NextUnreviewed!=null &&
            DiagnosticDossier.Summary(current).Contains(rev[..12]),"Earlier reviews remain visible and separate");
        var newer=DiagnosticDossier.Annotate(changed,current.EvidenceRevision,step,"blocked","new");
        var replaced=DiagnosticDossier.Annotate(newer,current.EvidenceRevision,step,"deferred","later");
        check(replaced.Notes!.Count==report.Steps.Count+1 &&
            replaced.Notes!.Single(n=>n.EvidenceRevision==current.EvidenceRevision).Text=="later",
            "Replacing one note preserves all older revisions");

        var synthetic=ElmFaultLab.Run("empty").Result;
        var sections=VisitReport.FromElm(synthetic with { Additional=null });
        check(sections.Count==3 && sections[0].Read && !sections[1].Read && !sections[2].Read,
            "No implied Mode 07 or 0A from an empty Mode 03");
        var missing=VisitReport.FromElm(ElmFaultLab.Run("drop").Result);
        check(missing is [{ Read:false }] && VisitReport.AllCodes(missing).Count==0,
            "Failed fault read is an explicit unknown section");
        var unlinked=data with {Source=ElmLive.Source};
        var confirmed=VisitReport.FromCodes(["P0128","P0128"]);
        check(VisitReport.CodesForRecording(unlinked,sections,false)==null &&
            VisitReport.CodesForRecording(unlinked,missing,false)==null &&
            VisitReport.CodesForRecording(unlinked,null,false)==null &&
            VisitReport.CodesForRecording(unlinked,confirmed,true)==null &&
            VisitReport.CodesForRecording(unlinked,confirmed,false) is ["P0128"] &&
            VisitReport.CodesForRecording(unlinked,VisitReport.FromCodes([]),false) is [],
            "Partial and missing memory are distinct from an explicitly empty list");

        var marker=new string('X',16)+"8";
        var input=new VisitReportInput(DateTimeOffset.UnixEpoch,marker,"<test> & "+marker,confirmed,true,null,null);
        var html=VisitReport.Render(input);
        check(!html.Contains(marker) && html.Contains(VinMask.Placeholder) && html.Contains("&lt;test&gt; &amp;") &&
            html.Contains("SIMULATION"),"Escape and mask both report fields");
        var temp=Directory.CreateTempSubdirectory("OBDetektiv-reports-");
        try
        {
            var json=Path.Combine(temp.FullName,"case.json");
            var other=Path.Combine(temp.FullName,"invalid.txt");
            using(var file=File.Create(json)) file.SetLength(DiagnosticDossier.MaxBytes+1);
            Reject<InvalidDataException>(()=>DiagnosticDossier.Load(json),"oversized dossier on disk");
            Reject<ArgumentException>(()=>VisitReport.Save(other,input),"non-HTML report path");
            Reject<ArgumentException>(()=>VehicleDataFile.SaveNew(other,ElmDataLab.Run("mil-on").Result.Data!),
                "non-JSON vehicle data path");
            check(!File.Exists(other),"Invalid extensions leave no partial report");
        }
        finally { temp.Delete(true); }

        TelemetryRecording Drive(int speed,int useful,int count=7,string source=ExternalMeasurements.Source)
        {
            var demo=Telemetry.MakeDemo(count);
            var frames=demo.Frames.Select((f,i)=>f with {Values=f.Values.Select(v=>
            {
                double? value=v.Id switch {"speed"=>speed,"coolant"=>i>=useful || i==2 ? null : speed>80 ? 88 : 25,_=>v.Value};
                var quality=source==ExternalMeasurements.Source ?
                    (value==null?"external-missing":"external-unverified") : (value==null?"unsupported":"ok");
                return v with {Value=value,Quality=quality};
            }).ToArray()}).ToArray();
            return demo with {Source=source,Frames=frames};
        }
        check(VisitReport.DriveChart(Drive(50,1))=="" && VisitReport.DriveChart(Drive(50,4,4))=="",
            "Too few coolant or driving observations omit comparison chart");
        var normal=Drive(80,7);
        foreach (var (key,extreme) in new[]{("speed",double.MaxValue),("coolant",-1e5),("coolant",double.MaxValue)})
        {
            var outlier=normal with {Frames=normal.Frames.Select((f,i)=>i==0 ? f with
                {Values=f.Values.Select(v=>v.Id==key ? v with {Value=extreme} : v).ToArray()} : f).ToArray()};
            check(VisitReport.DriveChart(outlier)=="" && outlier.Frames[0].Values.Single(v=>v.Id==key).Value==extreme,
                "Omit unusable chart without changing imported "+key);
        }
        foreach (var speed in new[]{80,81,160,161})
        {
            var chart=VisitReport.DriveChart(Drive(speed,7));
            var ticks=speed<=80 ? 20 : speed<=160 ? 40 : 50;
            var max=(int)Math.Ceiling((double)speed/ticks)*ticks;
            check(chart.Contains($"class=\"axr\">{max}</text>") && chart.Split(" M").Length>=4 &&
                chart.Contains("<rect ")==(speed>80),"Chart separates gaps and scales both axes "+speed);
        }
        foreach (var (source,label) in new[]{(ExternalMeasurements.Source,"importierte CSV"),(ElmLive.Source,"ELM327"),
            ("obd-mode01-experimental","Standard-OBD"),(ElmLive.SimulationSource,"Simulation")})
        {
            var recording=Drive(80,7,source:source);
            var text=VisitReport.Render(input with { Recording=recording, RecordingImported=true });
            check(text.Contains(label) && !text.Contains(marker),"Visit report retains source "+source);
        }
    }
}
