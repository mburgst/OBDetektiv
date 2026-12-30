using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OBDetektiv.Core;

// A cycle freezes the original recording and the definitions used to interpret it.
// Neither a cycle nor its comparison is an input to any hardware gate.
public sealed record GraCycleContext(string? VehicleProfileId, string CycleId, string Conditions,
    string ReportedCruise, decimal? SupplyVolts);
public sealed record GraCycle(string Schema, GraCycleContext Context, GraCapture Capture, DefinitionCatalog Catalog);
public sealed record GraCycleInfo(GraCycleContext Context, string Revision, string? CapturedUtc,
    GraIdentity[] Identities, string BrakeComparison, string[] BrakeDifferences, string NextCheck);
public sealed record GraComparisonRow(string Module, string Step, GraTrack? A, GraTrack? B,
    string State, string? Reason, string[] ChangedPhases, string[] UnknownPhases)
{
    internal bool ExpectedInFirstCycle => A?.State == "expected";

    // Do not infer a comparison from the label alone if a report lost one side.
    internal string ComparisonState => State is "same" or "changed" && (A is null || B is null)
        ? "incomplete" : State;
}
public sealed record GraCycleComparison(string Schema, string Source, GraCycleInfo A, GraCycleInfo B,
    GraComparisonRow[] Rows, int Changed, int Same, int Incomplete, int Blocked, string NextCheck, string Limit)
{
    public NextInvestigation Investigation => NextInvestigation.FromCycles(this);
    public required GraFollowUp Plan { get; init; }
}

public static class GraCycles
{
    public const string Schema = "autodiag.gra-cycle.v1";
    public const string Conditions = "stationary-ignition-on-engine-off-automatic";
    private const int MaxBytes = 1_000_000;

    public static GraCycle Create(GraCapture capture, DefinitionCatalog catalog, string? profile,
        string cycleId, string reported, decimal? volts)
    {
        var cycle = new GraCycle(Schema, new(profile,cycleId,Conditions,reported,volts),capture,catalog);
        _ = Review(cycle);
        // Keep unrelated definitions out of the private file.
        var ids = capture.Sequences.SelectMany(s=>s.Bindings).Select(b=>b.DefinitionId).ToHashSet(StringComparer.Ordinal);
        return cycle with { Catalog = catalog with { Signals = catalog.Signals.Where(d=>ids.Contains(d.Id)).ToArray() } };
    }

    public static GraReview Review(GraCycle cycle)
    {
        if (cycle is not { Schema: Schema, Context: {} context, Capture: {} capture, Catalog: {} catalog } ||
            context.Conditions != Conditions || context.ReportedCruise is not ("unknown" or "working" or "failed") ||
            context.SupplyVolts is < 0 or > 40 || context.CycleId is not {Length: > 0 and <= 48} ||
            context.CycleId.Trim() != context.CycleId || context.CycleId.Any(char.IsControl))
            throw new InvalidDataException("Ungültiger Zündzyklus, Standkontext oder Spannungswert.");
        bool validProfile = Guid.TryParseExact(context.VehicleProfileId,"N",out var id) &&
            id != Guid.Empty && context.VehicleProfileId == id.ToString("N");
        if (capture.Source=="simulation" ? context.VehicleProfileId!=null : !validProfile)
            throw new InvalidDataException("Ungeprüfte Aufnahmen brauchen eine lokale Profil-ID. Simulationen bleiben ohne Fahrzeugprofil.");
        var review=GraRecording.Review(capture,catalog);
        if (review.Tracks.Length==0 || !review.Tracks.Any(t=>t.Definition!=null))
            throw new InvalidDataException("Zündzyklus benötigt Signalphasen und mindestens eine zugeordnete Definition.");
        return review;
    }

    public static GraCycle Load(string path) => Parse(OfflineEvidenceFiles.ReadJson(path,MaxBytes));

    public static GraCycle Parse(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length>MaxBytes) throw new InvalidDataException("Zyklusdatei zu groß.");
        if(bytes.StartsWith(Encoding.UTF8.Preamble))bytes=bytes[3..];
        try
        {
            var cycle=JsonSerializer.Deserialize<GraCycle>(bytes,GraRecording.Options)
                ?? throw new InvalidDataException("Leere Zyklusdatei.");
            _=Review(cycle);
            return cycle;
        }
        catch(JsonException ex){throw new InvalidDataException("Ungültiger Zündzyklus bei "+ex.Path,ex);}
    }

    public static void SaveNew(GraCycle cycle,string path)
    {
        _=Review(cycle);
        string text=ReportJson.Serialize(cycle);
        if (Encoding.UTF8.GetByteCount(text)>MaxBytes) throw new InvalidDataException("Zyklusdatei zu groß.");
        DiagnosticDossier.SaveNewText(OfflineEvidenceFiles.JsonPath(path),text);
    }

    internal static string Revision<T>(T value) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(value, GraRecording.Options)));

    public static GraCycleComparison Compare(GraCycle first,GraCycle second)
    {
        var a=Review(first);
        var b=Review(second);
        if (a.Source!=b.Source || first.Context.VehicleProfileId!=second.Context.VehicleProfileId)
            throw new InvalidDataException("Unterschiedliche Quelle oder Fahrzeugprofile. Kein Vergleich.");
        if (string.Equals(first.Context.CycleId,second.Context.CycleId,StringComparison.OrdinalIgnoreCase) ||
            Revision(first.Capture)==Revision(second.Capture) ||
            a.CapturedUtc!=null && b.CapturedUtc!=null &&
                DateTimeOffset.Parse(a.CapturedUtc,System.Globalization.CultureInfo.InvariantCulture)==
                DateTimeOffset.Parse(b.CapturedUtc,System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidDataException("Zwei unterschiedliche Zündzyklen und Aufnahmen erforderlich.");
        static GraCycleInfo Info(GraCycle cycle,GraReview review) => new(cycle.Context,Revision(cycle),review.CapturedUtc,
            review.Identities,review.BrakeComparison,review.BrakeDifferences,review.NextCheck);

        var ordered=CompareTracks(a,b);
        int Count(string state)=>ordered.Count(r=>r.State==state);
        var plan=GraFollowUp.Build(ordered,a,b,first.Context,second.Context);
        return new("autodiag.gra-comparison.v1",a.Source,Info(first,a),Info(second,b),ordered,
            Count("changed"),Count("same"),Count("incomplete"),Count("blocked"),Next(ordered,a,b,plan),
            "A und B sind die gewählte Reihenfolge. Profil, Zündwechsel, Spannung und GRA-Funktion sind Angaben zur Aufnahme. Keine Synchronität, Ursache oder Reparatur belegt.")
            {Plan=plan};
    }

    internal static GraComparisonRow[] CompareTracks(GraReview a,GraReview b)
    {
        var rows=new List<GraComparisonRow>();
        var keys=a.Tracks.Concat(b.Tracks).Select(t=>(t.Signal.Channel,t.Signal.Step)).Distinct();
        foreach(var (module,step) in keys)
        {
            GraTrack? Find(GraReview review)=>Array.Find(review.Tracks,t=>t.Signal.Channel==module && t.Signal.Step==step);
            var left=Find(a);
            var right=Find(b);
            if(left==null || right==null)
            {
                rows.Add(new(module,step,left,right,"incomplete","Spur fehlt in "+(left==null?"A":"B"),[],[..DigitalSignals.Phases]));
                continue;
            }
            string? blocked=Incompatible(a.Identities.Single(m=>m.Module==module),b.Identities.Single(m=>m.Module==module),left,right);
            if(blocked!=null)
            {
                rows.Add(new(module,step,left,right,"blocked",blocked,[],[]));
                continue;
            }
            var changed=new List<string>();
            var gaps=new List<string>();
            for(int i=0;i<DigitalSignals.Phases.Count;i++)
            {
                if(left.Points[i].Active is not bool x || right.Points[i].Active is not bool y)
                    gaps.Add(DigitalSignals.Phases[i]);
                else if(x!=y)changed.Add(DigitalSignals.Phases[i]);
            }
            var state=gaps.Count>0 ? "incomplete" : changed.Count>0 ? "changed" : "same";
            rows.Add(new(module,step,left,right,state,null,changed.ToArray(),gaps.ToArray()));
        }
        // Phase differences remain visible within incomplete tracks, but do not count as complete tracks.
        // Keep the corresponding column / motor or brake channel next to the finding.
        static int Priority(GraComparisonRow row)=>row.ChangedPhases.Length>0?0:row.State=="blocked"?1:
            row.State=="incomplete"?2:!row.ExpectedInFirstCycle?3:4;
        return rows.GroupBy(r=>DigitalSignals.Pedal(r.Step)?"brake":r.Step)
            .OrderBy(g=>g.Min(Priority)).ThenBy(g=>g.Key,StringComparer.Ordinal)
            .SelectMany(g=>g.OrderBy(Priority).ThenBy(r=>r.Module,StringComparer.Ordinal).ThenBy(r=>r.Step,StringComparer.Ordinal))
            .ToArray();
    }

    internal static string? Incompatible(GraIdentity a,GraIdentity b,GraTrack x,GraTrack y)
    {
        if(a.Responder!=b.Responder)return "Antwort-ID weicht ab";
        if(a.Candidate==null || b.Candidate==null)return "Steuergerätekennung unvollständig";
        if(a.Candidate!=b.Candidate || a.Software!=b.Software)return "Steuergerät oder Softwarestand weicht ab";
        if(x.Definition==null || y.Definition==null || x.Definition.Ecu!=a.Candidate || y.Definition.Ecu!=b.Candidate)
            return "Passende Definition fehlt";
        if(x.Binding!=y.Binding || x.Definition!=y.Definition)return "Definition, Herkunft oder Polarität weicht ab";
        return null;
    }

    private static string Next(GraComparisonRow[] rows,GraReview a,GraReview b,GraFollowUp plan)
    {
        if(plan.SupplyStops.Length>0)
            return $"Stopp · {string.Join(" und ",plan.SupplyStops)} · Manuelle Spannung außerhalb 11,8–15,5 V. Versorgung separat klären.";
        if(a.BrakeDifferences.Length>0 || b.BrakeDifferences.Length>0)
            return "Bremskanäle weichen innerhalb einer Aufnahme ab. Betroffene Phasen und Polarität beider Kanäle prüfen.";
        if(rows.Any(r=>DigitalSignals.Pedal(r.Step) && r.ChangedPhases.Length>0))
            return "Bremssignal unterscheidet sich. Pedalstellung und zweiten Bremskanal in derselben Phase vergleichen.";
        foreach(var r in rows.Where(r=>r.State=="changed" && !DigitalSignals.Pedal(r.Step)))
        {
            var counterpart=rows.FirstOrDefault(c=>c.Module!=r.Module && c.Step==r.Step);
            if(counterpart is not {State:"same",A.State:"expected",B.State:"expected"})continue;
            var contrast=plan.Contrasts.FirstOrDefault(c=>c.Module==r.Module && c.Step==r.Step);
            var name=GraFollowUp.Name(r.Module,r.Step);
            if(contrast?.Pattern is "working-only" or "both")
                return $"{name} · Bedienfolge und Polarität mit der funktionierenden Gegenprobe abgleichen.";
            if(r.Module=="16")
                return $"{name} · Lenksäule unterschiedlich, Motor in beiden Zyklen wie erwartet. Zuordnung und Bedienphasen prüfen.";
            return $"{name} · Motorwert unterschiedlich, Lenksäule in beiden Zyklen wie erwartet. Zuordnung, Weiterleitung und Freigabe prüfen.";
        }
        if(rows.Any(r=>r.ChangedPhases.Length>0))return "Markierte Phasen mit der Bedienfolge abgleichen. Motor und Lenksäule getrennt beurteilen.";
        if(rows.Any(r=>r.State=="blocked"))return "Zuordnung der gesperrten Spuren überprüfen. Dafür ist keine Änderung ableitbar.";
        if(rows.Any(r=>r.State=="incomplete"))return "Messlücken in den betreffenden Phasen klären. Fehlende Werte belegen keinen Wechsel.";
        if(rows.Any(r=>!r.ExpectedInFirstCycle))return "Gleiche, aber auffällige Verläufe. Bedienfolge und Signalbelegung prüfen.";
        if(plan.Open.Length>0)return plan.Open[0];
        return "Erfasste Zustände stimmen überein. Bei unterschiedlicher Funktion GRA-Freigabe und Sperrgrund separat prüfen.";
    }
}

public static class GraCycleLab
{
    public static readonly IReadOnlyList<(string Id,string Label)> Cases=Array.AsReadOnly(new[]
    {
        ("set","SET fällt im Motor aus"),("brake","Bremskanäle weichen ab"),("gap","Timeout bei SET"),
        ("software","Abweichender Softwarestand"),("same","Gleiche Signale trotz Ausfall"),
        ("partial","Bremsabweichung mit Messlücke")
    });

    public static GraCycle Example(string scenario,string slot)
    {
        if(!Cases.Any(c=>c.Id==scenario) || slot is not ("A" or "B"))throw new ArgumentException("Unbekanntes Szenario oder Zyklus.");
        bool first=slot=="A";
        var (capture,catalog)=GraLab.Example(first ? "expected" : scenario switch
        {
            "set"=>"transfer","brake"=>"brake","gap"=>"timeout","software"=>"mismatch",
            "partial"=>"brake-gap",_=>"expected"
        });
        capture=capture with {CapturedUtc=first ? "2026-01-02T08:30:00Z" : "2026-01-02T16:00:00Z"};
        return GraCycles.Create(capture,catalog,null,"Demo-"+slot,first?"working":"failed",first?12.62m:12.34m);
    }

    public static GraCycleComparison Run(string scenario)=>GraCycles.Compare(Example(scenario,"A"),Example(scenario,"B"));
    public static bool Passed(string scenario,GraCycleComparison r) => r.Source=="simulation" && scenario switch
    {
        "set"=>r.Changed==1 && r.Same==11 && r.Rows[0] is { Module:"01",Step:"set",ChangedPhases:["during"] },
        "brake"=>r.Changed==1 && r.B.BrakeComparison=="disagree",
        "gap"=>r.Incomplete==1 && r.Changed==0 && r.Rows[0].UnknownPhases is ["during"],
        "software"=>r.Blocked==7 && r.Same==5 && r.Changed==0,
        "same"=>r.Same==12 && r.Changed==0,
        "partial"=>r.Incomplete==2 && r.Changed==0 && r.B.BrakeDifferences is ["during"] &&
            r.Rows.Any(row=>row.Step=="brake-pedal" && row.ChangedPhases is ["during"] && row.UnknownPhases is ["after"]),
        _=>false
    };
}
