namespace OBDetektiv.Core;

public sealed record GraContrast(string Module,string Step,string FailedSlot,string Pattern,string Finding);

// A checklist for the automatic stand test. It is not a list of supported DIDs or requests.
public sealed record GraFollowUp(int Complete,int Planned,string FunctionContext,string[] Open)
{
    public GraContrast[] Contrasts { get; init; }=[];
    public static bool OutsideSupplyRange(decimal? volts)=>volts is <11.8m or >15.5m;
    public string[] SupplyStops { get; init; }=[];

    // Compare each full track with the expected operating sequence. The symptom is reported,
    // never inferred from the lever position or from the order in which the files were opened.
    private static IEnumerable<GraContrast> CompareReports(GraComparisonRow[] rows,string first,string second)
    {
        if(first=="unknown" || second=="unknown" || first==second)yield break;
        var (failed,working)=first=="failed"?("A","B"):("B","A");
        foreach(var row in rows)
        {
            if(row.State is not ("changed" or "same") || row.A==null || row.B==null)continue;
            bool failureExpected=(failed=="A"?row.A:row.B).State=="expected";
            bool workingExpected=(working=="A"?row.A:row.B).State=="expected";
            if(failureExpected && workingExpected)continue;
            var (pattern,text)=workingExpected
                ? ("failed-only",$"Nur bei gemeldetem Ausfall ({failed}) auffällig.")
                : failureExpected
                    ? ("working-only",$"Nur bei gemeldeter Funktion ({working}) auffällig. Gegenbefund zur Ausfallvermutung.")
                    : ("both","In beiden Zyklen auffällig. Die Auffälligkeit allein trennt die Zustände nicht.");
            yield return new(row.Module,row.Step,failed,pattern,Name(row.Module,row.Step)+" · "+text);
        }
    }

    private static readonly (string Module,string Step)[] Targets=[
        ("01","brake-light"),("01","brake-pedal"),
        ("01","on"),("16","on"),("01","set"),("16","set"),
        ("01","resume"),("16","resume"),("01","cancel"),("16","cancel"),("01","off"),("16","off")];

    public static string Name(string module,string step)=>module+" "+Control(step);
    internal static string Control(string step)=>step switch
    {
        "brake-light"=>"Bremslicht","brake-pedal"=>"Bremspedal","on"=>"EIN","off"=>"AUS",_=>step.ToUpperInvariant()
    };
    public static string Phases(IEnumerable<string> phases)=>string.Join(", ",phases.Select(phase=>
        phase switch {"before"=>"vorher","during"=>"während","after"=>"danach",_=>throw new ArgumentException("Phase unbekannt.")}));

    internal static GraFollowUp Build(GraComparisonRow[] rows,GraReview a,GraReview b,GraCycleContext first,GraCycleContext second)
    {
        var open=new List<string>();
        var indexed=rows.ToDictionary(r=>(r.Module,r.Step));
        int complete=0;
        foreach(var key in Targets.Concat(indexed.Keys.Except(Targets)))
        {
            string signal=Name(key.Module,key.Step);
            if(!indexed.TryGetValue(key,out var row))
            {
                open.Add($"{signal} · In A und B nicht erfasst. Verfügbarkeit und Zuordnung klären.");
                continue;
            }
            if(row.State=="blocked")
            {
                open.Add($"{signal} · Vergleich gesperrt. {row.Reason}.");
                continue;
            }
            if(row.ComparisonState=="incomplete")
            {
                void Gap(string slot,GraTrack? track)
                {
                    if(track==null){open.Add($"{signal} · Spur in {slot} fehlt.");return;}
                    var gaps=track.Points.Select((p,i)=>(p,i)).Where(x=>x.p.Active==null)
                        .Select(x=>$"{Phases([DigitalSignals.Phases[x.i]])} ({x.p.Quality})").ToArray();
                    if(gaps.Length>0)open.Add($"{signal} · {slot} prüfen · "+string.Join(", ",gaps)+".");
                }
                Gap("A",row.A);
                Gap("B",row.B);
            }
            else if(Targets.Contains(key))complete++;
            if(row.ChangedPhases.Length>0)
                open.Add($"{signal} · Unterschied {Phases(row.ChangedPhases)}. Bedienung und Signalweg abgleichen.");
            else if(row.ComparisonState=="same" && row.A!.State!="expected")
                open.Add($"{signal} · Beide Verläufe auffällig. Bedienfolge und Polarität prüfen.");
        }
        void BrakePair(string slot,GraReview review)
        {
            if(review.BrakeComparison=="not-paired" && review.Tracks.Count(t=>DigitalSignals.Pedal(t.Signal.Step))==2)
                open.Add($"{slot} · Beide Bremskanäle liegen getrennt vor. Gemeinsame Antwort für den Paarvergleich fehlt.");
            if(review.BrakeDifferences.Length>0)
                open.Add($"{slot} · Bremskanäle weichen {Phases(review.BrakeDifferences)} voneinander ab.");
        }
        BrakePair("A",a);
        BrakePair("B",b);
        var function=first.ReportedCruise=="unknown" || second.ReportedCruise=="unknown"
            ?"GRA-Funktion mindestens einmal unbekannt. Gegenprobe offen."
            :first.ReportedCruise==second.ReportedCruise
                ?"Gleiche Funktion gemeldet. Eine Gegenprobe mit anderem Verhalten fehlt."
                :$"Ausfall für {(first.ReportedCruise=="failed"?"A":"B")} gemeldet. Unterschiede belegen keine Ursache.";
        var stops=new List<string>();
        if(OutsideSupplyRange(first.SupplyVolts))stops.Add("A");
        if(OutsideSupplyRange(second.SupplyVolts))stops.Add("B");
        return new(complete,Targets.Length,function,open.ToArray())
        {
            Contrasts=CompareReports(rows,first.ReportedCruise,second.ReportedCruise).ToArray(),
            SupplyStops=stops.ToArray()
        };
    }
}
