using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Text;
using System.Text.Json;

internal static class StandSessionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action,string reason)
        {
            try {action();}catch(InvalidDataException){check(true,"Stand log rejects "+reason);return;}
            check(false,"Stand log accepted "+reason);
        }
        var a=StandSessions.Example("A");
        var b=StandSessions.Example("B");
        var pair=StandSessions.Review(a,b);
        var utf8 = Encoding.UTF8.GetBytes(ReportJson.Serialize(a));
        var bom = StandSessions.Parse([..Encoding.UTF8.Preamble, ..utf8]);
        check(bom.CycleId == a.CycleId && StandSessions.Review(bom).A.Revision == pair.A.Revision,
            "An optional UTF-8 preamble keeps stand evidence unchanged");
        Reject(() => StandSessions.Review(b with { IgnitionUtc = "2026-01-02T08:29:00Z" }, a),
            "an overlap when the later cycle is selected first");
        Reject(() => StandSessions.Review(a with { ReportedCruise = "failed" }), "changed function within a linked cycle");
        Reject(() => StandSessions.Review(a with { Supply = null, IgnitionUtc = "2026-01-02T08:31:00Z" }),
            "signals alone already precede ignition");
        var at = DateTimeOffset.Parse("2026-01-02T08:26:00Z");
        var conflict = new SupplyReview("simulation",
            [new(at, 12.5m, "within-development-limits"), new(at, 12.4m, "within-development-limits")],
            12.4m, 12.5m, "Synthetic duplicate time");
        var duplicate = StandSessions.Review(a with { Supply = JsonSerializer.SerializeToElement(conflict, ReportJson.Options) });
        check(duplicate.A.Supply is { TimeConflict: true } && duplicate.Findings.Any(s => s.Contains("Zeitfolge")),
            "Duplicate measurement times remain visible in stand log findings");
        var single = StandSessions.Review(a, b with { Gra = null });
        check(single.Signals is null && single.A.Gra != null && single.B?.Gra == null &&
            single.Findings.Any(s => s.Contains("kein Vergleich")), "One linked cycle provides no signal comparison");
        check(pair is {Source:"simulation",Signals.Changed:1,B.ReportedCruise:"failed"} &&
            pair.Findings.Any(s=>s.Contains("Beide Male Hebel EIN") && s.Contains("nur in B")),"Matched switch position does not explain intermittent failure");
        check(StandSessions.Review(b,a).Findings.Any(s=>s.Contains("nur in A")),"Reversed selection preserves failed slot");
        check(StandSessions.Review(a,b with {LeverBefore="unknown"}).Findings.All(s=>!s.Contains("Beide Male")),"No inferred switch state");
        var profile=Guid.NewGuid().ToString("N");
        var first=StandSessions.Create(profile,"Start1",null,"on","unknown","open-timeout","<script>test</script>",null,null);
        var second=first with {CycleId="Start2",Stop="none",ReportedCruise="failed"};
        var early=StandSessions.Review(first,second);
        check(early is {Source:"offline-unverified",A.Supply:null,A.IgnitionUtc:null,A.HasStop:true,Signals:null} &&
            early.NextCheck.Contains("Stopp") && early.Findings.Any(s=>s.Contains("unbekannt")),"Timeout record needs neither invented time nor voltage");
        check(early.Html().Contains("&lt;script&gt;") && !early.Html().Contains("<script>") &&
            !early.Html().Contains(profile) && !pair.Html().Contains("62F187"),"Printable log escapes note and omits raw identity and profile ID");
        check(StandSessions.Review(first,second with {ReportedCruise="unknown"}).Findings.Any(s=>s.Contains("unbekannt")),
            "Unobserved status not assumed failed");
        Reject(()=>StandSessions.Review(first,second with {VehicleProfileId=Guid.NewGuid().ToString("N")}),"mixed profile");
        Reject(()=>StandSessions.Review(a,first),"mixed sources");
        Reject(()=>StandSessions.Review(first with {VehicleProfileId=null}),"missing local profile");
        Reject(()=>StandSessions.Review(a with {VehicleProfileId=profile}),"profile on simulation");
        Reject(()=>StandSessions.Review(first,second with {CycleId="start1"}),"reused cycle name");
        Reject(()=>StandSessions.Review(first with {LeverBefore="auto"}),"unknown lever category");
        Reject(()=>StandSessions.Review(first with {Note=new string('x',401)}),"oversize note");
        Reject(()=>StandSessions.Review(first with {Stop="ok"}),"manual success authorization");
        Reject(()=>StandSessions.Review(first with {IgnitionUtc="2026-01-02T08:30:00"}),"timezone omitted");
        Reject(()=>StandSessions.Review(a with {IgnitionUtc="2026-01-02T09:00:00Z"}),"evidence before ignition");
        Reject(()=>StandSessions.Review(a,b with {IgnitionUtc=a.IgnitionUtc}),"same ignition UTC");
        Reject(()=>StandSessions.Review(a,b with {IgnitionUtc="2026-01-02T08:29:00Z"}),"cross-cycle overlap");
        Reject(()=>StandSessions.Review(b with {Gra=a.Gra}),"wrong GRA cycle");
        Reject(()=>StandSessions.Review(a with {ReportedCruise="unknown"}),"conflicting GRA function");
        Reject(()=>StandSessions.Review(first with {Gra=a.Gra}),"simulated GRA as vehicle record");
        Reject(()=>StandSessions.Review(first with {Supply=a.Supply}),"simulation in archived supply");
        Reject(()=>StandSessions.Review(a,b with {IgnitionUtc=null,Supply=a.Supply}),"same measurement assigned twice");
        var power=new SupplyReview(ElmReading.Live,[new(null,11.79m,"voltage-out-of-range")],11.79m,11.79m,"");
        var low=second with {Supply=JsonSerializer.SerializeToElement(power,ReportJson.Options)};
        var warning=StandSessions.Review(low);
        check(early.StopChecks is [{Slot:"A",Kind:"open-timeout",Probes.Length:0}] &&
            early.Html().Contains("Fehlercode") && early.NextCheck.Contains("kein ECU-Befund"),"No vehicle conclusion from open timeout");
        check(warning.StopChecks is [{Kind:"supply",Probes:[1]}] && warning.NextCheck.Contains("Versorgung"),"Low supply gets specific next check");
        check(pair.StopChecks.Length==0 && pair.Html().Contains("Nur bei gemeldetem Ausfall (B)"),"Report contrasts without artificial stop");
        var lowManual=b with {Gra=b.Gra! with {Context=b.Gra!.Context with {SupplyVolts=11.79m}}};
        var manual=StandSessions.Review(a,lowManual);
        check(manual.StopChecks is [{Slot:"B",Kind:"supply",Probes.Length:0}] && manual.B is {ManualVoltageStop:true,Supply.FirstStop:null} &&
            manual.Html().Contains("11,79 V") && manual.B.Supply.Min==12.34m,"Manual low value distinct from normal adapter observation");
        var release=StandSessions.Review(a with {Stop="communication"},lowManual with {Stop="release"});
        check(release.StopChecks is [{Slot:"B",Kind:"release"},{Kind:"supply"},{Slot:"A",Kind:"communication"}] &&
            release.Signals?.Changed==1 && release.NextCheck.Contains("nicht erneut öffnen") && !release.Html().Contains("Weiterleitung"),
            "Release has priority across slots and retained offline evidence");
        StandSession Recorded(string origin,params SupplyPoint[] points)=>second with
            {Supply=JsonSerializer.SerializeToElement(new SupplyReview(origin,points,points.Min(p=>p.Volts),
                points.Max(p=>p.Volts),""),ReportJson.Options)};
        var multiple=StandSessions.Review(Recorded(ElmReading.Live,new(null,11.79m,"close-failed"),
            new(null,null,"voltage-timeout"),new(null,null,"voltage-unsupported"),new(null,12.4m,"within-development-limits")));
        check(multiple.StopChecks is [{Kind:"release",Probes:[1]},{Kind:"supply",Probes:[1]},{Kind:"voltage",Probes:[2,3]}],
            "Do not lose low reading on failed release or erase a stop with later success");
        foreach(var (state,kind) in new[]{("identity-invalid","identity"),("identity-timeout","identity"),
            ("port-unavailable","port"),("unexpected-input","input"),("communication-error","communication"),
            ("voltage-invalid","voltage"),("voltage-unavailable","voltage"),("api-mismatch","api")})
        {
            var origin=state is "api-mismatch" or "voltage-unavailable"?"hardware-probe":ElmReading.Live;
            var review=StandSessions.Review(Recorded(origin,new SupplyPoint(null,null,state)));
            check(review.StopChecks.Single().Kind==kind && review.A.Supply?.Min==null,"Specific offline follow-up for "+state);
        }
        check(warning.A is {HasStop:true,Supply.FirstStop:1} && warning.NextCheck.Contains("Stopp"),"Voltage stop independent of manual field");
        var other=first with {Supply=JsonSerializer.SerializeToElement(power with {Source="hardware-probe"},ReportJson.Options)};
        check(StandSessions.Review(low,other).Findings.Any(s=>s.Contains("Adapterwege")),"Different voltage origins remain separate");
        var invalid=power with {Max=30};
        Reject(()=>StandSessions.Review(low with {Supply=JsonSerializer.SerializeToElement(invalid,ReportJson.Options)}),"forged nested maximum");
        var raw=ReportJson.Serialize(a);
        StandSession Parse(string text)=>StandSessions.Parse(Encoding.UTF8.GetBytes(text));
        check(StandSessions.Review(Parse(raw),b).A.Revision==pair.A.Revision,"Embedded series and signal revision round trip");
        Reject(()=>Parse(raw.Insert(1,"\"cycleId\":\"dup\",")),"duplicated field");
        Reject(()=>Parse(raw.Insert(1,"\"authorize\":true,")),"permission field");
        Reject(()=>StandSessions.Parse(new byte[StandSessions.MaxBytes+1]),"oversize file");
        var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        StandSessions.SaveNew(first,file);
        try
        {
            try { StandSessions.SaveNew(second,file);check(false,"Stand log overwritten"); }
            catch(IOException){check(StandSessions.Load(file).CycleId=="Start1","Existing stand session survives second save");}
        }
        finally { File.Delete(file); }
        check(NavigationCatalog.Search("Standprotokoll").Single().Index==5,"Stand log discoverable under reports");
    }
}
