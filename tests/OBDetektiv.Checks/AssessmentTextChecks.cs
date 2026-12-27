using OBDetektiv.Core;

internal static class AssessmentTextChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action,string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,reason);return; }
            throw new Exception("Unexpected acceptance: "+reason);
        }

        var cruise=DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic");
        foreach (var input in new[] { cruise, VirtualTelemetryLab.Dossier("coolant-low"), VirtualTelemetryLab.Dossier("voltage-gap") })
        {
            var verdict=DiagnosticDossier.Review(input);
            var next=NextInvestigation.FromDossier(input);
            var plan=MeasurementAcquisitionPlan.Review(input);
            var electrical=ElectricalReview.Review(input);
            check(next.Revision==verdict.EvidenceRevision && next.Source==input.Source &&
                plan.EvidenceRevision==next.Revision && electrical.EvidenceRevision==next.Revision &&
                next.Summary.Contains(next.Question) && next.Summary.Contains(next.Next),
                "Question, next measurement and electrical advice use one revision for "+input.Topic);
            check(MeasurementAcquisitionPlan.Summary(plan).Contains(next.Revision[..12]) &&
                MeasurementAcquisitionPlan.Summary(plan with { Next=null }).Contains("Keine offene Messwerterfassung"),
                "No measurement invented when plan has no next item");
            check(ElectricalReview.Summary(electrical).Contains(electrical.Limitation) &&
                electrical.Checks.All(c=>c.State!="not-applicable" && c.Action.Length>0 && c.Boundary.Length>0),
                "Electrical review retains scope and limits");
            if(input.Topic=="cruise") continue;
            bool coolant=input.Topic=="coolant";
            string[] requested=coolant ? ["coolant","iat","context"] : ["voltage","rpm","context"];
            var items=requested.Append("unknown").Select((key,i)=>new AcquisitionItem(key,"01",key,"test",
                "standard","incomplete",0,i==0?null:3,null,input.Source,"unknown","follow-up")).ToArray();
            var isolated=plan with { Items=items };
            var advice=ElectricalReview.FromPlan(isolated);
            check(advice.Checks.Select(c=>c.Id).SequenceEqual(requested) && advice.Checks[0].Evidence.Contains("0/?") &&
                advice.Checks[0].Action.Contains(coolant ? "Temperatursignal" : "Klemmenspannung") &&
                advice.Checks.Skip(1).All(c=>c.Action=="follow-up"),"Bounded checks and unknown denominators for "+input.Topic);
            check(MeasurementAcquisitionPlan.Summary(isolated).Contains("Messrahmenzeit: unbekannt"),
                "Unknown capture time stays unknown for "+input.Topic);
        }

        var recheck=CruiseRecheckPlan.Review(cruise,cruise);
        var exemplar=recheck.Steps.First();
        var phases=new CruiseRecheckPhase[] { new("before","unknown",0,null),new("during","active",50,DateTimeOffset.UnixEpoch) };
        var observation=new CruiseRecheckObservation("simulation",[new("01","observed",phases),new("16","not-applicable",[])]);
        foreach (var (state,label) in new[] {
            ("gearbox-context-differs","Abweichender Getriebekontext"), ("not-applicable","Nicht anwendbar"),
            ("gearbox-required","Getriebevariante offen"), ("reported-unsupported","Nichtunterstützung gemeldet"),
            ("incomplete-evidence","Phasen unvollständig"), ("source-differs","Abweichende Herkunft"),
            ("same-documented-phases","Identische digitale Phasen"), ("same-expected-pattern","Beide Verläufe plausibel"),
            ("later-expected-pattern","Späterer Verlauf plausibel"), ("later-deviation-changed","Spätere Abweichung verändert") })
        {
            var fixture=recheck with { Steps=[exemplar with { State=state,Before=observation }] };
            string text=CruiseRecheckPlan.Summary(fixture);
            check(text.Contains(label) && text.Contains("50 ms") && text.Contains("Eingabe UTC unbekannt"),
                "Preserve recheck distinction "+state);
        }
        foreach(var (state,label) in new[] { ("same-historical-reference","gleicher historischer Stand"),
            ("added","im späteren Stand ergänzt"),("removed","im späteren Stand entfernt"),("replaced","geändert") })
        {
            var changed=recheck with { Setup=recheck.Setup with { ReferenceState=state } };
            check(CruiseRecheckPlan.Summary(changed).Contains(label),"Recheck reference "+state);
        }
        check(System.Net.WebUtility.HtmlDecode(CruiseRecheckPlan.Html(recheck)).Contains("GRA-Nachprüfplan"), "Recheck HTML identifies its scope");
        var fact=new AgentEvidence("test",EvidenceState.Observed,"sample");
        var diff=DossierComparison.Compare(cruise,cruise);
        foreach (bool added in new[] { false,true })
        {
            var change=new DossierEvidenceChange("test",added?null:fact,added?fact:null);
            var reference=new DossierReferenceChange(added?"added":"removed",null,null,
                added?null:DateTimeOffset.UnixEpoch,added?DateTimeOffset.UnixEpoch:null);
            string text=DossierComparison.Summary(diff with { EvidenceChanges=[change],ReferenceChange=reference });
            check(text.Contains(added?"– → Observed":"Observed → –") && text.Contains(added?"– → sample":"sample → –") &&
                text.Contains(reference.Kind),"Absent evidence retains its position in comparison");
        }
        var signal=new SignalEvidence("resume","01",false,true,null);
        var edits=new DossierSignalEditReview("a","b","automatic","automatic",[
            new("resume","01",null,signal),new("resume","16",signal,null)],["set"],["resume"]);
        var changes=DossierSignalEdits.Summary(edits);
        check(changes.Contains("? / ? / ? → 0 / 1 / ?") && changes.Contains("0 / 1 / ? → ? / ? / ?") &&
            changes.Contains("zugeordnet: set") && changes.Contains("ersetzt: resume"),"Distinct absent channel and unknown phase");

        var demo=FaultCases.Demo();
        foreach (string field in new[] { "false","{}","{\"capturedAt\":1}","{\"capturedAt\":\"bad\"}" })
            Invalid(()=>FaultCases.Parse("{\"current\":"+field+"}"),"Malformed fault timestamp");
        foreach (string address in new[] { "7E8","7E9","7EA","7EB","7EC","7ED","7EE","7EF" })
        {
            var sample=demo with { Current=demo.Current with { Responder=address, Raw="430221810125" }, Previous=null };
            var report=FaultCases.Review(sample);
            check(report.Hints is [{ Area:"Kühlmittel" },{ Area:"Kühlmittel" }] &&
                FaultCases.Summary(report).Contains("P2181") && FaultCases.Html(report).Contains("P0125"),
                "Both coolant hints under nominal responder "+address);
        }
        var missed=demo.Current with { Outcome="unavailable",Raw=null };
        foreach (var record in new[] {
            demo with { Current=missed }, demo with { Previous=missed with { CapturedAt=demo.Previous!.CapturedAt } },
            demo with { Current=missed,Freeze=[new(5,0,"4205006B")] },
            demo with { Current=missed,Freeze=[new(2,0,"4202000000")] } })
        {
            var result=FaultCases.Review(record);
            check(result.Comparison==null && FaultCases.Summary(result).Contains("Vergleich nicht möglich") &&
                FaultCases.Html(result).Contains("Historischer Vergleich"),"Missing response never implies fault clearance");
        }
        var temp=Directory.CreateTempSubdirectory("OBDetektiv-reports-");
        try
        {
            string path=Path.Combine(temp.FullName,"case.html");
            FaultCases.SaveHtml(path,FaultCases.Review(demo));
            check(File.ReadAllText(path).Contains("P0571"),"HTML report contains current fault");
            string malformed=Path.Combine(temp.FullName,"definitions.json");
            File.WriteAllBytes(malformed,[0xC0,0x80]);
            Invalid(()=>MeasurementDefinitions.Load(malformed),"Definition file requires UTF-8");
            foreach(string item in new[] { "{}", "[]", "["+string.Join(",",Enumerable.Repeat("{}",257))+"]" })
                Invalid(()=>MeasurementDefinitions.Parse("{\"schema\":\"v1\",\"signals\":"+item+"}"),"Signal count or format rejected");
            Invalid(()=>MeasurementDefinitions.Parse("{"),"Truncated definition file");
        }
        finally { temp.Delete(true); }
    }
}
