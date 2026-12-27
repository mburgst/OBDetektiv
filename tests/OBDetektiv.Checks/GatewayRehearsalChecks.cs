using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Runtime.InteropServices;

internal static class GatewayRehearsalChecks
{
    private static void Supervision(Action<bool, string> check, string arch)
    {
        int launches = 0;
        WorkerStartup status = new(arch, "J2534", "compatible", 1, "Simulation");
        GatewayRehearsalReport Run(Func<Guid, WorkerResult> respond, CancellationToken token = default,
            Func<Task<WorkerStartup>>? inspect = null, string? path = null)
        {
            launches = 0;
            return GatewayRehearsal.SuperviseAsync(path ?? "simulation-only", arch, "ok", token,
                inspect ?? (() => Task.FromResult(status)), args =>
                {
                    launches++;
                    if (args.Count is not (3 or 4) || args[^1] != "ok" || !Guid.TryParseExact(args[^2], "N", out var id))
                        throw new Exception("Not a bounded simulation task");
                    return Task.FromResult(respond(id));
                }).GetAwaiter().GetResult();
        }
        WorkerResult Valid(Guid id) => new(0, ReportJson.Serialize(GatewayRehearsal.Simulate(id, "ok")), "");
        var completed = Run(Valid, path: Environment.ProcessPath);
        check(completed is { Complete: true, LiveAllowed: false, RouteConfirmed: false, FramesChecked: 18 } &&
            launches == 1, "Gateway simulation validates a single response bound to this run");
        var blocked = Run(Valid, inspect: () => Task.FromResult(status with { State = "incompatible" }));
        check(blocked.State == "status-incompatible" && launches == 0, "Incompatible status prevents simulated launch");
        foreach (var (expected, answer) in new (string, Func<Guid, WorkerResult>)[]
        {
            ("worker-error", id => Valid(id) with { ExitCode = 1 }),
            ("worker-error", id => Valid(id) with { Error = "unexpected" }),
            ("invalid-receipt", _ => Valid(Guid.NewGuid())),
            ("invalid-receipt", _ => new(0, "{}", "")),
            ("worker-timeout", _ => throw new TimeoutException()),
            ("process-error", _ => throw new IOException()),
            ("process-error", _ => throw new UnauthorizedAccessException()),
            ("process-error", _ => throw new System.ComponentModel.Win32Exception())
        })
        {
            var stopped = Run(answer);
            check(stopped.State == expected && !stopped.Complete && stopped.Identity == null &&
                stopped.DeviceClosed == null && !stopped.LiveAllowed && launches == 1,
                $"Gateway {expected} retains neither identity nor assumed cleanup and never retries");
        }
        using var early = new CancellationTokenSource();
        var before = Run(Valid, early.Token, () => { early.Cancel(); return Task.FromResult(status); });
        check(before.State == "cancelled" && launches == 0, "Cancellation during status blocks the simulation");
        using var late = new CancellationTokenSource();
        var after = Run(id => { late.Cancel(); return Valid(id); }, late.Token);
        check(after.State == "cancelled" && launches == 1 && after.Identity == null, "Discard simulated success after cancellation");
        var termination = new WorkerTerminationException("No exit", new IOException());
        try { Run(_ => throw termination); check(false, "Unknown termination accepted"); }
        catch (WorkerTerminationException ex)
        {
            check(ReferenceEquals(ex, termination) && launches == 1, "Unconfirmed worker exit reaches the lockout handler unchanged");
        }
        try { Run(_ => throw new OperationCanceledException()); check(false, "Unrelated cancellation accepted"); }
        catch (OperationCanceledException) { check(launches == 1, "Only cancellation of the current token is a local stop"); }
    }

    internal static void Run(Action<bool,string> check)
    {
        void Test(bool ok,string name)=>check(ok,"Gateway rehearsal "+name);
        var arch=RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        Supervision(check, arch);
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
