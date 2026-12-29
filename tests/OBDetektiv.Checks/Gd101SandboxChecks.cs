using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class Gd101SandboxChecks
{
    internal static void Run(DriverInspectionResult legacy,Action<bool,string> check)
    {
        void Test(bool ok,string message)=>check(ok,"Sandbox evidence "+message);
        var verified = legacy with { MatchesExpectedSha256 = true };
        Test(verified.SandboxObservation == null && verified.ProbeCandidate, "a matched probe does not establish channel evidence");
        Test(legacy.SandboxObservation==null,"legacy four-target report is insufficient");
        ProbeExport[] probe=[
            new("PassThruOpen",true,"virtual-executable-target"){Rva=0x26010},
            new("PassThruClose",true,"virtual-executable-target"){Rva=0x25F70},
            new("PassThruReadVersion",true,"virtual-executable-target"){Rva=0x26050},
            new("PassThruIoctl",false,"virtual-executable-target"){Rva=0x25FF0}];
        CanExport[] can=[
            new("PassThruConnect","virtual-executable-target",0x25F90),
            new("PassThruDisconnect","virtual-executable-target",0x25FB0),
            new("PassThruStartMsgFilter","virtual-executable-target",0x26090),
            new("PassThruStopMsgFilter","virtual-executable-target",0x260E0),
            new("PassThruWriteMsgs","virtual-executable-target",0x26120),
            new("PassThruReadMsgs","virtual-executable-target",0x26030)];
        var match=legacy with {ProbeExports=new("read",probe),CanExports=new("read",can)};
        var bare = match with { LoaderEvidence = null };
        Test(DriverInspection.LinkLoaderEvidence(bare).LoaderEvidence == Gd101LoaderReview.Evidence,
            "exact synthetic registration links the previous observation");
        Test(DriverInspection.LinkLoaderEvidence(match with { RegisteredLibraryPath = null }).LoaderEvidence == null,
            "no inherited observation for a missing installation path");
        var registration = new Driver(match.DriverId, "sample", "", "Registry32", "04.04",
            match.RegisteredLibraryPath!, true, "x86");
        var bound = Drivers.RequireProbeInspection(registration,match,match.Sha256,match.RegisteredLibraryPath);
        Test(bound.Sha256==match.Sha256 && Drivers.RequiresVerifiedLoad(match,true) &&
             Drivers.RequiresVerifiedLoad(legacy,false), "binding and loader policy for the two operations");
        void Reject(Action operation, string reason)
        {
            try { operation(); Test(false, reason); }
            catch (InvalidOperationException) { Test(true, reason); }
        }
        Reject(() => Drivers.RequiresVerifiedLoad(legacy,true), "four targets do not qualify a channel");
        Reject(() => Drivers.RequireProbeInspection(registration,match,null,null), "hash and path required");
        Reject(() => Drivers.RequireProbeInspection(registration,match,match.Sha256,null), "path required alongside hash");
        Test(!DriverInspection.Summary(match with { CanExports=new("read",can[..5]) }).Contains("Roh-CAN"),
            "partial CAN metadata is not described as six checks");

        const int image = 0x100000;
        var addresses = probe.Select(e=>(e.Name,e.Rva)).Concat(can.Select(e=>(e.Name,e.Rva)))
            .ToDictionary(e=>e.Name,e=>(nint)(image+e.Rva!.Value));
        foreach (bool channel in new[] {false,true})
        {
            var seen = new HashSet<nint>();
            Gd101LoaderReview.VerifyTargets(image,channel,name=>addresses[name],seen.Add);
            Test(seen.Count==(channel?10:4), "resolved exact unique targets " + channel);
        }
        foreach (string name in addresses.Keys)
        {
            foreach (nint? replacement in new nint?[]{null, addresses[name]+1})
                Reject(() => Gd101LoaderReview.VerifyTargets(image,true,
                    key=>key==name ? replacement : addresses[key], _=>true), "missing or displaced " + name);
            Reject(() => Gd101LoaderReview.VerifyTargets(image,true,
                key=>addresses[key], address=>address!=addresses[name]), "invalid target region " + name);
        }
        var file=match with {Source="offline-driver-file",RegisteredLibraryPath=null,DriverId="",
            LoaderEvidence=null,MatchesProcess=false,Candidate=false,Api="unregistered"};
        var confirmed = match with { MatchesExpectedSha256 = true };
        Test(confirmed.ProbeCandidate && confirmed.SandboxObservation != null, "matching expected hash retains full evidence");
        var forwarded = match with { LoaderEvidence = null, ProbeExports = new("read",
            probe.Select(e => e with { State = e.Required ? "named" : "forwarded" }).ToArray()) };
        Test(forwarded.ProbeCandidate && DriverInspection.Summary(forwarded).Contains("weitergeleitet, Ziel offen"),
            "an optional forwarder has no confirmed target");
        Test(match.ProbeCandidate && match.SandboxObservation is {Loaded:true,Unloaded:true,ResolvedTargets:10,
            J2534CallsByInspector:0,AbiVerified:false,LiveAllowed:false,SampleBytes:6},"ten targets with no calls");
        Test(file.SandboxObservation==match.SandboxObservation && !file.ProbeCandidate &&
            DriverInspection.Summary(file).Contains("10 von 10") && DriverInspection.Summary(file).Contains("17.12.2026"),
            "same bytes in a file review cannot authorize a probe");
        foreach(var conflict in new[]{file with {MatchesExpectedSha256=false}, file with {Sha256=new string('0',64)},
            file with {PeArchitecture="x64"}, file with {IsDll=false},file with {Source="simulation"},
            file with {CanExports=null},file with {CanExports=new("invalid",can)},
            file with {CanExports=new("read",[..can[..5],can[0]])},
            file with {ProbeExports=new("read",[..probe[..3],probe[0]])},
            file with {CanExports=new("read",[..can[..5],can[5] with {State="forwarded"}])}})
            Test(conflict.SandboxObservation==null && !conflict.ProbeCandidate,"reject conflicting metadata");
        for(int i=0;i<probe.Length;i++)
        {
            var copy=probe.ToArray();
            copy[i]=copy[i] with {Rva=copy[i].Rva+1};
            Test((file with {ProbeExports=new("read",copy)}).SandboxObservation==null,"probe RVA "+i);
        }
        for(int i=0;i<can.Length;i++)
        {
            var copy=can.ToArray();
            copy[i]=copy[i] with {Rva=copy[i].Rva+1};
            Test((file with {CanExports=new("read",copy)}).SandboxObservation==null,"channel RVA "+i);
        }
        Test(DriverInspection.Summary(match).Contains("separat bestätigen"),
            "registered report still needs confirmation");
        foreach (var conflict in new[] {
            match with { DiscoveredArchitecture = "x64" }, match with { IsDll = false },
            match with { MatchesExpectedSha256 = false }, match with { ProbeExports = null },
            match with { ProbeExports = new("read", probe[..3]) }, match with { ProbeExports = new("invalid", probe) } })
            Test(!conflict.ProbeCandidate, "a historical load does not resolve a conflicting registration");
        foreach (var conflict in new[] {
            file with { ProbeExports = null }, file with { ProbeExports = new("invalid", probe) },
            file with { ProbeExports = new("read", probe[..3]) }, file with { CanExports = new("read", can[..5]) } })
            Test(conflict.SandboxObservation == null && !conflict.ProbeCandidate &&
                !DriverInspection.Summary(conflict).Contains("10 von 10"), "incomplete metadata cannot inherit a load observation");
        var unknown = file with { CanExports = new("read", [..can[..5], can[5] with { State = "unknown" }]) };
        Test(unknown.SandboxObservation == null && DriverInspection.Summary(unknown).Contains("nicht auswertbar"),
            "unknown export state remains unresolved");
        var injected=ReportJson.Serialize(file).Replace(file.Sha256!,new string('F',64));
        var parsed=System.Text.Json.JsonSerializer.Deserialize<DriverInspectionResult>(injected,ReportJson.Options)!;
        Test(parsed.SandboxObservation==null && !parsed.ProbeCandidate,"ignore serialized claim after hash change");
    }
}
