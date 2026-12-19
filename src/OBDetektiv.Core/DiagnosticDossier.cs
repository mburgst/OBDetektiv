using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// A private, explicitly associated case. Advice is never a hardware command.
public sealed record DossierInput(
    [property:JsonRequired] string Schema, [property:JsonRequired] string Source,
    [property:JsonRequired] string Topic, [property:JsonRequired] string Symptom,
    [property:JsonRequired] string Context, string? Signals = null, TelemetryRecording? Telemetry = null,
    FaultCaseInput? Faults = null, IReadOnlyList<DossierNote>? Notes = null, IReadOnlyList<DigitalCapture>? DigitalCaptures = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] OfflineDiagnosticPackage? EventPackage = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] WorkflowPackage? Workflow = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ArchivedSignalMatrix>? SignalArchive = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? VehicleProfileId = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] DossierReferenceSnapshot? ReferenceSnapshot = null);
public sealed record DossierNote([property:JsonRequired] string EvidenceRevision, [property:JsonRequired] string StepId,
    [property:JsonRequired] string Disposition, [property:JsonRequired] string Text);
public sealed record DossierStep(string Id, string Group, int Priority, string Reason, string Action,
    IReadOnlyList<string> EvidenceIds, string ReviewState, DossierNote? Note);
public sealed record DossierReview(string Schema, string Source, string Topic, string Symptom, string EvidenceRevision,
    AgentReport Primary, FaultCaseReport? RelatedFaults, IReadOnlyList<DossierStep> Steps,
    DossierStep? Recommended, DossierStep? NextUnreviewed, int StaleNotes, IReadOnlyList<DossierNote> OlderNotes,
    IReadOnlyList<DigitalReview> DigitalEvidence, IReadOnlyList<string> Limits, OfflineEventReview? EventEvidence = null,
    WorkflowReview? Workflow = null, SignalArchiveReview? SignalArchive = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? VehicleProfileId = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] DossierReferenceReview? ReferenceEvidence = null);

public static class DiagnosticDossier
{
    public const int MaxBytes = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions Strict = new(ReportJson.Options) {
        PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    public static DossierInput Parse(string text)
    {
        Require(text is not null && Encoding.UTF8.GetByteCount(text) <= MaxBytes, "Diagnoseakte fehlt oder ist zu groß.");
        using var doc = JsonDocument.Parse(text!, new JsonDocumentOptions { MaxDepth = 32 });
        CheckDuplicates(doc.RootElement);
        var input = doc.RootElement.Deserialize<DossierInput>(Strict) ?? throw new InvalidDataException("Leere Diagnoseakte.");
        // Reuse stricter timestamp/required-field checks for the nested fault input.
        if (input.DigitalCaptures is not null)
            foreach(var capture in doc.RootElement.GetProperty("digitalCaptures").EnumerateArray())_ = DigitalSignals.ParseCore(capture.GetRawText(),false);
        if (input.Workflow is not null) _ = DeclarativeWorkflow.Parse(doc.RootElement.GetProperty("workflow").GetRawText());
        if (input.EventPackage is not null) _ = OfflineDiagnosticPackages.Parse(doc.RootElement.GetProperty("eventPackage").GetRawText());
        if (input.Faults is not null) _ = FaultCases.Parse(doc.RootElement.GetProperty("faults").GetRawText());
        if (input.ReferenceSnapshot is not null)
            _ = ReferenceScans.Parse(doc.RootElement.GetProperty("referenceSnapshot").GetProperty("capture").GetRawText());
        // A missing value property is not an explicit null, also for nested recordings.
        if (input.Telemetry is not null) Telemetry.ValidateJsonShape(doc.RootElement.GetProperty("telemetry"));
        _ = Review(input); return input;
    }
    private static void CheckDuplicates(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in value.EnumerateObject()) { Require(names.Add(p.Name), "Doppeltes JSON-Feld."); CheckDuplicates(p.Value); }
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) CheckDuplicates(item);
    }
    public static DossierInput Load(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new InvalidDataException("Diagnoseakte zu groß.");
        // Fixed-size read also bounds a file that grows after opening.
        var bytes = new byte[checked((int)stream.Length)+1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream:false);
        Require(count == bytes.Length-1 && count <= MaxBytes, "Diagnoseakte zu groß oder während des Lesens verändert.");
        return Parse(new UTF8Encoding(false,true).GetString(bytes, 0, count).TrimStart('\uFEFF'));
    }
    // Stage a complete UTF-8 document beside the destination, then publish without overwriting.
    public static void SaveNew(string path,DossierInput input)
    {
        _=Review(input);
        var json=ReportJson.Serialize(input);
        Require(Encoding.UTF8.GetByteCount(json)<=MaxBytes,"Diagnoseakte zu groß.");
        SaveNewText(path,json);
    }
    public static void SaveNewText(string path,string content)
    {
        var target=Path.GetFullPath(path);
        var temp=Path.Combine(Path.GetDirectoryName(target)!,".autodiag-"+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                created=true;
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false,true),1024,leaveOpen:true))writer.Write(content);
                stream.Flush(flushToDisk:true);
            }
            File.Move(temp,target,overwrite:false);
        }
        finally {if(created&&File.Exists(temp))File.Delete(temp);}
    }
    public static DossierInput NewCruise(string signals, string gearbox, string symptom = "Tempomat funktioniert nicht") =>
        new("autodiag.dossier.v1", "manual-unverified", "cruise", symptom, gearbox, Signals:signals);
    public static DossierInput NewTelemetry(string topic, TelemetryRecording data, string context) =>
        new("autodiag.dossier.v1", data.Source == "simulation" ? "simulation" : "manual-unverified", topic,
            topic == "coolant" ? "Kühlmitteltemperatur auffällig" : "Bordnetz / Startverhalten", context, Telemetry:data);
    public static DossierInput Demo() => NewCruise("step;channel;before;during;after\nresume;16;0;1;0\nresume;01;0;0;0\nbrake-pedal;01;0;1;0\nbrake-light;01;0;1;0", "unknown") with { Source="simulation", Faults=FaultCases.Demo() };
    public static DossierReview Review(DossierInput input)
    {
        Require(input is not null && input.Schema == "autodiag.dossier.v1" && (input.Source is "manual-unverified" or "simulation"), "Unbekanntes Aktenschema oder Quelle.");
        Require(!string.IsNullOrWhiteSpace(input.Symptom) && input.Symptom.Length <= 500, "Symptom fehlt oder ist zu lang.");
        bool sim = input.Source == "simulation";
        if(input.VehicleProfileId is {} profile)
            Require(!sim && Guid.TryParseExact(profile,"N",out var id) && id!=Guid.Empty && profile==id.ToString("N"),
                "Ungültige lokale Profil-ID oder Profilzuordnung einer Simulation.");
        AgentReport primary;
        if (input.Topic == "cruise")
        {
            Require(input.Signals is not null && input.Telemetry is null, "Tempomatakte benötigt ausschließlich Signalmatrix als Primärdaten.");
            primary = AdaptiveDiagnosis.Cruise(input.Signals!, input.Context);
            if (sim) primary = primary with { Source="simulation", Limits=[..primary.Limits,"Synthetische Signale, kein Fahrzeugbefund."] };
        }
        else
        {
            Require((input.Topic is "coolant" or "battery") && input.Telemetry is not null && input.Signals is null, "Messwertakte benötigt Aufzeichnung und passendes Thema.");
            Require((input.Telemetry!.Source == "simulation") == sim, "Simulation und reale/importierte Daten dürfen nicht vermischt werden.");
            primary = AdaptiveDiagnosis.TelemetryReview(input.Topic, input.Telemetry, input.Context);
        }
        var archive=SignalObservationArchive.FromCase(input,primary);
        var reference=DossierReferences.Review(input);
        var captures=input.DigitalCaptures??[];
        Require(captures.Count<=10 && captures.All(c=>c is not null),"Ungültige digitale Evidenz.");
        Require(captures.Select(c=>c.Step).Distinct(StringComparer.Ordinal).Count()==captures.Count,"Doppelte digitale Evidenz.");
        var digital=new List<DigitalReview>();
        if(captures.Count>0)
        {
            Require(input.Topic=="cruise","Digitale Evidenz nur in Tempomatakte.");
            var matrix=SignalMatrix.Analyze(input.Signals!).Evidence;
            foreach(var capture in captures)
            {
                Require((capture.Source=="simulation")==sim,"Digitale Evidenz und Akte haben unterschiedliche Quellen.");
                var rows=CaptureRows(capture);
                Require(rows.All(row=>matrix.Contains(row)),"Digitale Phasen stimmen nicht mit der Signalmatrix überein.");
                digital.Add(DigitalSignals.Review(capture));
            }
        }
        FaultCaseReport? faults = null;
        if (input.Faults is not null)
        {
            Require(input.Faults.Source == input.Source, "Fehlerbefund und Akte haben unterschiedliche Quellen.");
            faults = FaultCases.Review(input.Faults);
        }
        OfflineEventReview? eventEvidence=null;
        if(input.EventPackage is not null)
        {
            Require(input.Telemetry is not null && (input.Topic is "coolant" or "battery"), "Ereignispaket benötigt eine Messwertakte.");
            eventEvidence=OfflineDiagnosticPackages.Review(input.EventPackage,input.Telemetry!);
        }
        // Notes are excluded: adding one does not change the evidence revision. A changed input invalidates all prior reviews.
        var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("autodiag.dossier-rules.v1\n"+ReportJson.Serialize(input with { Notes = null }))));
        var notes = input.Notes ?? [];
        Require(notes.Count <= 200, "Maximal 200 Prüfeinträge pro Akte.");
        var currentNotes = new Dictionary<string,DossierNote>(StringComparer.Ordinal);
        var unique = new HashSet<(string,string)>();
        foreach (var n in notes)
        {
            Require(n is not null && n.EvidenceRevision is {Length:64} && n.EvidenceRevision.All(Uri.IsHexDigit) &&
                n.StepId is {Length:>0 and <=120} && (n.Disposition is "reviewed" or "blocked" or "deferred") &&
                !string.IsNullOrWhiteSpace(n.Text) && n.Text.Length <= 1000 && unique.Add((n.EvidenceRevision,n.StepId)), "Ungültiger oder doppelter Prüfeintrag.");
            if(n.EvidenceRevision == revision) currentNotes.Add(n.StepId,n);
        }
        var steps = new List<DossierStep>();
        void Add(string id,string group,int priority,string reason,string action,IReadOnlyList<string> refs)
        {
            currentNotes.TryGetValue(id,out var note);
            steps.Add(new(id,group,priority,reason,sim?"Nur Demo: "+action:action,refs,note?.Disposition??"unreviewed",note));
        }
        foreach(var a in primary.Suggestions) Add("primary/"+a.Id,"primary",a.Priority,a.Reason,a.Action,a.EvidenceIds.Select(x=>"primary/"+x).ToArray());
        if(faults is null || faults.Codes is null)
            Add("faults/collect","related-faults",55,"Kein gültiger zugeordneter Standard-Fehlerbefund","Vorhandenen Fehlerspeicherbefund ergänzen, Herkunft und Zeitpunkt prüfen; kein vollständiger OEM-Scan vorausgesetzt.",[]);
        else foreach(var h in faults.Hints)
            Add("faults/"+h.Code,"related-faults",65,"Zugeordneter Standard-DTC "+h.Code+" · "+h.Area,h.Check,["faults/"+h.Code]);
        if(reference?.Next is {} module)
            Add("reference/"+module.Address,"module-reference",58,
                $"Historische Modulreferenz · {module.Address} {module.Module} · {module.Reason}",module.NextCheck,["reference/"+module.Address]);
        if(eventEvidence is not null)
            foreach(var r in eventEvidence.Rules.Where(r=>r.EventCount>0))
                Add("event/"+r.RuleId,"measurement-events",70,$"{r.EventCount} heuristische Ereignisse: {r.Title}",r.NextCheck,["event/"+r.RuleId]);
        if(archive is not null)
            foreach(var row in archive.Signals.Where(r=>r.Classification=="different-observations"))
                Add("archive/"+row.Id,"repeat-observations",35,"Unterschiedliche archivierte Beobachtungen: "+row.Id,
                    "Messwertdefinition, Bedienbedingungen und Signalverlauf bei wiederholter Standprüfung vergleichen.",["archive/"+row.Id,"primary/"+row.Id]);
        WorkflowReview? workflow=null;
        if(input.Workflow is not null)
        {
            workflow=DeclarativeWorkflow.FromCase(input.Workflow, input.Topic,input.Source,primary,revision);
            foreach(var stage in workflow.Stages.Where(s=>s.Status=="applicable"))
                Add("workflow/"+stage.Id,"workflow",stage.Priority,"Workflow: "+stage.Title,stage.Action,stage.Observations.Select(o=>"primary/"+o.EvidenceId).ToArray());
        }
        Require(currentNotes.Keys.All(k=>steps.Any(s=>s.Id==k)),"Prüfeintrag verweist auf unbekannten aktuellen Schritt.");
        var ordered=steps.OrderBy(x=>x.Priority).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        return new("autodiag.dossier-review.v1",input.Source,input.Topic,input.Symptom,revision,primary,faults,ordered,
            ordered.FirstOrDefault(),ordered.FirstOrDefault(x=>x.ReviewState=="unreviewed"),notes.Count-currentNotes.Count,notes.Where(n=>n.EvidenceRevision!=revision).ToArray(),digital,
            ["Befunde sind manuell derselben Akte zugeordnet; Fahrzeugidentität und Gleichzeitigkeit nicht bestätigt.","Priorität ist Prüfreihenfolge, keine Wahrscheinlichkeit. Notizen ändern weder Befund noch Empfehlung. 'Geprüft' bedeutet nur dokumentiert, nicht bestanden oder repariert.","Änderungen an Evidenz setzen die Prüffortschrittszuordnung zurück. Historische Notizen bleiben erhalten.","Keine automatische Fahrzeugabfrage, kein Teiletausch aus dieser Akte. Private Daten vor Weitergabe prüfen.","Digitale Phasenübernahme normalisiert nur drei markierte Stichproben; die zuletzt übernommene Aufzeichnung pro Prüfschritt bleibt in der Akte erhalten."],
            eventEvidence,workflow,archive,input.VehicleProfileId,reference);
    }
    internal static IReadOnlyList<SignalEvidence> CaptureRows(DigitalCapture capture)
    {
        DigitalSignals.Validate(capture);
        var phases=capture.Samples.Where(s=>s.Marker!="none").ToArray();
        Require(phases.Length==3,"Alle drei markierten Phasen erforderlich.");
        var rows=new List<SignalEvidence>{new(capture.Step,"01",phases[0].Engine,phases[1].Engine,phases[2].Engine)};
        if(!DigitalSignals.Pedal(capture.Step))rows.Add(new(capture.Step,"16",phases[0].Column,phases[1].Column,phases[2].Column));
        return rows;
    }
    public static DossierInput MergeDigital(DossierInput input,DigitalCapture capture)
    {
        var review=Review(input);
        Require(input.Topic=="cruise" && (input.Source=="simulation")== (capture.Source=="simulation"),"Signalaufzeichnung passt nicht zu Thema oder Quelle.");
        Require(input.Context!="automatic"||capture.Step!="clutch","Kupplungspedalprüfung ist im gewählten Automatik-Kontext nicht anwendbar.");
        var original=SignalMatrix.Analyze(input.Signals!).Evidence;
        var replacement=CaptureRows(capture);
        foreach(var old in original.Where(e=>e.Step==capture.Step))
        {
            var next=replacement.Single(e=>e.Channel==old.Channel);
            Require(!SignalMatrix.RemovesKnown(old,next),
                "Neue Teilprüfung würde bekannte Phasenwerte entfernen. Zuerst vollständig erfassen; keine Vermischung verschiedener Prüfungen.");
        }
        if(review.DigitalEvidence.SingleOrDefault(r=>r.Step==capture.Step) is {} previous)
        {
            var phases=capture.Samples.Where(s=>s.Marker!="none");
            foreach(var (old,next) in previous.PhaseSamples.Zip(phases))
                Require(!(old.ColumnReportedUnsupported&&next.Column is null&&!next.ColumnReportedUnsupported ||
                    old.EngineReportedUnsupported&&next.Engine is null&&!next.EngineReportedUnsupported),
                    "Neue Teilprüfung würde einen dokumentierten Unterstützungsstatus durch eine unbekannte Phase ersetzen.");
        }
        var existing=original.Where(e=>e.Step!=capture.Step).ToList();
        existing.AddRange(replacement);
        string csv=SignalMatrix.Serialize(existing);
        var updated=input with{Signals=csv,DigitalCaptures=[..(input.DigitalCaptures??[]).Where(c=>c.Step!=capture.Step),capture]};_=Review(updated);return updated;
    }
    public static DossierInput Annotate(DossierInput input,string revision,string stepId,string disposition,string note)
    {
        var report=Review(input);
        Require(report.EvidenceRevision==revision && report.Steps.Any(x=>x.Id==stepId),"Prüfschritt oder Evidenz veraltet. Neu auswerten.");
        var result=input with {Notes=[..(input.Notes??[]).Where(x=>x.EvidenceRevision!=revision||x.StepId!=stepId),new(revision,stepId,disposition,note)]};
        _=Review(result);return result;
    }
    public static string Summary(DossierReview review)
    {
        var b=new StringBuilder();b.AppendLine($"{review.Source} | {review.Topic} | {review.Symptom}");
        if(review.VehicleProfileId is {} profile)b.AppendLine($"Manuell zugeordnete lokale Fahrzeugprofil-ID: {profile}");
        b.AppendLine($"Evidenzrevision: {review.EvidenceRevision[..12]} · {review.StaleNotes} ältere Notizen");
        b.AppendLine("Empfehlung: "+(review.Recommended?.Action??"–"));
        b.AppendLine("Nächster nicht dokumentierter Schritt: "+(review.NextUnreviewed?.Action??"keiner – keine Reparaturbestätigung"));
        foreach(var e in review.Primary.Evidence)b.AppendLine($"[{e.State}] {e.Id}: {e.Detail}");
        if(review.RelatedFaults is {} f)b.AppendLine(FaultCases.Summary(f));
        if(review.ReferenceEvidence is {} reference)b.AppendLine(DossierReferences.Summary(reference));
        foreach(var s in review.Steps){b.AppendLine($"[{s.ReviewState}] {s.Id}: {s.Reason}\n  {s.Action}");if(s.Note is {} n)b.AppendLine("  Notiz: "+n.Text);}
        if(review.EventEvidence is {} events)
        {
            b.AppendLine($"Offline-Ereignisse · {events.PackageId} {events.PackageVersion} · {events.PackageSha256} · Aufnahme {events.RecordingSha256}");
            foreach(var r in events.Rules)b.AppendLine($"{r.RuleId}: {r.EventCount} Ereignisse, {r.MatchingFrames}/{r.EligibleFrames} passende Rahmen, {r.UnknownFrames} unbekannt. {r.Rationale}");
            b.AppendLine(events.Limitation);
        }
        if(review.Workflow is {} workflow)b.AppendLine(DeclarativeWorkflow.Summary(workflow));
        if(review.SignalArchive is {} archive)b.AppendLine(SignalObservationArchive.Summary(archive));
        foreach(var d in review.DigitalEvidence)
        {
            b.AppendLine($"Digital: {d.Step} | {d.Source} | {d.Samples} Stichproben | {d.DurationMilliseconds} ms | {d.PhaseFinding?.Result}");
            b.AppendLine(DigitalSignals.PhaseSummary(d));
        }
        foreach(var n in review.OlderNotes)b.AppendLine($"Ältere Revision {n.EvidenceRevision[..12]} · {n.StepId} · {n.Disposition}: {n.Text}");
        foreach(var l in review.Primary.Limits.Concat(review.Limits).Distinct(StringComparer.Ordinal))b.AppendLine("• "+l);return b.ToString();
    }
}
