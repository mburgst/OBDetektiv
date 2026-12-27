using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class OfflineProtocolChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,reason);return; }
            check(false,reason);
        }

        // Validate the public handshake as data. No executable or driver is started.
        foreach (var arch in new[] { "x86","x64","arm64" })
        {
            var fields = new Dictionary<string,object> {
                ["version"]=AppVersion.Value, ["architecture"]=arch.ToUpperInvariant(), ["nativeMessageSize"]=4152,
                ["mode"]="read-only-development", ["elm327"]=true, ["elmMode03"]=true, ["elmLive"]=true, ["elmData"]=true,
                ["elmLiveExtended"]=true, ["pinnedEcu"]=true, ["hardwareProbe"]=true, ["gatewayLab"]=GatewayRehearsal.Schema };
            void Validate() => WorkerCompatibility.Validate(ReportJson.Serialize(fields),arch,requireElm:true,requireEcuBinding:true,
                requireElmFaults:true,requireGatewayLab:true,requireElmLive:true,requireElmData:true,requireElmLiveExtended:true);
            Validate();
            foreach (var (key,value) in fields.ToArray())
            {
                fields.Remove(key);
                Reject(Validate,"Missing "+key+" on "+arch);
                fields[key]=false;
                Reject(Validate,"Wrong status type or capability "+key+" on "+arch);
                fields[key]=value;
            }
            Validate();
        }
        foreach (var bad in new[] { new string(' ',16385), "[]", "{", "null" })
            Reject(() => WorkerCompatibility.Validate(bad,"x64"), "Worker handshake malformed");
        Reject(() => WorkerCompatibility.Validate("{}","ia64"),"Unsupported architecture");

        var start = new RouteEvent(1,RouteEventKind.WriteAccepted);
        var end = new RouteEvent(15,RouteEventKind.FinalReply);
        var trace = new RouteTimeline("autodiag.route-timeline.v1",[start,end],0,15);
        var evidence = RouteCheck.Interpret([0x41,0,8,0,0,1],"offline-unverified") with { Timeline=trace };
        foreach (var bad in new[] { evidence with { Schema="bad" },evidence with { Source="unknown" }, evidence with { ResponseHex="" },
            evidence with { ResponseHex=new string('0',8192) }, evidence with { ResponseHex="00f" }, evidence with { ResponseHex="GG" },
            evidence with { SupportedPids=null! }, evidence with { Route="other" }, evidence with { Outcome="negative" } })
            Reject(() => RouteTimelineReview.Replay(bad),"Contradictory route evidence");
        foreach (var invalid in new[] { trace with { Schema="unsupported" }, trace with { Events=null! }, trace with { Events=[start] },
            trace with { Events=Enumerable.Repeat(start,129).ToArray() }, trace with { ElapsedMs=-1 }, trace with { ElapsedMs=120001 },
            trace with { OmittedEvents=-1 }, trace with { OmittedEvents=1 }, trace with { Events=[null!,end] },
            trace with { Events=[start,new(4,(RouteEventKind)255),end] }, trace with { Events=[start,new(5,RouteEventKind.EmptyRead,7),end] },
            trace with { Events=[start,end with { DriverStatus=0 }] }, trace with { Events=[start,end,end] },
            trace with { Events=[start,start,end] },trace with { Events=[start,end with { ElapsedMs=16 }] },
            trace with { Events=[start,end with { Kind=RouteEventKind.Deadline }] } })
            Reject(() => RouteTimelineReview.Validate(invalid,"positive"), "Timeline limits, order and terminal state");
        var bounded = new RouteTimeline(trace.Schema,[start,..Enumerable.Repeat(new RouteEvent(2,RouteEventKind.EmptyRead,16),127)],1,120000);
        RouteTimelineReview.Validate(bounded,"positive");
        Reject(() => RouteTimelineReview.Validate(bounded with { Events=[..bounded.Events.Take(127),end] },"positive"), "Truncation after terminal event");
        Reject(() => RouteTimelineReview.Validate(trace,"not-known"), "Unknown route outcome");
        foreach (int status in new[] { 0,9,16 })
        {
            var accepted = evidence with { Timeline=trace with { Events=[start,new(12,RouteEventKind.EmptyRead,status),end] } };
            var review = RouteTimelineReview.Analyze(new ScriptedRouteTransport(accepted));
            check(review.Source=="offline-unverified" && review.RecordedEvents==3 && !RouteCheck.IsPositive(accepted),"Recorded route stays offline "+status);
        }

        var utc=DateTimeOffset.UnixEpoch.AddDays(20000);
        var port=new ElmPort("COM98",new string('F',64));
        var adapter=ElmLab.Run("normal").Result with { Source=ElmReading.Live,Port=port.Port, IdentityUtc=utc,VoltageUtc=utc.AddSeconds(1) };
        var history=new SupplyHistory();
        Reject(() => history.AppendElmVoltage(port,12m,utc), "No supply before selection");
        foreach (var wrong in new[] { adapter with { Source="simulation" }, adapter with { Port="COM96" }, adapter with { Voltage=-1 },
            adapter with { Voltage=41 },adapter with { Voltage=null },adapter with { VoltageUtc=DateTimeOffset.MinValue } })
            Reject(() => history.Append(port,wrong),"Wrong supply origin or bounds");
        foreach (var value in new[] { 0m,11.799m,11.8m,15.5m,15.501m,40m })
        {
            history.Clear();
            history.Append(port,adapter);
            var pair=history.AppendElmVoltage(port,value,utc.AddSeconds(2));
            check(pair.Points.Length==2 && pair.FirstStop==(value is <11.8m or >15.5m ? 2 : (int?)null),"Second voltage boundary "+value);
        }
        Reject(() => history.AppendElmVoltage(port with { Binding="wrong" },12m,utc),"No unbound voltage");
        Reject(() => history.AppendElmVoltage(port with { Port="COM97" },12m,utc),"No cross-port voltage");
        Reject(() => history.AppendElmVoltage(port,-0.01m,utc),"Negative voltage");
        Reject(() => history.AppendElmVoltage(port,40.01m,utc),"Oversized voltage");
        var binding=new ProbeDriverBinding("fixture",Path.GetFullPath("fixture.dll"),new string('B',64));
        var probe=new ProbeResult("hardware-probe","fixture","version","dll","04.04","ok",12.6,"ok")
            { DriverSha256=binding.Sha256, VoltageUtc=utc };
        foreach (var wrong in new[] { probe with { DriverId="other" },probe with { Source="other" },probe with { SupplyVoltage=double.NaN },
            probe with { SupplyVoltage=-1 },probe with { SupplyVoltage=40.1 },probe with { DriverSha256=null } })
            Reject(() => history.Append(binding,wrong),"Invalid probe binding or voltage");
        check(history.Append(binding,probe).Points.Length==1, "Source transition clears voltage series");
        check(history.Append(binding,probe with { SupplyVoltage=null, VoltageUtc=null, VoltageStatus="timeout" }).FirstStop==2,
            "Missing supply cannot be treated as numeric");
        foreach (var (state,value) in new[] { ("within-development-limits",(decimal?)null),("within-development-limits",11m),
            ("within-development-limits",15.6m), ("timeout",12.6m) })
            check(new SupplyReview("simulation",[new(null,value,state)],null,null,"").FirstStop==1,"Unknown or unsafe reading must stop");

        var temp=Directory.CreateTempSubdirectory("obdetektiv-journal-");
        try
        {
            var path=Path.Combine(temp.FullName,"journal.jsonl");
            string Line(string stage,string state,int ms) => ReportJson.Serialize(new { schema="autodiag.worker-stage.v1",stage,state,
                utc=utc.AddMilliseconds(ms) }).Replace("\r","").Replace("\n","");
            string Journal(params string[] actions) => string.Join("\n",actions.Select((item,index) =>
            {
                var parts=item.Split('/');
                return Line(parts[0],parts[1],index);
            }))+"\n";
            Reject(() => ProbeEvidenceReview.Load(null,null),"Missing probe inputs");
            foreach (var (actions,finding) in new (string[],string)[] {
                ([],"no-probe-phases"),(["Open/Enter"],"ambiguous"),
                (["Process/Enter","Open/Enter","Process/Cancelled"],"worker-cancelled"),
                (["Process/Enter","Open/Enter","Process/TimedOut"],"worker-timeout"),
                (["Process/Enter","Open/Enter"],"missing-return"),
                (["Process/Enter","Open/Enter","Open/Failed","Process/Failed"],"open-failed"),
                (["Process/Enter","Open/Enter","Open/Completed","Version/Enter","Version/Failed","Close/Enter","Close/Completed","Process/Failed"],"phase-failed"),
                (["Process/Enter","Open/Enter","Open/Completed","Version/Enter","Version/Completed","Close/Enter","Close/Failed","Process/Failed"],"phase-failed"),
                (["Process/Enter","Open/Enter","Open/Completed","Process/Completed"],"ambiguous"),
                (["Process/Enter","Open/Completed","Process/Failed"],"ambiguous"),
                (["Process/Enter","Open/Enter","Version/Completed","Process/Failed"],"ambiguous"),
                (["Process/Enter","Open/Enter","Open/Completed","Version/Enter","Version/Completed","Close/Enter","Close/Completed","Process/Completed"],"returned"),
                (["Process/Enter","Open/Enter","Open/Completed","Version/Enter","Version/Completed","Close/Enter","Close/Completed"],"incomplete") })
            {
                File.WriteAllText(path,Journal(actions));
                var report=ProbeEvidenceReview.Load(null,path);
                string text=ProbeEvidenceReview.Summary(report);
                check((report.Journal?.Timeline?.Finding ?? report.Journal?.State)==finding && text.Contains("Keine Adapterantwort"),"Journal finding "+finding+" for "+string.Join(",",actions));
            }
            foreach (var text in new[] { Journal("Process/Enter","Process/Enter"),Journal("Process/Failed","Process/Failed"),
                Journal("Process/Enter","Open/Enter","Open/Enter","Process/Completed"), Journal("Process/Enter","Open/TimedOut"),
                Journal("Process/Enter","Process/Failed","Open/Enter"),Journal("Process/Enter","Close/Completed"),
                Line("Process","Enter",5)+"\n"+Line("Open","Enter",2)+"\n"+Line("Open","Failed",1) })
                check(WorkerJournalReview.Parse(text).Warnings.Count>0,"Contradictory event order produces warnings");
            foreach (var malformed in new[] { Line("unknown","Enter",1),Line("Open","bad",1),new string(' ',WorkerJournalReview.MaxBytes+1),
                Line("Open","Enter",1).Replace("autodiag.worker-stage.v1","wrong"),Line("Open","Enter",1).Replace("+00:00","+01:00") })
                Reject(() => WorkerJournalReview.Parse(malformed),"Malformed journal metadata");
        }
        finally { temp.Delete(true); }
    }
}
