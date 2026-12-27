using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Runtime.InteropServices;

internal static class GatewayRehearsalChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Test(bool ok,string name)=>check(ok,"Gateway rehearsal "+name);
        var arch=RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var run=Guid.NewGuid();
        var receipt=GatewayRehearsal.Simulate(run,"ok");
        GatewayRehearsalReport Read(string text)=>GatewayRehearsal.Review(text,run,arch,"ok");
        var json=ReportJson.Serialize(receipt);
        var report=Read(json);
        Test(report is {Complete:true,Source:"simulation",LiveAllowed:false,RouteConfirmed:false,Address:"19",
            FramesChecked:18,DeviceClosed:true} && report.Identity?.Service=="1A 9B" &&
            report.Identity.PartCandidate=="DEMO0000019" && report.SupplyMv.SequenceEqual([12500,12500]),
            "parent reconstructs the one synthetic read");
        foreach (var (scenario,state,n) in new[]{("timeout","read-timeout",1),("drop","supply-stop",4),
            ("wrong-id","unexpected-id",1),("cleanup","cleanup-unconfirmed",1)})
        {
            var sample=GatewayRehearsal.Simulate(run,scenario);
            var result=GatewayRehearsal.Review(ReportJson.Serialize(sample),run,arch,scenario);
            Test(result.State==state && !result.Complete && result.FramesChecked==n &&
                result.Identity==null && !result.LiveAllowed && !result.RouteConfirmed,scenario+" no evidence");
            Test(result.DeviceClosed==(scenario!="cleanup") && result.Errors.Length==(scenario=="cleanup" ? 4 : 1),
                scenario+" preserves cleanup");
        }
        void Refuse(string text,string name)
        {
            try { Read(text); }
            catch (InvalidDataException) { Test(true,name); return; }
            Test(false,name);
        }
        foreach(var bad in new[]{receipt with {Run=Guid.NewGuid()},receipt with {Architecture="other"},
            receipt with {Schema="unknown"},receipt with {Source="live"},receipt with {Scenario="drop"},
            receipt with {Address="03"},receipt with {MessageSize=4128},receipt with {Closed=false},
            receipt with {SupplyMv=[12500]},receipt with {SupplyMv=[12500,11790]},
            receipt with {Calls=receipt.Calls[..^1]},receipt with {Calls=[..receipt.Calls,"write"]},
            receipt with {Errors=["close"]},receipt with {Frames=[..receipt.Frames,receipt.Frames[^1]]}})
            Refuse(ReportJson.Serialize(bad),"reject inconsistent metadata or lifecycle");
        foreach (var bad in new[] { receipt with { SupplyMv = null! }, receipt with { Frames = null! },
            receipt with { Calls = null! }, receipt with { Errors = null! } })
            Refuse(ReportJson.Serialize(bad), "missing required collection");
        Refuse("", "empty result");
        Refuse(null!, "missing result");
        foreach (var (id, architecture) in new[] { (Guid.Empty, arch), (run, "anycpu") })
        {
            try { GatewayRehearsal.Review(json, id, architecture, "ok"); Test(false, "unbound response"); }
            catch (InvalidDataException) { Test(true, "reject unbound run or architecture"); }
        }
        try { GatewayRehearsal.Simulate(Guid.Empty, "ok"); Test(false, "empty run id"); }
        catch (ArgumentException) { Test(true, "require simulation id"); }
        for (int i=0;i<receipt.Frames.Length;i++)
        {
            var copy=receipt.Frames.ToArray();
            copy[i]=copy[i] with {Hex=i==4?"1000021A9F":"00"};
            Refuse(ReportJson.Serialize(receipt with {Frames=copy}),"reject altered frame "+i);
        }
        Refuse(json.Insert(1,"\"run\":\""+run+"\","),"duplicate run");
        Refuse(json.Insert(1,"\"liveAllowed\":true,"),"injected permission");
        Refuse(new string(' ',32769),"oversize");
        Refuse("null","null result");
        var status=ReportJson.Serialize(new{version=AppVersion.Value,architecture=arch,nativeMessageSize=4152,
            mode="read-only-development",pinnedEcu=true,hardwareProbe=true});
        try { WorkerCompatibility.Validate(status,arch,requireEcuBinding:true,requireGatewayLab:true);
            Test(false,"old status"); }
        catch(InvalidDataException) { Test(true,"old worker has no matching gateway profile"); }
        var absent=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"),"absent.exe");
        var missing=GatewayRehearsal.RunAsync(absent,arch,"ok").GetAwaiter().GetResult();
        Test(missing is {State:"status-missing",Complete:false,DeviceClosed:null,Identity:null},"no worker");
        var stopped=GatewayRehearsal.RunAsync(absent,arch,"ok",new CancellationToken(true)).GetAwaiter().GetResult();
        Test(stopped is {State:"cancelled",Complete:false,DeviceClosed:null,Identity:null},"pre-cancelled");
        try { GatewayRehearsal.RunAsync(absent,arch,"live").GetAwaiter().GetResult(); Test(false,"unsupported"); }
        catch(ArgumentException) { Test(true,"reject live before startup"); }

        var frames=Gd101Tp20Lab.LongSample("19").Frames
            .Select(f=>new GatewayFirstFrame(f.ElapsedUs,f.Direction,f.CanId,f.Hex)).ToArray();
        var capture=new GatewayFirstCapture(Tp20GatewayTrace.FirstSchema,"simulation","lab","local",null,frames);
        GatewayTraceReport Review(GatewayFirstCapture input)=>Tp20GatewayTrace.Parse(ReportJson.Serialize(input));
        Test(Review(capture) is {State:"identity-first",TimingAvailable:true,RouteConfirmed:false,
            FirstService:"1A 9B",Pairs.Length:0,ChannelClosed:true},"first and only service");
        var unknown=capture with {Frames=frames.Select(f=>f with {ElapsedUs=null}).ToArray()};
        Test(Review(unknown) is {State:"identity-first",TimingAvailable:false,CapturedAt:null,LiveAllowed:false},
            "untimed table marked incomplete timing");
        foreach(var bad in new[]{unknown with {Schema=Tp20GatewayTrace.Schema},
            capture with {Frames=[unknown.Frames[0],..frames[1..]]},
            capture with {Frames=[frames[0] with {ElapsedUs=-1},..frames[1..]]}})
        {
            try { Review(bad); Test(false,"invalid times"); }
            catch(InvalidDataException) { Test(true,"no mixed times or relaxation of prior schema"); }
        }
        foreach (string command in new[]{"10 00 02 10 89","10 00 02 1A 9F","10 00 02 1A 91"})
        {
            var altered=capture with {Frames=[..frames[..4],frames[4] with {Hex=command},..frames[5..]]};
            Test(Review(altered) is {State:"wrong-command",PartCandidate:null,ObservedTarget:null},"block "+command);
        }
        for (int i=0;i<frames.Length;i++)
            Test(Review(capture with {Frames=frames[..i]}) is {PartCandidate:null,ObservedTarget:null,RouteConfirmed:false},
                "truncated first read "+i);
        Test(Review(capture with {Frames=[..frames,frames[^1]]}).State=="extra-frames","no second transaction");
        var gap=capture with {Frames=[..frames[..7], frames[7] with {ElapsedUs=frames[6].ElapsedUs},..frames[8..]]};
        Test(Review(gap).State=="gap","T3 enforced for timed record");
    }
}
