using OBDetektiv.Core;

internal static class ElmLiveChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(string name in ElmLiveLab.Names)
        {
            var trial=ElmLiveLab.Run(name);
            check(trial.Passed,"ELM live values "+name);
        }
        var port=new ElmPort("COM97",new string('B',64));
        var utc=DateTimeOffset.Parse("2026-01-03T09:00:00Z");
        int tick=0;
        ElmExchange Stamp(ElmExchange e)=>e with {ReceivedUtc=e.Outcome=="received"?utc.AddSeconds(2+tick++):null};
        ElmLiveTrace Fixture(string name)
        {
            tick=0;
            var t=ElmLiveLab.Run(name).Result.Trace;
            return new(t.Adapter with {Source=ElmReading.Live,Port=port.Port,IdentityUtc=utc,VoltageUtc=utc.AddSeconds(1)},t.Plan,
                t.Setup.Select(Stamp).ToArray(),t.Bitmaps.Select(Stamp).ToArray(),t.Samples.Select(r=>r.Select(Stamp).ToArray()).ToArray());
        }
        ElmLiveResult Review(ElmLiveTrace t)=>ElmLive.ParseWorker(ReportJson.Serialize(t),port,t.Plan);
        void Reject(Action action,string reason)
        {
            try{action();}catch(InvalidDataException){check(true,reason);return;}
            check(false,reason);
        }

        var warm=Fixture("warm-idle");
        var result=Review(warm);
        var item = warm.Samples[0][0];
        Reject(() => ElmLive.DecodePid(item,"01"), "Reject truncated PID command");
        Reject(() => ElmLive.DecodePid(item,"020C"), "Reject non-Mode-01 command");
        Reject(() => ElmLive.DecodePid(item with { Command = "0100" }, "010C"), "Reject mismatched PID response");
        byte[] firstPage = [0x41,0,0xFF,0xFF,0xFF,0xFF];
        var firstOnly = ElmLive.SupportedPids(firstPage, [], true);
        check(firstOnly.Count > 0 && firstOnly.All(p => p.Id < 0x20) &&
              ElmLive.SupportedPids(firstPage,[null,[],[0x41]],true).SequenceEqual(firstOnly),
              "Missing and truncated bitmap pages cannot enable additional PIDs");
        Reject(() => ElmLive.SupportedPids(firstPage,[[0x41,0x20]],true),
            "A declared but incomplete bitmap is rejected");
        var last=result.Recording!.Frames[^1];
        check(result.State=="ok" && result.Recording.Source==ElmLive.Source && result.Recording.Frames.Count==5 &&
            last.CapturedAt==warm.Samples[^1][^1].ReceivedUtc && result.SecondVoltage==12.48m,
            "Supervisor rebuilds the live recording with real capture times");
        check(last.Values.Single(v=>v.Id=="coolant").Value==88 && last.Values.Single(v=>v.Id=="rpm").Value==800 &&
            last.Values.Single(v=>v.Id=="voltage").Value==14.14 && last.Values.All(v=>v.Quality=="ok"),
            "Mode 01 values decoded per SAE J1979 formulas");
        check(last.Values.All(v => v.ReceivedUtc == warm.Samples[^1].Single(e =>
            e.Command == "01" + ObdMode01.Find(v.Id)!.Id.ToString("X2")).ReceivedUtc), "Individual PID response times survive decoding");
        var noVolt=Review(Fixture("no-voltage-pid")).Recording!.Frames[0].Values.Single(v=>v.Id=="voltage");
        check(noVolt is {Value:null,Quality:"unsupported"},"Unsupported PID stays null and labelled, never zero");
        var drop=Review(Fixture("drop-out"));
        check(drop is {State:"no-data",CompleteSamples:2} && drop.Message.Contains("Messung 3"),
            "Drop-out keeps complete frames and names the stop point");
        check(Telemetry.Parse(ReportJson.Serialize(drop.Recording!)).Stop is { Reason: "no-data", Metric.Length: > 0 },
            "Stop reason survives telemetry roundtrip without inventing a missing frame");
        check(Review(Fixture("close")) is {State:"close-failed",Recording:null},"Unconfirmed close discards the recording");
        var cold=Review(Fixture("cold-start")).Recording!;
        check(cold.Frames[0].Values.Single(v=>v.Id=="coolant").Value==15 && cold.Frames[^1].Values.Single(v=>v.Id=="coolant").Value==24,
            "Warm-up trend survives the round trip");
        Reject(()=>Review(ElmLiveLab.Run("warm-idle").Result.Trace),"Simulation never accepted as worker result");
        Reject(()=>ElmLive.ParseWorker(ReportJson.Serialize(warm),port,new(6,1)),"Plan mismatch rejected");
        Reject(()=>Review(warm with {Samples=warm.Samples[..^1]}),"Truncated recording without stop rejected");
        Reject(()=>Review(warm with {Samples=[..warm.Samples,warm.Samples[^1]]}),"More samples than planned rejected");
        Reject(()=>Review(warm with {Bitmaps=warm.Bitmaps[..1]}),"Skipped bitmap page rejected");
        var shuffled=warm.Samples.Select(r=>r.Reverse().ToArray()).ToArray();
        Reject(()=>Review(warm with {Samples=shuffled}),"Out-of-order PID requests rejected");
        var back=warm.Samples.ToArray();back[2]=back[2].Select(e=>e with {ReceivedUtc=utc}).ToArray();
        Reject(()=>Review(warm with {Samples=back}),"Backwards capture time rejected");
        var json=ReportJson.Serialize(warm);
        Reject(()=>ElmLive.ParseWorker(json.Insert(1,"\"recording\":null,"),port,warm.Plan),"Worker-supplied values rejected");
        Reject(()=>ElmLive.ParseWorker(new string(' ',1_500_001),port,warm.Plan),"Bounded worker response");
        check(!new ElmLivePlan(0,1).Valid && !new ElmLivePlan(301,1).Valid && !new ElmLivePlan(10,0).Valid && !new ElmLivePlan(10,11).Valid &&
            new ElmLivePlan(300,10).Valid,"Recording plan bounded to 1-300 samples and 1-10 s");
        try{ElmLive.PidCommand(0x01);check(false,"PID outside allow-list accepted");}
        catch(ArgumentOutOfRangeException){check(true,"Only allow-listed Mode 01 PIDs can be sent");}
        var saved=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        try{Telemetry.Save(result.Recording,saved);check(Telemetry.Load(saved).Frames.Count==5,"Live recording loads in the measurement workbench format");}
        finally{File.Delete(saved);}
    }
}
