using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static class ManeuverViewChecks
{
    internal static void Run(Action<bool,string,string> check)
    {
        var time=DateTimeOffset.UnixEpoch;
        var empty=new ManeuverComparison("simulation","simulation",true,0,0,[]);
        VisitManeuversViewModel View(ManeuverComparison report)=>new(report,"A","B");
        var blocked=View(empty with {Compatible=false, UnknownBefore=null, UnknownAfter=null});
        check(!blocked.HasSections && blocked.Rows.Count==0 && blocked.Coverage.Contains("nicht zugeordnet") &&
            blocked.Heading.Contains("keine passenden Paare"),"no-maneuvers-incompatible",blocked.Coverage);
        var partialCounts = View(empty with { UnknownBefore = null, UnknownAfter = 0 });
        check(!partialCounts.Coverage.Contains("links 0") && !partialCounts.Coverage.Contains("Rahmen ohne"),
            "unknown-frame-count-does-not-imply-zero", partialCounts.Coverage);
        var shortRun=View(empty with { UnknownBefore=3,UnknownAfter=1 });
        check(shortRun.Coverage.Contains("Kein ausreichend langer") && shortRun.Coverage.Contains("links 3 · rechts 1"),
            "missing-input-frames",shortRun.Coverage);

        var stop=new ManeuverSection(DrivingMotion.Stationary,OperatingState.LowLoad,EngineTemperatureState.Cold,
            1,4,time,time.AddSeconds(3),0,0,0,0,10);
        var moving=new ManeuverSection(DrivingMotion.Accelerating,OperatingState.PartLoad,EngineTemperatureState.Hot,
            5,8,time.AddSeconds(4),time.AddSeconds(7),30,40,2000,50,115);
        ManeuverValue Value(double number)=>new(number,4,4,0,[]);
        var noData=new ManeuverValue(null,0,4,4,[]);
        var partial=new ManeuverValue(null,1,4,2,["timeout"]);
        var matched=new ManeuverMatch(moving,moving with {MeanLoad=52},[
            new("map","Druck","kPa",partial,noData),
            new("load","Last","%",Value(50),Value(52)),
            new("rpm","Drehzahl","rpm",Value(2000),Value(1999)),
            new("maf","Luftmasse","g/s",Value(1),Value(1.0001)),
            new("oil","Öl","°C",noData,partial with {Absent=0})]);
        var hint = new ManeuverMetric("load", "Last", "%", Value(50), Value(58))
            { Assessment = new(FindingLevel.Notice, 8, 8, "Last geändert.", "Betriebszustand prüfen.") };
        var unavailable = new ManeuverMetric("map", "Druck", "kPa", partial, noData)
            { Assessment = new(FindingLevel.NotAssessable, null, null, "Keine verlässliche Messung.", "") };
        var judged = View(empty with { Sections = [new(moving, moving, [unavailable, hint]),
            new(moving, moving, [unavailable])] });
        check(judged.Heading.Contains("nur Hinweise 1") && !judged.Heading.Contains("auffällig") &&
            judged.Choices[0].Contains("Hinweis (1)") && judged.Choices[1].Contains("Bewertung offen"),
            "maneuver-hint-and-gap-are-distinct", judged.Heading);
        check(judged.Rows[3] is { Notice: true, Abnormal: false, HasReview: true, Difference: "+8 %-Pkt." } &&
            judged.Rows[3].Review.Contains("Schwelle 8 %-Pkt.") && judged.Rows[3].Reason.Contains("Betriebszustand"),
            "maneuver-notice-threshold-has-units", judged.Rows[3].ToString());
        judged.SelectedIndex = 1;
        check(judged.Rows.Last() is { Review: "Bewertung offen", Notice: false, Abnormal: false, Difference: "–" },
            "unassessed-maneuver-not-normal", judged.Rows.Last().ToString());
        var view=View(empty with {Sections=[matched,new(stop,stop,[]),
            new(stop,null,[new("rpm","Drehzahl","rpm",Value(0),null)]),
            new(null,moving,[new("load","Last","%",null,Value(50))])]});
        check(view.Heading.Contains("2 Paare") && view.Coverage.Contains("links 1 · rechts 1") &&
            view.Choices[0].Contains("Beschleunigung · mittlere Last · heiß") &&
            view.Choices[1].Contains("Stand bei 0 1/min · wenig Last · kalt") &&
            view.Choices[2].Contains("nur links") && view.Choices[3].Contains("nur rechts"),
            "maneuver-headings",string.Join(" / ",view.Choices));
        check(view.Rows[3] is {Field:"Last",Difference:"+2 %-Pkt."} &&
            view.Rows[4].Difference=="-1 rpm" && view.Rows[5].Difference.StartsWith("+") &&
            view.Rows[5].Difference!="+0 g/s","maneuver-signed-deltas",string.Join(" / ",view.Rows));
        check(view.Rows[6].Before.Contains("2 nicht enthalten") && view.Rows[6].After=="Nicht enthalten" &&
            view.Rows[6].Difference=="–" && view.Rows[7].After.Contains("timeout") &&
            !view.Rows[7].After.Contains("nicht enthalten"),"maneuver-incomplete-values",view.Rows[6].ToString());
        foreach (var (motion,temperature,label) in new[] {
            (DrivingMotion.Idle,EngineTemperatureState.WarmingUp,"Leerlauf · wenig Last · Warmlauf"),
            (DrivingMotion.RaisedRpm,EngineTemperatureState.Warm,"Erhöhte Drehzahl im Stand · wenig Last · warm"),
            (DrivingMotion.Slowing,EngineTemperatureState.Unknown,"Verzögerung · wenig Last · Temperatur offen") })
        {
            var section=stop with { Motion=motion,Temperature=temperature };
            var one=View(empty with { Sections=[new(section,section,[])] });
            check(one.Choices.Single().Contains(label) && one.Coverage.Contains("Alle erkannten") &&
                one.Heading.EndsWith("1 Paar"),"single-maneuver-"+motion,one.Choices.Single());
        }
        try
        {
            View(empty with { Sections=[new(stop with {Motion=(DrivingMotion)99},null,[])] });
            check(false,"unknown-maneuver-not-silently-classified","invalid motion accepted");
        }
        catch(ArgumentOutOfRangeException e)
        {
            check(e.ParamName=="match","unknown-maneuver-not-silently-classified",e.Message);
        }
        var changes=new List<string?>();
        void Changed(object? sender,System.ComponentModel.PropertyChangedEventArgs args)=>changes.Add(args.PropertyName);
        view.PropertyChanged+=Changed;
        foreach(int index in new[]{-1,4,0})view.SelectedIndex=index;
        check(changes.Count==0 && view.SelectedIndex==0,"ignore-invalid-selection",view.Heading);
        view.SelectedIndex=2;
        check(changes.SequenceEqual(["SelectedIndex","Rows"]) && view.Rows.All(r=>r.After=="–") &&
            view.Rows.Last().Before=="0 rpm","only-before-preserves-zero",view.Rows.Last().ToString());
        view.PropertyChanged-=Changed;
        view.SelectedIndex=3;
        check(changes.Count==2 && view.Rows.All(r=>r.Before=="–") && view.Rows.Last().After=="50 %",
            "only-after-keeps-missing",view.Rows.Last().ToString());

        // Exercise the same presentation through the actual matcher, with deliberately short runs.
        var demo=Telemetry.MakeDemo(1);
        var visit=new VisitSnapshot(Guid.NewGuid(),null,time,VisitOrigin.Example,"Demo","","","","",
            null,"",null,null,null,null);
        TelemetryFrame Sample(int ms,double speed,double rpm=1800,double load=40) =>
            new(time.AddMilliseconds(ms),demo.Frames[0].Values.Select(m=>m with {
                Value=m.Id switch { "speed"=>speed,"rpm"=>rpm,"load"=>load,"coolant"=>88,_=>m.Value }
            }).ToArray());
        VisitSnapshot Save(TelemetryFrame[] frames)=>visit with {Recording=new(Guid.NewGuid(),demo with {Frames=frames})};
        foreach(TelemetryFrame[] frames in new TelemetryFrame[][] {
            [Sample(0,40),Sample(500,40),Sample(1000,40)],
            [Sample(0,30),Sample(1000,32),Sample(2000,34)],
            [Sample(0,46),Sample(1000,44),Sample(2000,42)],
            [Sample(0,30),Sample(3000,32),Sample(6000,34),Sample(9000,36)],
            [Sample(0,0,0),Sample(1000,30),Sample(2000,0,0)],
            [Sample(0,0,800,20),Sample(1000,0,800,80),Sample(2000,0,800,20)] })
        {
            var saved=Save(frames);
            var noPair=View(VisitComparison.Inspect(saved,saved).Maneuvers!);
            check(!noPair.HasSections && noPair.Coverage.Contains("Kein ausreichend langer"),
                "no-false-maneuver-"+frames[0].Values.Single(m=>m.Id=="speed").Value,noPair.Coverage);
        }
        VisitSnapshot At(params int[] times)=>Save(times.Select(t=>Sample(t,40)).ToArray());
        var framesForReview = new[] { 0, 1000, 2000, 11000, 12000, 13000 }.Select(t => Sample(t, 40)).ToArray();
        var altered = framesForReview.Select((f, i) => i < 3 ? f : f with
        {
            Values = f.Values.Select(m => m.Id == "map" ? m with { Value = m.Value + 25 } : m).ToArray()
        }).ToArray();
        var review = View(VisitComparison.Inspect(Save(framesForReview), Save(altered)).Maneuvers!);
        var pressure = review.Rows[3];
        check(review.SelectedIndex == 1 && review.Heading.Contains("auffällig 1") &&
            review.Choices[1].StartsWith("2 · Auffällig (1)") && pressure.Abnormal &&
            pressure.Difference == "+25 kPa" && pressure.Review.Contains("Schwelle 15 kPa") &&
            pressure.Review.Contains("Mediandifferenz +25 kPa") && pressure.Reason.Contains("Umgebungsdruck"),
            "select-first-flagged-pair-and-explain", pressure.ToString());
        review.SelectedIndex = 0;
        check(review.Rows.All(r => !r.HasReview && !r.Abnormal && !r.Notice),
            "switching-pairs-clears-highlights", review.Choices[0]);
        var align=VisitComparison.Inspect(At(0,1000,2000,3000),At(0,900,900,1000,2000,3000));
        check(align.Alignments is [{Matched:4,OnlyAfter:2,MaxDifferenceSeconds:0}] &&
            align.SeriesDetails.Page(1,"Drehzahl").Rows.Select(r=>r.Field.Split(" · ")[0])
                .SequenceEqual(["Messrahmen – ↔ 2","Messrahmen – ↔ 3"]),
            "skip-later-duplicate-group-for-closer-time",string.Join(" / ",align.Alignments));
    }
}
