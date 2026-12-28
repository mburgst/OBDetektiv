using OBDetektiv.Core;
using System.Globalization;

namespace OBDetektiv.J2534;

// Readings are sparse observations from already completed adapter checks, never a polling loop.
public sealed record SupplyPoint(DateTimeOffset? Utc, decimal? Volts, string State);
public sealed record SupplyReview(string Source, SupplyPoint[] Points, decimal? Min, decimal? Max, string Summary)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int? FirstStop
    {
        get
        {
            int index=Array.FindIndex(Points,IsStop);
            return index<0?null:index+1;
        }
    }
    internal static bool IsStop(SupplyPoint point)=>point.State!="within-development-limits" || point.Volts is null or <11.8m or >15.5m;
    public string Schema => "autodiag.supply-review.v1";
    public void SaveNew(string path) => DiagnosticDossier.SaveNewText(path,ReportJson.Serialize(this));
}

public sealed class SupplyHistory
{
    private readonly Queue<SupplyPoint> _points = new();
    private object? _selection;
    private string? _source;
    public const int Limit = 16;

    public void Clear()
    {
        _points.Clear();
        _selection = null;
        _source = null;
    }

    public SupplyReview Append(ProbeDriverBinding binding, ProbeResult result)
    {
        if (result.Source != "hardware-probe" || result.DriverId != binding.DriverId ||
            !ProbeDriverBinding.MatchesHash(result.DriverSha256,binding.Sha256) ||
            result.SupplyVoltage is double v && (!double.IsFinite(v) || v is < 0 or > 40))
            throw new InvalidDataException("Spannungsbefund passt nicht zur J2534-Vorbereitung.");
        return Add(binding, result.Source, new(result.VoltageUtc,
            result.VoltageStatus == "ok" ? (decimal?)result.SupplyVoltage : null, result.Assessment.State));
    }

    public SupplyReview Append(ElmPort port, ElmReading reading)
    {
        if (!port.Valid() || reading.Source != ElmReading.Live || reading.Port != port.Port ||
            reading.Voltage is < 0 or > 40)
            throw new InvalidDataException("Spannungsbefund passt nicht zur ELM-Auswahl.");
        return Add(port, reading.Source, new(reading.VoltageUtc,reading.Voltage,
            reading.Opened && !reading.Closed ? "close-failed" : reading.State));
    }

    public SupplyReview AppendElmVoltage(ElmPort port,decimal value,DateTimeOffset utc)
    {
        if(!port.Valid() || value is <0 or >40 || !Equals(_selection,port) || _source!=ElmReading.Live)
            throw new InvalidDataException("Spannung passt nicht zur ELM-Probe.");
        return Add(port,ElmReading.Live,new(utc,value,value is <11.8m or >15.5m?"voltage-out-of-range":"within-development-limits"));
    }

    private SupplyReview Add(object selection, string source, SupplyPoint sample)
    {
        if (sample.Utc is {} t && (sample.Volts == null || t.Offset != TimeSpan.Zero || t == DateTimeOffset.MinValue))
            throw new InvalidDataException("Spannungszeit muss zu einem Messwert gehören und in UTC vorliegen.");
        if (!Equals(_selection,selection) || source != _source) Clear();
        _selection = selection;
        _source = source;
        if (_points.Count == Limit) _points.Dequeue();
        _points.Enqueue(sample);
        return Describe(source,_points.ToArray());
    }

    internal static SupplyReview Describe(string source, SupplyPoint[] points)
    {
        static string Volts(decimal? value) => value is {} v
            ? v.ToString("0.00#", CultureInfo.GetCultureInfo("de-DE"))+" V" : "Spannung unbekannt";
        var min=points.Min(p=>p.Volts);
        var max=points.Max(p=>p.Volts);
        var label=source switch { "simulation"=>"SIMULATION", ElmReading.Live=>"ELM327", _=>"J2534" };
        var readings=points.TakeLast(4).Select(p =>
            (p.Utc is {} time ? $"{time:HH:mm:ss} " : "") + Volts(p.Volts) +
            (SupplyReview.IsStop(p) ? " (Stopp)" : ""));
        string range=points.Count(p=>p.Volts!=null)>1 ? $" · Min {Volts(min)} · Max {Volts(max)}" : "";
        string count=points.Length==1 ? "1 Einzelprobe" : $"{points.Length} Einzelproben";
        return new(source,points,min,max,
            $"{label} · {count}{range}\n" + string.Join("  →  ",readings));
    }
}

public sealed record StandRehearsal(string Source, string Scenario, string Stage, SupplyReview Supply,
    string? Route, GraIdentity? Engine, string Advice, bool Passed);

public static class StandTestLab
{
    public static readonly IReadOnlyList<(string Id,string Label)> Cases=Array.AsReadOnly(new[]
    {
        ("open-timeout","Timeout beim Öffnen"),
        ("voltage-drop","Spannungsabfall auf 11,79 V"),
        ("route-silent","Keine Antwort auf PID 00"),
        ("part-pending","Teilenummer ohne finale Antwort"),
        ("identity","Motoridentität vollständig")
    });

    public static string OpenTimeoutAdvice =>
        "Stopp beim Öffnen des GD101. Keine ECU-Abfrage. Andere Diagnosesoftware, USB-Zuordnung und Versorgung prüfen. Keine automatische Wiederholung.";

    public static StandRehearsal Run(string id) =>
        Rehearse(id, VirtualProbeLab.Run, VirtualAdapterLab.Run, GraLab.Run);

    internal static StandRehearsal Rehearse(string id, Func<string, ProbeLabRun> probe,
        Func<string, AdapterLabResult> adapter, Func<string, GraReview> identity)
    {
        if (!Cases.Any(x=>x.Id==id)) throw new ArgumentException("Unbekannte Standtest-Simulation.");
        var points = new List<SupplyPoint>();
        string? route=null;
        GraIdentity? engine=null;
        StandRehearsal Finish(string stage,string advice,bool passed) =>
            new("simulation",id,stage,SupplyHistory.Describe("simulation",points.ToArray()),route,engine,advice,passed);
        var first = probe(id=="open-timeout" ? "open-timeout" : "nominal");
        points.Add(new(null,(decimal?)first.SupplyVoltage,first.Outcome));
        if (first.Outcome!="within-development-limits")
            return Finish("open",OpenTimeoutAdvice,id=="open-timeout" && first.MatchesExpectation &&
                first.Errors.Any(e=>e.Contains("0x00000009")) && first.Phases.All(p=>p.Stage=="Open"));
        if (id=="voltage-drop")
        {
            var low=probe("voltage-low");
            points.Add(new(null,(decimal?)low.SupplyVoltage,low.Outcome));
            return Finish("voltage","Stopp vor PID 00. Versorgung prüfen. Zwei Einzelwerte belegen keinen Batteriedefekt.",
                first.MatchesExpectation && low.MatchesExpectation && low.Outcome=="voltage-out-of-range" && low.SupplyVoltage==11.79);
        }
        var test=adapter(id=="route-silent" ? "silent" : "positive");
        route=test.Outcome;
        if (route!="positive")
            return Finish("route","Stopp bei PID 00. Keine Motoridentifikation aus einer fehlenden Antwort ableiten.",
                id=="route-silent" && first.MatchesExpectation && test.MatchesExpectation && test.Writes==1 && route=="no-final-response");
        var review=identity(id=="part-pending" ? "pending" : "identity");
        engine=review.Identities.Single(m=>m.Module=="01");
        return Finish("identity",engine.Candidate==null
            ? "PID 00 positiv. Teilenummer noch offen. Keine Signalzuordnung möglich."
            : $"PID 00 positiv. Motor 01 · {engine.Part.Text} · SW {engine.Version.Text}. Exakte Signaldefinitionen und Herkunft prüfen.",
            first.MatchesExpectation && test.MatchesExpectation && (id=="part-pending"
                ? engine.Candidate==null && engine.Part.Quality=="pending" : id=="identity" && engine.Candidate!=null));
    }
}
