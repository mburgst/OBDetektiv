using System.Text.Json;
using System.Text.Json.Serialization;
namespace OBDetektiv.Core;

public enum Scenario { Healthy, ResumeFault, BrakeStuck, NoData }
public enum Observation { NotTested, Changed, NoChange, Missing }
public record Step(string Id, string Label, string Instruction);
public record StepResult(string Id, string Label, Observation Observation, bool? Before, bool? During, DateTimeOffset? CapturedAt);
public record DiagnosticReport(string Schema, string Source, string Vehicle, Scenario Scenario, DateTimeOffset CreatedAt, IReadOnlyList<StepResult> Results, IReadOnlyList<string> Findings);
public record Module(string Address, string Name, string Status);
public record Fault(string Address, string Code, string Description);
public static class Demo
{
    public const string Vehicle = "Audi Q5 8R · 2.0 TDI · 2010";
    public const string Source = "simulation";
    public static readonly IReadOnlyList<Module> Modules = Array.AsReadOnly(new Module[] {
        new("01", "Motorelektronik", "Simuliert"), new("03", "ABS / ESP", "Simuliert"),
        new("16", "Lenksäulenelektronik", "Simuliert"), new("19", "CAN-Gateway", "Simuliert") });
    public static IReadOnlyList<Fault> Faults(Scenario scenario) => scenario switch {
        Scenario.ResumeFault => [new("16", "DEMO-RESUME", "Synthetischer Hinweis: RESUME-Signal unverändert")],
        Scenario.BrakeStuck => [new("01", "DEMO-BRAKE", "Synthetischer Hinweis: Bremssignal bleibt aktiv")],
        _ => [] };
}
public interface ICruiseSignalSource
{
    (bool? Before, bool? During) Sample(string stepId);
}
public sealed class SimulatedCruiseSource(Scenario scenario) : ICruiseSignalSource
{
    public (bool?, bool?) Sample(string stepId) => scenario switch {
        Scenario.NoData => (null, null),
        _ when stepId == "off" => (true,false),
        Scenario.ResumeFault when stepId == "resume" => (false,false),
        Scenario.BrakeStuck when stepId == "brake" => (true,true),
        _ => (false,true) };
}
public sealed class CruiseSession
{
    public static readonly IReadOnlyList<Step> Steps = Array.AsReadOnly(new Step[] {
        new("on", "GRA EIN", "Tempomat einschalten."),
        new("off", "GRA AUS", "Tempomat ausschalten."),
        new("set", "SET", "SET kurz betätigen."),
        new("resume", "RESUME", "RESUME betätigen."),
        new("plus", "Geschwindigkeit +", "Hebel in Richtung + bewegen."),
        new("minus", "Geschwindigkeit −", "Hebel in Richtung − bewegen."),
        new("cancel", "CANCEL", "Tempomat vorübergehend unterbrechen."),
        new("brake", "Bremspedal", "Bremspedal im Stand betätigen.") });
    private readonly Dictionary<string,StepResult> _results = new();
    private readonly ICruiseSignalSource _source;
    public Scenario Scenario { get; }
    public CruiseSession(Scenario scenario) { Scenario=scenario; _source=new SimulatedCruiseSource(scenario); }
    public IReadOnlyList<StepResult> Results => Steps.Select(s => _results.TryGetValue(s.Id,out var v) ? v : new StepResult(s.Id,s.Label,Observation.NotTested,null,null,null)).ToArray();
    public StepResult Capture(string id)
    {
        var step=Steps.SingleOrDefault(x=>x.Id==id) ?? throw new ArgumentException("Unbekannter Prüfschritt: "+id);
        var (before,during)=_source.Sample(id);
        var observation=before is null || during is null ? Observation.Missing : before!=during ? Observation.Changed : Observation.NoChange;
        return _results[id]=new(id,step.Label,observation,before,during,DateTimeOffset.UtcNow);
    }
    public DiagnosticReport Report()
    {
        var results=Results; var findings=new List<string>();
        foreach(var x in results.Where(x=>x.Observation==Observation.NoChange))
            findings.Add(x.Id=="brake" && x.Before==true ? "Bremssignal bleibt im Demo-Test aktiv. Pedalschalter und Signalpfad prüfen; kein Teiletausch allein aus diesem Befund." : $"{x.Label}: Im Demo-Test keine Signaländerung. Hebel, Leitungen, Eingangssignal und Messwertzuordnung unterscheiden.");
        if(results.Any(x=>x.Observation==Observation.Missing)) findings.Add("Messdaten fehlen. Keine Aussage über die Funktion möglich.");
        if(results.Any(x=>x.Observation==Observation.NotTested)) findings.Add("Prüfung unvollständig.");
        if(results.All(x=>x.Observation==Observation.Changed)) findings.Add("Alle simulierten Prüfsignale wechseln. Reale Freigabebedingungen sind damit nicht geprüft.");
        return new("autodiag.report.v1",Demo.Source,Demo.Vehicle,Scenario,DateTimeOffset.UtcNow,results,findings);
    }
}
public static class ReportJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented=true, Converters={new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)} };
    public static string Serialize<T>(T value)=>JsonSerializer.Serialize(value,Options);
    public static void Save(DiagnosticReport report,string path)=>File.WriteAllText(path,Serialize(report));
    public static DiagnosticReport Load(string path)
    {
        if(new FileInfo(path).Length>16*1024*1024)throw new InvalidDataException("Bericht zu groß.");
        return Parse(File.ReadAllText(path));
    }
    public static DiagnosticReport Parse(string json)
    {
        var report=JsonSerializer.Deserialize<DiagnosticReport>(json,Options) ?? throw new InvalidDataException("Leerer Bericht.");
        if(report.Schema!="autodiag.report.v1" || report.Source!=Demo.Source || report.Vehicle!=Demo.Vehicle || !Enum.IsDefined(report.Scenario) || report.Results is null || report.Findings is null || report.Results.Count!=CruiseSession.Steps.Count || report.Results.Any(x=>x is null) || report.Results.Select(x=>x.Id).Distinct().Count()!=CruiseSession.Steps.Count) throw new InvalidDataException("Nur vollständige Demo-Berichte der Version 1 werden unterstützt.");
        foreach(var x in report.Results){var step=CruiseSession.Steps.SingleOrDefault(s=>s.Id==x.Id);var expected=x.CapturedAt is null?Observation.NotTested:x.Before is null||x.During is null?Observation.Missing:x.Before!=x.During?Observation.Changed:Observation.NoChange;if(step is null||step.Label!=x.Label||expected!=x.Observation||(x.CapturedAt is null&&(x.Before is not null||x.During is not null)))throw new InvalidDataException("Inkonsistenter Prüfschritt.");}
        return report;
    }
}
