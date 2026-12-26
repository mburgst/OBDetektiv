using System.Text;
using OBDetektiv.Core;

internal static class OfflineReplayMatrix
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,reason);return; }
            check(false,reason);
        }

        // Local traces only. A JSON parse must never acquire a serial port.
        var port = new ElmPort("COM97", new string('B',64));
        var utc = DateTimeOffset.Parse("2026-01-03T09:00:00Z");
        ElmReading Recorded(ElmReading source) => source with { Source=ElmReading.Live,Port=port.Port,IdentityUtc=utc,VoltageUtc=utc.AddSeconds(1) };
        ElmExchange Stamp(ElmExchange item,int index) => item with { ReceivedUtc=item.Outcome=="received" ? utc.AddSeconds(index+2) : null };
        var live = ElmLiveLab.Run("warm-idle").Result.Trace;
        var fault = ElmFaultLab.Run("multi").Result.Trace;
        var data = ElmDataLab.Run("mil-on").Result.Trace;
        ElmLiveResult ReadLive(ElmExchange[] items)
        {
            var trace = live with {Adapter=Recorded(live.Adapter), Setup=items.Select(Stamp).ToArray(), Bitmaps=[],Samples=[]};
            return ElmLive.ParseWorker(ReportJson.Serialize(trace),port,trace.Plan);
        }
        ElmFaultResult ReadFault(ElmExchange[] items)
        {
            var trace = fault with {Adapter=Recorded(fault.Adapter), Exchanges=items.Select(Stamp).ToArray()};
            return ElmFaults.ParseWorker(ReportJson.Serialize(trace),port);
        }
        ElmDataResult ReadData(ElmExchange[] items) =>
            ElmVehicleData.ReviewSimulation(data with { Setup=items,Requests=[] });

        static string Hex(string s) => Convert.ToHexString(Encoding.ASCII.GetBytes(s));
        var cases = new (string outcome,string reply,string expected)[] {
            ("interrupted","","interrupted"),("deadline","","deadline"),("incomplete","","timeout"),
            ("incomplete","O","incomplete"),("received","OK","invalid"),("received","OK>>","invalid"),
            ("received"," \r","invalid"),("received",">","missing"),("received","?>","unsupported"),
            ("received","NO DATA\r>","no-data"),("received","\0>","invalid"),("received","\u001f>","invalid"),
            ("received","\u007f>","invalid"),("received","OK\rOK>","setup"),("received","ERROR>","setup")
        };
        var readers = new (string name, ElmExchange[] rows, Func<ElmExchange[],string> state)[] {
            ("live",live.Setup, rows=>ReadLive(rows).State),("faults",fault.Exchanges, rows=>ReadFault(rows).State),
            ("data",data.Setup, rows=>ReadData(rows).State)
        };
        foreach (var (name,rows,state) in readers)
        {
            ElmExchange first = rows[0];
            foreach (var (outcome,reply,expected) in cases)
            {
                var item = first with { Outcome=outcome,Hex=Hex(reply) };
                var actual = state([item]);
                check(actual==expected,$"{name} setup {item.Hex} {outcome} expected {expected}, got {actual}");
                Invalid(()=>state([item,rows[1]]),name+" must stop on "+expected);
            }
            foreach (var bad in new[] { first with { Command="?" }, first with {Hex="F"}, first with {Hex="ZZ"},
                first with {Hex=new string('0',32768)}, first with {Outcome="unknown"} })
                Invalid(()=>state([bad]),name+" rejects inconsistent exchange");
            var echoed = first with {Hex=Hex(first.Command.ToLowerInvariant()+"\rNO DATA>")};
            check(state([echoed])=="no-data",name+" removes exactly one echo");
            Invalid(()=>state([first]),name+" rejects incomplete setup");

            var route = Array.FindIndex(rows,r=>r.Command=="0100");
            foreach (var bad in new[] { "7E8 03 41 00 01>", "7E8 06 41 00 00 00 00 00>", "7E8 02 41 01>",
                "7E8 02 42 00>", "7E9 06 41 00 80 00 00 00>", "7E8 07 41>", "7E8 20 01 02>",
                "7E8 10 06 41 00>", "7E8 12 01 41 00>", "7E8 01 41\r7E8 21 00>", "7E8 04 4100>",
                "7E8 10 09 41 00 01 02 03 04\r7E8 22 05 06 07>", "7E8 03 41 ZZ 01>" })
            {
                var changed=rows[..(route+1)];
                changed[route]=changed[route] with { Hex=Hex(bad) };
                check(state(changed) is "invalid" or "route-invalid",name+" rejects inconsistent bitmap or transport "+bad.Replace('\r',' '));
            }
            if (name=="faults") continue;
            foreach (var (status,expect) in new[] { ("11","unsupported"),("12","unsupported"),("31","unsupported"),("78","pending"),("10","rejected") })
            {
                var changed=rows[..(route+1)];
                changed[route]=changed[route] with { Hex=Hex($"7E8 03 7F 01 {status}>") };
                check(state(changed)==expect,$"{name} negative response {status} stays {expect}");
            }
        }
        foreach (var (outcome,reply,expected) in cases.Where(c=>c.expected is "interrupted" or "deadline" or "incomplete" or "timeout" or "invalid"))
        {
            var broken = data.Requests[0] with { Outcome=outcome, Hex=Hex(reply) };
            var result = ElmVehicleData.ReviewSimulation(data with { Requests=[broken] });
            check(result.State==expected && result.Data is { Values.Count:0 }, "No value inferred at first request "+expected);
            Invalid(()=>ElmVehicleData.ReviewSimulation(data with { Requests=[broken,data.Requests[1]] }),"No trailing data after "+expected);
        }
        Invalid(()=>ElmVehicleData.ReviewSimulation(data with {Requests=[]}),"No silent loss of all planned requests");
        Invalid(()=>ElmVehicleData.ReviewSimulation(data with {Requests=[data.Requests[1]]}),"No reordered requests");
        Invalid(()=>ElmVehicleData.ReviewSimulation(data with {Requests=Enumerable.Repeat(data.Requests[0],ElmVehicleData.MaxRequests+1).ToArray()}),"Data count bound");
        Invalid(()=>ReadLive([..live.Setup,live.Setup[0]]),"Live setup bound");
        Invalid(()=>ReadFault([..fault.Exchanges,fault.Exchanges[0]]),"Fault sequence bound");
        foreach (var n in new[]{1,300})
        {
            check(ElmLive.WorkerSeconds(new(n,2))==45+2*(n-1)+3*n,"Basic budget "+n);
            check(ElmLive.WorkerSeconds(new(n,2,true))==45+2*(n-1)+6*n,"Extended budget "+n);
        }
    }
}
