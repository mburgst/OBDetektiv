namespace OBDetektiv.J2534;

public sealed record ProbeLabScenario(string Id,string Label,string ExpectedOutcome);
public sealed record ProbeLabPhase(string Stage,string State);
public sealed record ProbeLabRun(string Source,string Scenario,string Outcome,string? ApiVersion,double? SupplyVoltage,
    string? VoltageStatus,ProbeAssessment? SimulatedAssessment,IReadOnlyList<ProbeLabPhase> Phases,IReadOnlyList<string> Errors,bool MatchesExpectation);

public static class VirtualProbeLab
{
    private const string OpenOk="Open:Enter Open:Completed",VersionOk="Version:Enter Version:Completed",
        VoltageOk="Voltage:Enter Voltage:Completed",CloseOk="Close:Enter Close:Completed";
    private const string Complete=OpenOk+" "+VersionOk+" "+VoltageOk+" "+CloseOk;
    internal sealed record Fixture(ProbeLabScenario Scenario,string ExpectedTrace,double? ExpectedVolts=null,int ExpectedErrors=0,
        string Api="04.04",uint? Millivolts=12600,int VoltageCode=0,int OpenCode=0,int VersionCode=0,int CloseCode=0,bool VoltageThrows=false);

    private static readonly Fixture[] Fixtures=[
        new(new("nominal","API und Spannung plausibel","within-development-limits"),Complete,12.6),
        new(new("api-mismatch","Abweichende API","api-mismatch"),Complete,12.6,Api:"05.00"),
        new(new("no-voltage-export","Keine Spannungsfunktion","voltage-unavailable"),OpenOk+" "+VersionOk+" "+CloseOk,Millivolts:null),
        new(new("voltage-status-error","Treiber meldet Spannungsfehler","voltage-unavailable"),Complete,VoltageCode:1),
        new(new("voltage-zero","Gemessener Nullwert","voltage-out-of-range"),Complete,0,Millivolts:0),
        new(new("voltage-high","Spannung über Entwicklungsgrenze","voltage-out-of-range"),Complete,15.6,Millivolts:15600),
        new(new("voltage-implausible","Unplausibler Rohwert","voltage-unavailable"),Complete,Millivolts:40001),
        new(new("open-fails","Öffnen fehlgeschlagen","probe-failed"),"Open:Enter Open:Failed",ExpectedErrors:1,OpenCode:8),
        new(new("version-fails","Versionsabfrage fehlgeschlagen","probe-failed"),OpenOk+" Version:Enter Version:Failed "+CloseOk,ExpectedErrors:1,VersionCode:1),
        new(new("voltage-throws","Ausnahme in der Spannungsphase","probe-failed"),OpenOk+" "+VersionOk+" Voltage:Enter Voltage:Failed "+CloseOk,ExpectedErrors:1,VoltageThrows:true),
        new(new("close-fails","Schließen fehlgeschlagen","probe-failed"),OpenOk+" "+VersionOk+" "+VoltageOk+" Close:Enter Close:Failed",ExpectedErrors:1,CloseCode:7),
        new(new("version-and-close-fail","Versionsabfrage und Schließen fehlgeschlagen","probe-failed"),OpenOk+" Version:Enter Version:Failed Close:Enter Close:Failed",
            ExpectedErrors:2,VersionCode:1,CloseCode:7),
        new(new("open-timeout","Timeout beim Öffnen · 0x00000009","probe-failed"),"Open:Enter Open:Failed",ExpectedErrors:1,OpenCode:9),
        new(new("voltage-low","Spannung unter Entwicklungsgrenze · 11,79 V","voltage-out-of-range"),Complete,11.79,Millivolts:11790)
    ];

    public static IReadOnlyList<ProbeLabScenario> Scenarios{get;}=Array.AsReadOnly(Fixtures.Select(x=>x.Scenario).ToArray());
    public static IReadOnlyList<ProbeLabRun> Suite()=>Fixtures.Select(x=>Run(x)).ToArray();

    public static ProbeLabRun Run(string id)=>Run(Fixtures.SingleOrDefault(x=>x.Scenario.Id==id)
        ??throw new ArgumentException("Unbekanntes Szenario für die simulierte Adapterprobe."));

    private const uint Handle=42;
    internal static T WithHandle<T>(uint device,T value)=>device==Handle?value:
        throw new InvalidOperationException("Falscher simulierter Geräte-Handle.");

    internal static ProbeLabRun Run(Fixture fixture)
    {
        var phases=new List<ProbeLabPhase>();
        string[] errors=[];
        ProbeResult? result=null;
        (int Status,uint Millivolts) ReadVoltage(uint device)
        {
            if(fixture.VoltageThrows)throw new IOException("Synthetische Ausnahme in der Spannungsphase.");
            return WithHandle(device,(fixture.VoltageCode,fixture.Millivolts!.Value));
        }
        try
        {
            result=AdapterProbeSequence.Run("simulation","probe-lab",()=> (fixture.OpenCode,Handle),
                device=>WithHandle(device,fixture.CloseCode),
                device=>WithHandle(device,new ProbeVersionReading(fixture.VersionCode,"fixture-fw","fixture-dll",fixture.Api)),
                ()=>fixture.Millivolts is null?null:ReadVoltage,
                (stage,state)=>phases.Add(new(stage.ToString(),state.ToString())));
        }
        catch(AggregateException ex){errors=ex.Flatten().InnerExceptions.Select(e=>e.Message).ToArray();}
        catch(Exception ex) when(ex is IOException or InvalidOperationException){errors=[ex.Message];}
        var assessment=result is null?null:ProbeAssessment.ReviewReportedValues(result.ApiVersion,result.SupplyVoltage,result.VoltageStatus);
        string outcome=assessment?.State??"probe-failed";
        string trace=string.Join(' ',phases.Select(x=>x.Stage+":"+x.State));
        bool matches=outcome==fixture.Scenario.ExpectedOutcome&&trace==fixture.ExpectedTrace&&errors.Length==fixture.ExpectedErrors&&
            result?.SupplyVoltage==fixture.ExpectedVolts&&(result is null||result.Assessment.State=="invalid-source");
        return new("simulation",fixture.Scenario.Id,outcome,result?.ApiVersion,result?.SupplyVoltage,result?.VoltageStatus,
            assessment,phases.AsReadOnly(),Array.AsReadOnly(errors),matches);
    }

    public static string Summary(ProbeLabRun run)
    {
        var scenario=Scenarios.Single(x=>x.Id==run.Scenario);
        var lines=new List<string>
        {
            $"SIMULATION · {scenario.Label}",
            $"Erwartet {scenario.ExpectedOutcome} · erhalten {run.Outcome}",
            run.MatchesExpectation?"Erwartung erfüllt":"Abweichung"
        };
        if(run.SimulatedAssessment is {} assessment)
        {
            string volts=run.SupplyVoltage is double value?value.ToString("F2",System.Globalization.CultureInfo.CurrentCulture)+" V":"unbekannt";
            lines.Add($"Synthetische Versorgungsspannung {volts} · {run.VoltageStatus}");
            lines.Add(assessment.Detail);
        }
        lines.Add(string.Join(" → ",run.Phases.Select(phase=>$"{phase.Stage} {phase.State}")));
        lines.AddRange(run.Errors);
        return string.Join('\n',lines);
    }
}
