using System.Runtime.InteropServices;

namespace OBDetektiv.J2534;

public sealed record SandboxLoadObservation(DateTimeOffset StartedUtc,DateTimeOffset FinishedUtc,
    string WindowsBuild,string Architecture,int ResolvedTargets,int SampleBytes)
{
    public string Source => "historical-windows-sandbox";
    public bool Loaded => true;
    public bool Unloaded => true;
    public int J2534CallsByInspector => 0;
    public bool AbiVerified => false;
    public bool LiveAllowed => false;
}

// Windows Sandbox observations, 2026-12-14 and 2026-12-17 (docs/CODEX-STATUS.md).
// The pin identifies one reviewed image. It cannot certify the J2534 ABI.
internal static class Gd101LoaderReview
{
    internal const string Evidence = "gd101-v2.3-x86-sandbox";
    private const string Sha256 = "962412642248AF65BF8AE8182C6D9A1C26D7173474FB114807D5C8D2D703E2CF";
    private static readonly (string Name, int Rva)[] Targets =
    [
        ("PassThruOpen", 0x26010),
        ("PassThruClose", 0x25F70),
        ("PassThruReadVersion", 0x26050),
        ("PassThruIoctl", 0x25FF0)
    ];
    private static readonly (string Name,int Rva)[] ChannelTargets =
    [
        ("PassThruConnect",0x25F90), ("PassThruDisconnect",0x25FB0),
        ("PassThruStartMsgFilter",0x26090), ("PassThruStopMsgFilter",0x260E0),
        ("PassThruWriteMsgs",0x26120), ("PassThruReadMsgs",0x26030)
    ];

    // Historical evidence belongs to the bytes even in an unregistered copy.
    // Never use it to create a probe candidate or authorize a channel.
    internal static SandboxLoadObservation? Observation(DriverInspectionResult report)
    {
        if (report is not {
                Source:"offline-driver-file" or "offline-driver-inspection", IsDll:true, PeArchitecture:"x86",
                MatchesExpectedSha256:not false,
                ProbeExports:{State:"read",Entries:{Count:4} probe},
                CanExports:{State:"read",Entries:{Count:6} can}
            } || !ProbeDriverBinding.MatchesHash(report.Sha256,Sha256)) return null;
        if (!Targets.All(t=>probe.Any(e=>e is {State:"virtual-executable-target"} &&
                e.Name==t.Name && e.Rva==t.Rva && e.Required==(t.Name!="PassThruIoctl"))) ||
            !ChannelTargets.All(t=>can.Any(e=>e is {State:"virtual-executable-target"} &&
                e.Name==t.Name && e.Rva==t.Rva))) return null;
        return new(new DateTimeOffset(2026,12,17,19,55,3,TimeSpan.Zero).AddTicks(3969013),
            new DateTimeOffset(2026,12,17,19,55,24,TimeSpan.Zero).AddTicks(6175833),
            "26100.10253","x86",10,6);
    }

    internal static bool Matches(DriverInspectionResult report)
    {
        if (report is not
            {
                Source: "offline-driver-inspection", DriverId: "Registry32:04.04:GODIAG - J2534",
                Api: "04.04", DiscoveredArchitecture: "x86", PeArchitecture: "x86",
                IsDll: true, MatchesProcess: true, Candidate: true, MatchesExpectedSha256: not false,
                ProbeExports: { State: "read", Entries: { Count: 4 } entries }
            } || !ProbeDriverBinding.MatchesHash(report.Sha256, Sha256))
            return false;

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!IsInstallationPath(programFiles, report.RegisteredLibraryPath)) return false;

        return Targets.All(target => entries.Any(entry =>
            entry.Name == target.Name && entry.Required == (target.Name != "PassThruIoctl") &&
            entry.State == "virtual-executable-target"));
    }

    internal static bool IsInstallationPath(string programFiles, string? path)
    {
        if (!Path.IsPathFullyQualified(programFiles)) return false;
        string installedPath = Path.Combine(programFiles, "GODIAG", "GODIAG J2534 Driver", "GODIAG_PT32.dll");
        return string.Equals(path, installedPath, StringComparison.OrdinalIgnoreCase);
    }

    internal static void RequirePlatform(bool windows, Architecture architecture)
    {
        if (!windows || architecture != Architecture.X86)
            throw new PlatformNotSupportedException("Die GD101-Ladeprüfung benötigt den Windows-x86-Worker.");
    }

    // Called inside a confirmed x86 worker before the first adapter operation.
    internal static void VerifyLoadedImage(nint image,bool checkChannel)
    {
        RequirePlatform(OperatingSystem.IsWindows(), RuntimeInformation.ProcessArchitecture);

        VerifyTargets(image, checkChannel,
            name => NativeLibrary.TryGetExport(image, name, out var address) ? address : null,
            address => HasInitializedTarget(image, address));
    }

    internal static void VerifyTargets(nint image, bool checkChannel, Func<string,nint?> resolve, Func<nint,bool> initialized)
    {
        foreach (var (name, rva) in checkChannel ? Targets.Concat(ChannelTargets) : Targets)
        {
            if (resolve(name) is not { } address ||
                address != image + rva || !initialized(address))
                throw new InvalidOperationException($"GD101 V2.3 · {name} weicht beim Laden vom Sandbox-Befund ab. Vorgang gestoppt.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryRegion32
    {
        public nint BaseAddress, AllocationBase;
        public uint AllocationProtect, RegionSize, State, Protect, Type;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nuint VirtualQuery(nint address, out MemoryRegion32 region, nuint length);

    private static bool HasInitializedTarget(nint image, nint address)
    {
        nuint size = (nuint)Marshal.SizeOf<MemoryRegion32>();
        var bytes = VirtualQuery(address, out var region, size);
        return CheckSample(image, address, region, bytes, sample => Marshal.Copy(address, sample, 0, sample.Length));
    }

    internal static bool CheckSample(nint image, nint address, MemoryRegion32 region, nuint bytes, Action<byte[]> copy)
    {
        if (!CanSample(image, address, region, bytes)) return false;
        var sample = new byte[SampleLength];
        copy(sample);
        return Array.Exists(sample, value => value != 0);
    }

    private const int SampleLength = 6;

    internal static bool CanSample(nint image, nint address, MemoryRegion32 region, nuint bytes)
    {
        const uint memCommit = 0x1000, memImage = 0x1000000, pageGuard = 0x100;
        const uint executeRead = 0x20, executeReadWrite = 0x40, executeWriteCopy = 0x80;
        if (bytes != (nuint)Marshal.SizeOf<MemoryRegion32>() ||
            region.AllocationBase != image || region.State != memCommit || region.Type != memImage ||
            (region.Protect & pageGuard) != 0 ||
            (region.Protect & 0xFF) is not (executeRead or executeReadWrite or executeWriteCopy))
            return false;

        ulong offset = unchecked((uint)(address - region.BaseAddress));
        return offset + SampleLength <= region.RegionSize;
    }
}
