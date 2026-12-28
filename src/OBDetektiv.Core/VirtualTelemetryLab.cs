namespace OBDetektiv.Core;

public sealed record TelemetryLabScenario(string Id,string Label,string Topic,string Context,string Description);
public static class VirtualTelemetryLab
{
    public static IReadOnlyList<TelemetryLabScenario> Scenarios{get;}=Array.AsReadOnly(new TelemetryLabScenario[]{
        new("warmup","Kühlmittel: Warmlauf","coolant","cold-start","Synthetischer ansteigender Temperaturverlauf."),
        new("coolant-low","Kühlmittel: niedriges Plateau","coolant","cold-start","Anstieg mit niedrigerem Plateau; kein bestätigter Thermostatdefekt."),
        new("coolant-flat","Kühlmittel: unverändertes Signal","coolant","cold-start","Konstante Temperatur bei simuliertem Motorlauf."),
        new("voltage-steady","Bordnetz: stabile Spannung","battery","engine-running","Synthetischer stabiler Spannungsverlauf."),
        new("voltage-dips","Bordnetz: Spannungseinbrüche","battery","engine-running","Wiederkehrende synthetische Spannungseinbrüche bei Motorlauf."),
        new("voltage-gap","Bordnetz: Aufzeichnungslücke","battery","engine-running","Zeitlücke ohne künstlich ergänzte Messrahmen.")});
    public static TelemetryRecording Create(string id)
    {
        if(!Scenarios.Any(x=>x.Id==id))throw new InvalidDataException("Unbekanntes virtuelles Messszenario.");
        var start=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
        var frames=new List<TelemetryFrame>(181);
        for(int i=0;i<=180;i++)
        {
            if(id=="voltage-gap"&&i is >=60 and <=100)continue;
            double t=i*5, rpm=1600+200*Math.Sin(i/12.0),load=35+15*Math.Sin(i/12.0);
            double coolant=id switch{"coolant-flat"=>20,"coolant-low"=>20+50*(1-Math.Exp(-t/150)),_=>20+70*(1-Math.Exp(-t/150))};
            double voltage=14.1+0.08*Math.Sin(i/5.0);
            if(id=="voltage-dips"&&i%40 is >=15 and <=20)voltage-=2.2;
            var sample = new Sample(i,rpm,load,coolant,voltage);
            var values=ObdMode01.Pids.Select(p=>new Measurement(p.Key,p.Label,p.Unit,
                Math.Round(sample.Value(p.Key),3),"synthetic")).ToArray();
            frames.Add(new(start.AddSeconds(t),values));
        }
        var rec=new TelemetryRecording("autodiag.telemetry.v1","simulation",Demo.Vehicle,frames.ToArray());
        Telemetry.Validate(rec);return rec;
    }
    internal readonly record struct Sample(int Index, double Rpm, double Load, double Coolant, double Voltage)
    {
        internal double Value(string key) => key switch
        {
            "rpm" => Rpm, "load" => Load, "coolant" => Coolant, "voltage" => Voltage,
            "speed" => 70 + 10 * Math.Sin(Index / 12.0), "maf" => 18 + Load / 2,
            "map" => 100 + Load, "iat" => 20 + Index * 5.0 / 120,
            _ => throw new InvalidOperationException("Unbekannte Laborgröße.")
        };
    }

    public static DossierInput Dossier(string id)
    {
        var scenario=Scenarios.SingleOrDefault(x=>x.Id==id)??throw new InvalidDataException("Unbekanntes virtuelles Messszenario.");
        return DiagnosticDossier.NewTelemetry(scenario.Topic,Create(id),scenario.Context);
    }
}
