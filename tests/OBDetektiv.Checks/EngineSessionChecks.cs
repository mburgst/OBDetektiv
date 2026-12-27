using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class EngineSessionChecks
{
    // One entry per expected request. Empty reply lists consume the virtual clock, never real time.
    // No registration, native DLL, mutex, channel, worker process or executable is available here.
    private sealed record Step(string Expected, params string[] Replies);
    private sealed class Script(params Step[] steps)
    {
        public int Writes { get; private set; }

        public byte[]? Exchange(byte[] request, Func<byte[],UdsReplyKind> classify, int budget, RouteRecorder? trace)
        {
            if (Writes>=steps.Length) throw new InvalidOperationException("Unexpected repeat or additional request");
            var step=steps[Writes];
            if (step.Expected!=Convert.ToHexString(request) || budget!=(request[0] is 1 or 3 ? 800 : 4000))
                throw new InvalidOperationException("Unexpected request, order or response budget");
            long elapsed=0;
            var input=new Queue<string>(step.Replies);
            DriverRead Receive(uint timeout)
            {
                if (!input.TryDequeue(out var reply))
                {
                    elapsed+=timeout;
                    return new(9,0,6,0,0,0,[]);
                }
                elapsed++;
                byte[] message=[0,0,7,0xE8,..Convert.FromHexString(reply)];
                var size=(uint)message.Length;
                return new(0,1,6,0,size,size,message);
            }
            return EngineExchange.Run(()=>{ Writes++; return new(0,1); },Receive,()=>elapsed,
                delay=>elapsed+=delay,classify,budget,trace);
        }
    }

    internal static void Run(Action<bool,string> check)
    {
        object Play(Step[] steps,bool faults=false,UdsReadOperation? uds=null,bool route=false)
        {
            var script=new Script(steps);
            try { return StandardObd.ReadSession(script.Exchange,faults,uds,route); }
            finally { check(script.Writes==steps.Length,"Send exactly the scripted sequence ending at "+steps[^1].Expected); }
        }
        void Reject<T>(Func<object> play,string why) where T:Exception
        {
            try { play(); }
            catch (T) { check(true,why); return; }
            check(false,why);
        }
        var zero=new Step("0100","410000000000");
        var first=new Step("0100","4100FFFFFFFF");
        var second=new Step("0120","412000000001");
        var last=new Step("0140","414040000000");
        foreach (var (response,expected) in new (string[],string)[]
        {
            (["7F0178","410000000000"],"positive"),(["7F0122"],"negative"),(["41"],"invalid"),
            (["7F0378","4101","7F0178"],"no-final-response")
        })
        {
            var result=(RouteEvidence)Play([new("0100",response)],route:true);
            check(result.Outcome==expected && result.Timeline?.Events[0].Kind==RouteEventKind.WriteAccepted &&
                result.Timeline.Events[^1].Kind==(expected=="no-final-response" ? RouteEventKind.Deadline : RouteEventKind.FinalReply),
                "Route evidence and timeline agree for "+expected);
        }
        var empty=(ObdFaultReport)Play([new("03","7F0378","4300")],faults:true);
        check(empty.Codes.Count==0 && empty.Status=="positive-response","Only a final positive response gives an empty list");
        var found=(ObdFaultReport)Play([new("03","7F0178","4100","43010128")],faults:true);
        check(found.Codes.SequenceEqual(["P0128"]),"Ignore unrelated responses, preserve confirmed code");
        Reject<InvalidDataException>(()=>Play([new("03","4301")],true),"Truncated code count");
        Reject<IOException>(()=>Play([new("03","7F0322")],true),"Negative fault reply");
        Reject<TimeoutException>(()=>Play([new("03","7F0378")],true),"No final fault reply");
        Reject<TimeoutException>(()=>Play([new("0100")],uds:UdsReadOperation.PartNumber),"No identity read without bitmap");
        Reject<InvalidDataException>(()=>Play([new("0100","410000")],uds:UdsReadOperation.FaultStatus),"Malformed bitmap blocks next step");
        Reject<TimeoutException>(()=>Play([zero,new("22F187")],uds:UdsReadOperation.PartNumber),"Identity timeout stops session");
        foreach(var op in Enum.GetValues<UdsReadOperation>())
        {
            var request=Convert.ToHexString(UdsRead.Request(op));
            var final=op==UdsReadOperation.FaultStatus ? "59020F" : "62"+request[2..]+"54455354";
            var read=(UdsReadResult)Play([zero,new(request,"7F"+request[..2]+"78",final)],uds:op);
            check(read.Request==request && read.Reply.Kind==UdsReplyKind.Positive,"Single typed operation after bitmap "+op);
        }
        Reject<TimeoutException>(()=>Play([new("0100","41","4101","7F0278")]),"No PID 00 reply");
        Reject<IOException>(()=>Play([new("0100","7F0122")]),"Negative bitmap");
        Reject<TimeoutException>(()=>Play([first,new("0120")]),"No PID 20 reply");
        Reject<TimeoutException>(()=>Play([first,second,new("0140")]),"No PID 40 reply");
        Reject<InvalidDataException>(()=>Play([new("0100","4100")]),"Malformed snapshot bitmap");
        IReadOnlyList<Measurement> Snapshot(params Step[] steps)
        {
            var recording=(TelemetryRecording)Play(steps);
            Telemetry.Validate(recording);
            return recording.Frames.Single().Values;
        }
        check(Snapshot(zero).All(v=>v.Quality=="unsupported" && v.Value==null),"No fabricated measurement for absent PID");
        var missing=Snapshot(new("0100","410000000001"),new("0120","412000000000"));
        check(missing.All(v=>v.Quality=="unsupported"),"No voltage without third page");
        foreach(var (step,quality) in new[]{ (new Step("0104"),"no-response"),(new Step("0104","4104"),"invalid-response") })
        {
            var stopped=Snapshot(first,second,last,step);
            check(stopped[0].Quality==quality && stopped.Skip(1).All(v=>v.Quality=="no-response" && v.Value==null),
                "No further request after "+quality);
        }
        var all=Snapshot(first,second,last,new("0104","7F0178","410480"),new("0105","41057D"),
            new("010B","410B64"),new("010C","410C0C80"),new("010D","410D00"),new("010F","410F3C"),
            new("0110","411004B0"),new("0142","414236B0"));
        check(all.All(v=>v.Quality=="ok") && all.Single(v=>v.Id=="rpm").Value==800 &&
            all.Single(v=>v.Id=="voltage").Value==14,"Complete synthetic snapshot in the bounded PID order");
        foreach (var (size,end,hex) in new (uint,uint,string)[]{ (4,4,"000007E8"),(5,5,"000007E8"),(4129,6,"000007E84100"),
            (6,6,"010007E84100"),(6,6,"000107E84100"),(6,6,"000008E84100"),(6,6,"000007E94100") })
            check(EngineEnvelope.Extract(6,0,size,end,Convert.FromHexString(hex))==null,"Drop unrelated envelope "+hex+"/"+size);
    }
}
