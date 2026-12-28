using OBDetektiv.Core;
using static OBDetektiv.Core.FindingLevel;

internal static class AnalysisBoundaryChecks
{
    internal static void Run(Action<bool,string> check)
    {
        // Use the ordinary capture schema, including the distinction between absent and unsupported.
        var start = DateTimeOffset.UnixEpoch.AddDays(19_000);
        TelemetryRecording Series(int n, Func<int, Dictionary<string,double?>> values, int day=0, int seconds=1)
        {
            TelemetryFrame Frame(int i)
            {
                var fields = values(i);
                var readings = ObdMode01.Live(true).Where(p => fields.ContainsKey(p.Key) || ObdMode01.Pids.Contains(p))
                    .Select(p => new Measurement(p.Key,p.Label,p.Unit,fields.GetValueOrDefault(p.Key),
                        fields.GetValueOrDefault(p.Key) is null ? "unsupported" : "ok")).ToArray();
                return new(start.AddDays(day).AddSeconds(i*seconds),readings);
            }
            return new("autodiag.telemetry.v1",ElmLive.SimulationSource,"Synthetic A",Enumerable.Range(0,n).Select(Frame).ToArray());
        }
        void Level(string prefix, FindingLevel expected, string reason, Dictionary<string,double?> data,
            EngineKind engine=EngineKind.Unknown, bool? turbo=null, int n=6)
        {
            var report = LiveAnalysis.Analyze(Series(n,_=>data),engine,2,turbo);
            var finding = report.Findings.Single(f=>f.Area.StartsWith(prefix,StringComparison.Ordinal));
            check(finding.Level==expected && finding.LevelText.Length>0, $"{reason} expects {expected}, got {finding.Level}");
        }
        foreach (var (delta,expected) in new[] { (5,Normal),(6,Notice),(10,Notice),(11,Abnormal),(-6,Notice),(-11,Abnormal) })
            Level("Sensorabgleich",expected,"Pressure deviation "+delta,new()
                { ["rpm"]=0,["speed"]=0,["baro"]=100,["map"]=100+delta });
        Level("Sensorabgleich",NotAssessable,"Barometer without MAP",new() { ["rpm"]=0,["speed"]=0,["baro"]=99 });
        Level("Sensorabgleich",NotAssessable,"No coolant reference",new()
            { ["rpm"]=0,["speed"]=0,["iat"]=20,["ambient"]=5 });
        check(!LiveAnalysis.Analyze(Series(5,_=>new(){["rpm"]=0,["speed"]=0})).Findings.Any(f=>f.Area.StartsWith("Sensorabgleich")),
            "No key-on assessment without observations");
        foreach (var (oil,expected) in new[] { (124,Normal),(125,Notice),(139,Notice),(140,Abnormal) })
            Level("Motoröl",expected,"Oil "+oil,new(){["oil"]=oil});
        foreach (var (a,b,expected) in new[] { (0,0,Normal),(10,0,Normal),(8,-8,Notice),(-4,-15,Notice),
            (20,5,Notice),(5,-21,Abnormal),(-21,0,Abnormal) })
            Level("Gemisch",expected,$"Paired trim banks {a}/{b}",new()
                { ["rpm"]=900,["coolant"]=78,["stft1"]=a,["ltft1"]=0,["stft2"]=b,["ltft2"]=0 });
        foreach (var (rpm,temp) in new[] { (500,70),(900,69) })
            Level("Gemisch",NotAssessable,$"No warm running measurements at {rpm}/{temp}",
                new(){["rpm"]=rpm,["coolant"]=temp,["stft1"]=10,["ltft1"]=15});
        foreach (var (diff,turbo,expected) in new (int,bool?,FindingLevel)[] { (29,null,NotAssessable),(29,false,Normal),
            (30,null,Normal),(29,true,Abnormal),(30,true,Notice),(59,true,Notice),(60,true,Normal) })
            Level("Ladedruck unter Last",expected,$"Boost differential {diff}, turbo {turbo}",
                new(){["rpm"]=2000,["load"]=95,["speed"]=80,["map"]=100+diff,["baro"]=100},turbo:turbo,n:3);

        // At 100 kPa, 20 °C, 1200 rpm and two litres the ideal airflow is about 23.8 g/s.
        foreach (var (mass,egr,expected) in new[] { (10,0,Abnormal),(14,0,Notice),(20,0,Normal),(28,0,Notice),
            (32,0,Abnormal),(5,30,Notice),(15,30,Normal),(29,30,Notice) })
            Level("Luftmasse",expected,$"Airflow {mass}, EGR {egr}",new()
                { ["coolant"]=82,["maf"]=mass,["rpm"]=1200,["map"]=100,["iat"]=20,["load"]=30,["egr-cmd"]=egr },EngineKind.Diesel);
        check(LiveAnalysis.VolumetricEfficiency(20,800,0,20,2)==null &&
            LiveAnalysis.VolumetricEfficiency(20,800,100,20,0)==null &&
            LiveAnalysis.VolumetricEfficiency(20,800,100,-280,2)==null,"No air mass ratio for invalid physical inputs");
        var spread = LiveAnalysis.Analyze(Series(8,i=>new(){["rpm"]=i%2==0?770:830,["speed"]=0,
            ["voltage"]=i%2==0?13.5:14.5,["coolant"]=85}));
        foreach (var area in new[]{"Leerlauf","Bordnetz"})
            check(spread.Findings.Single(f=>f.Area.StartsWith(area)).Level==Notice,"Moderate fluctuations "+area);

        TelemetryRecording Warm(int day, int minutes, double end=85, double? speed=0) =>
            Series(121,i=>new() { ["speed"]=speed, ["rpm"]=800, ["coolant"]=Math.Min(end,20.0+i*15.0/minutes) },day,15);
        void Compare(TelemetryRecording a,TelemetryRecording b,ThermostatChange expected,string name,
            ThermostatConditions? before=null,ThermostatConditions? after=null)
        {
            var report=ThermostatComparison.Compare(a,b,before,after);
            check(report.Change==expected && report.ChangeText.Length>0 && report.Caveats.Any(c=>c.Contains("SIMULATION")),
                $"{name} expects {expected}, got {report.Change} ({report.Before.Verdict}/{report.After.Verdict})");
        }
        foreach(var (minutes,change) in new[] { (8,ThermostatChange.Improved),(9,ThermostatChange.Unchanged),
            (11,ThermostatChange.Unchanged),(12,ThermostatChange.Worse) })
            Compare(Warm(0,10),Warm(1,minutes),change,"Time to warm "+minutes);
        foreach (var (from,to,change) in new[] { (70,70,ThermostatChange.Unchanged),(65,70,ThermostatChange.Improved),
            (70,65,ThermostatChange.Worse),(77,85,ThermostatChange.Improved),(85,77,ThermostatChange.Worse) })
            Compare(Warm(0,10,from),Warm(1,10,to),change,$"Plateau {from} -> {to}");
        var stored = new ThermostatConditions(FaultCodes:["P0128"]);
        Compare(Warm(0,10,70),Warm(1,10),ThermostatChange.Improved,"Warm milestone returned",stored,stored);
        Compare(Warm(0,10),Warm(1,10,70),ThermostatChange.Worse,"Warm milestone lost",stored,stored);
        var blocked = ThermostatChange.NotComparable;
        Compare(Warm(0,10),Warm(1,10,speed:null),blocked,"Missing speed");
        Compare(Warm(0,10),Warm(1,10),blocked,"Ambient threshold",new(15),new(25));
        Compare(Warm(0,10),Warm(1,10),ThermostatChange.Unchanged,"Ambient within threshold",new(15),new(24.9));
        foreach (var code in new[]{"P0118","P0217"})
        {
            var hint=new ThermostatConditions(FaultCodes:[code]);
            Compare(Warm(0,10),Warm(1,10),blocked,"First code "+code,hint);
            Compare(Warm(0,10),Warm(1,10),blocked,"Second code "+code,null,hint);
        }
        var shortSeries=Warm(1,10);
        Compare(Warm(0,10),shortSeries with {Frames=shortSeries.Frames.Take(3).ToArray()},blocked,"Only three readings");
    }
}
