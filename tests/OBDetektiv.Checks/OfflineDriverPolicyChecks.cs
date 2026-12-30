using System.Runtime.InteropServices;
using Microsoft.Win32;
using OBDetektiv.J2534;

internal static class OfflineDriverPolicyChecks
{
    private static void VerifyImageLifetime(DriverInspectionResult ordinary, Action<bool,string> check)
    {
        var pinned = ordinary with { LoaderEvidence = Gd101LoaderReview.Evidence };
        var calls = new List<string>();
        nint Load(DriverInspectionResult report, bool channel = false, bool failLoad = false, bool failCheck = false) =>
            Drivers.LoadInspected(report, channel,
                () => { calls.Add("ordinary"); return 11; },
                () => { calls.Add("restricted"); return failLoad ? throw new IOException() : 12; },
                (image, full) =>
                {
                    calls.Add($"verify {image} {full}");
                    if (failCheck) throw new InvalidDataException();
                },
                image => calls.Add($"free {image}"));

        check(Load(ordinary) == 11 && calls.SequenceEqual(["ordinary"]), "ordinary image ownership transfers directly");
        calls.Clear();
        check(Load(pinned) == 12 && calls.SequenceEqual(["restricted", "verify 12 False"]),
            "reviewed image transfers only after verification");
        calls.Clear();
        try { Load(pinned, failCheck: true); check(false, "accepted failed verification"); }
        catch (InvalidDataException) { }
        check(calls.SequenceEqual(["restricted", "verify 12 False", "free 12"]),
            "failed verification frees exactly the acquired image without fallback");
        calls.Clear();
        try { Load(pinned, failLoad: true); check(false, "accepted failed load"); }
        catch (IOException) { }
        check(calls.SequenceEqual(["restricted"]), "failed acquisition owns nothing and never falls back");
        calls.Clear();
        try { Load(pinned, channel: true); check(false, "accepted missing channel evidence"); }
        catch (InvalidOperationException) { }
        check(calls.Count == 0, "missing channel evidence stops before either loader");
    }

    private static void VerifyVoltageReader(Action<bool,string> check)
    {
        bool available = false;
        bool Lookup(nint image, string name, out nint address)
        {
            check(image == 11 && name == "PassThruIoctl", "resolve exactly the optional voltage export");
            address = 123; // Deliberately stale on failure. Never dereferenced.
            return available;
        }
        int status = 0;
        PassThruAbi.Ioctl Bind(nint address)
        {
            check(available && address == 123, "bind only a successfully resolved export");
            return (uint device, uint command, nint input, out uint value) =>
            {
                check(device == 17 && command == 3 && input == 0, "READ_VBATT uses the open device and no input");
                value = 12450;
                return status;
            };
        }

        check(Drivers.VoltageReader(11, Lookup, Bind) is null, "failed lookup ignores stale output");
        available = true;
        var read = Drivers.VoltageReader(11, Lookup, Bind)!;
        check(read(17) == (0, 12450u), "voltage reader preserves millivolts");
        status = 7;
        check(read(17).Status == 7, "voltage reader propagates failed status despite populated output");
    }

    private sealed class OversizedFile(string path) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
    {
        public override long Length => 256L*1024*1024+1;
    }

    internal static void Verify(string root, Action<bool,string> check)
    {
        void Refuses<T>(Action action, string reason) where T : Exception
        {
            try { action(); check(false, "accepted " + reason); }
            catch (T) { check(true, "refused " + reason); }
        }

        string path = Path.Combine(root, "synthetic driver.bin");
        File.WriteAllBytes(path, ProbePeFixture.Create("x86", ProbePeFixture.Names));
        var selected = new Driver("test", "synthetic", "", "Registry32", "04.04", path, true, "x86");
        var registrations = new Registrations(selected);
        check(Drivers.Discover(false, registrations).Count == 0 && registrations.Reads == 0,
            "Unsupported platform does not enumerate driver registrations");
        check(Drivers.Discover(true, registrations).Single() == selected && registrations.Reads == 1,
            "Windows discovery forwards the synthetic registration once");
        registrations.Unreadable = true;
        Refuses<UnauthorizedAccessException>(() => Drivers.Discover(true, registrations), "registry access denied");
        check(registrations.Reads == 2, "Registry failures never trigger a second search");
        if (OperatingSystem.IsWindows()) RegistrationViews(path, check);
        using (var oversized = new OversizedFile(path))
        {
            var refusal = DriverInspection.InspectOpened(selected, oversized);
            check(!refusal.ProbeCandidate && refusal.Sha256==null && refusal.Detail.Contains("Prüflimit") &&
                oversized.Position==0, "Reject oversized libraries before PE parsing or hashing");
        }

        var binding = new ProbeDriverBinding(selected.Id, path, new string('A',64));
        Driver Probe(params Driver[] items) => Drivers.SelectProbeDriver(items, selected.Id, "x86");
        Driver Channel(params Driver[] items) => StandardObd.SelectDriver(items, binding, "x86", StandardObd.NativeMessageSize);
        var other = selected with { Id = "other" };
        check(Probe(other, selected) == selected && Channel(other, selected) == selected,
            "both operations require the exact registration");
        Refuses<ArgumentException>(() => Probe(other), "unregistered probe");
        Refuses<ArgumentException>(() => Channel(other), "unregistered channel");
        Refuses<InvalidOperationException>(() => Probe(selected, selected), "ambiguous probe");
        Refuses<InvalidOperationException>(() => Channel(selected, selected), "ambiguous channel");
        Refuses<NotSupportedException>(() => Probe(selected with { Api="05.00" }), "probe API");
        Refuses<FileNotFoundException>(() => Probe(selected with { FileExists=false }), "missing probe library");
        Refuses<FileNotFoundException>(() => Probe(selected with { LibraryPath="relative" }), "relative probe library");
        Refuses<InvalidOperationException>(() => Probe(selected with { Architecture="x64" }), "probe architecture");
        foreach (var invalid in new[]{selected with { Api="05.00" }, selected with { FileExists=false },
                 selected with { LibraryPath="relative" }, selected with { Architecture="x64" }})
            Refuses<InvalidOperationException>(() => Channel(invalid), "channel registration " + invalid.Id);
        Refuses<InvalidOperationException>(() => StandardObd.SelectDriver([selected], binding, "x86", 4151), "message layout");
        foreach (uint mv in new uint[]{11800,15500}) StandardObd.RequireSupply(0, mv);
        Refuses<InvalidOperationException>(() => StandardObd.RequireSupply(0,11799), "low voltage");
        Refuses<InvalidOperationException>(() => StandardObd.RequireSupply(0,15501), "high voltage");
        Refuses<IOException>(() => StandardObd.RequireSupply(-1,12000), "failed voltage read despite plausible value");

        var report = DriverInspection.Inspect(selected) with {MatchesProcess=true, Candidate=true};
        Drivers.RequireWindows(true, "synthetic");
        Refuses<PlatformNotSupportedException>(() => Drivers.RequireWindows(false, "synthetic"), "non-Windows access");
        VerifyImageLifetime(report, check);
        VerifyVoltageReader(check);
        var malformed = report with { CanExports=new("invalid",null!) };
        check(!DriverInspection.Summary(malformed).Contains("Roh-CAN"),
            "Missing CAN entries cannot produce a positive export summary");
        check(Drivers.RequireProbeInspection(selected,report,null,null).Sha256 == report.Sha256 &&
              !Drivers.RequiresVerifiedLoad(report,false), "ordinary synthetic export table and inspected hash");
        Refuses<InvalidOperationException>(() => Drivers.RequireProbeInspection(selected,report with {Candidate=false},null,null),
            "failed static inspection");
        Refuses<InvalidOperationException>(() => Drivers.RequireProbeInspection(selected,report,binding.Sha256,path),
            "changed bytes at the same path");

        var versions = Drivers.ReadNativeVersions((device,firmware,dll,api) =>
        {
            check(device==17 && Marshal.ReadByte(firmware,255)==0 && Marshal.ReadByte(dll)==0 && Marshal.ReadByte(api)==0,
                "three zero-initialized version buffers");
            Marshal.Copy(new byte[]{65,0,66},0,firmware,3);
            Marshal.Copy(Enumerable.Repeat((byte)'Z',256).ToArray(),0,dll,256);
            return 0;
        },17);
        check(versions == new ProbeVersionReading(0,"A",new string('Z',256),""),
            "NUL, full unterminated and empty version values");
        var failed = Drivers.ReadNativeVersions((_,firmware,_,_) => { Marshal.WriteByte(firmware,65); return 7; },17);
        check(failed == new ProbeVersionReading(7,"","",""), "failed version read discards partial bytes");
        Refuses<IOException>(() => Drivers.ReadNativeVersions((_,_,_,_) => throw new IOException(),17), "interrupted read");
        // Synthetic delegates exercise timestamping in memory. Never persist these test results.
        ProbeResult Sample(string source, int status, uint mv) => AdapterProbeSequence.Run(source,"synthetic",
            ()=>(0,17), _=>0, _=>new(0,"demo","demo","04.04"), ()=>_=>(status,mv), (_,_)=>{});
        var sampled = Sample("hardware-probe",0,12000);
        check(sampled.VoltageUtc is { Offset: var offset } && offset==TimeSpan.Zero && sampled.SupplyVoltage==12,
            "Only a successful probe voltage receives a UTC acquisition time");
        check(Sample("simulation",0,12000).VoltageUtc==null && Sample("hardware-probe",1,12000).VoltageUtc==null &&
              Sample("hardware-probe",0,40001).VoltageUtc==null, "No live timestamp on simulation, failed read or invalid value");
        var mismatched = VirtualProbeLab.Run("nominal") with {MatchesExpectation=false};
        check(VirtualProbeLab.Summary(mismatched).Contains("Abweichung"), "A failed simulation is visible in the summary");
        MemoryRegions(check);
    }

    private sealed class Registrations(Driver driver) : Drivers.IRegistrations
    {
        internal int Reads { get; private set; }
        internal bool Unreadable { get; set; }
        public IReadOnlyList<Driver> Read()
        {
            Reads++;
            if (Unreadable) throw new UnauthorizedAccessException();
            return [driver];
        }
    }

    private sealed class SyntheticKey : IDisposable
    {
        internal int Closes { get; private set; }
        public void Dispose() => Closes++;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void RegistrationViews(string path, Action<bool,string> check)
    {
        using var root = new SyntheticKey();
        var children = new List<SyntheticKey>();
        IReadOnlyList<Driver> ReadTree(SyntheticKey? key, bool fail) =>
            Drivers.ReadRegistrationTree(RegistryView.Registry32, "04.04", key, _ => ["gone", "sample"],
                (_, name) =>
                {
                    if (name == "gone") return null;
                    var item = new SyntheticKey();
                    children.Add(item);
                    return item;
                }, (_, field) => field switch
                {
                    "Name" => "Demo",
                    "FunctionLibrary" => fail ? throw new IOException("fixture") : path,
                    _ => null
                });
        check(ReadTree(null, false).Count == 0 && children.Count == 0, "missing registration tree needs no child");
        check(ReadTree(root, false) is [{ Name: "Demo", Architecture: "x86" }] && children.Single().Closes == 1,
            "a vanished registration does not hide a later entry");
        try { ReadTree(root, true); check(false, "registration error ignored"); }
        catch (IOException ex) { check(ex.Message == "fixture", "registration read error propagated"); }
        check(children.Count == 2 && children.All(k => k.Closes == 1) && root.Closes == 0,
            "registration handles closed once even on a failed field read");

        IEnumerable<Driver> Read(RegistryView view, string api)
        {
            yield return Drivers.Registration(view,api,"fallback",_ => null);
            yield return Drivers.Registration(view,api,"synthetic",key => key switch
            {
                "FunctionLibrary" => $"  \"{path}\"  ", "Name" => "Label", "Vendor" => 17, _ => null
            });
        }
        foreach (bool wide in new[] { false, true })
        {
            var drivers = Drivers.ListRegistrations(wide, Read);
            var expected = new[]{"Registry32:04.04","Registry32:05.00","Registry64:04.04","Registry64:05.00"};
            check(drivers.Select(d => d.Id).SequenceEqual(expected.Take(wide ? 4 : 2)
                .SelectMany(id => new[]{id+":fallback",id+":synthetic"})), "registration order and API views");
            check(drivers.All(d => d.FileExists
                ? d.LibraryPath==path && d.Name=="Label" && d.Vendor=="17" && d.Architecture=="x86"
                : d.LibraryPath=="" && d.Name=="fallback" && d.Vendor=="" && d.Architecture=="unbekannt"),
                "synthetic registration values and missing fields");
        }
    }

    private static void MemoryRegions(Action<bool,string> check)
    {
        foreach (var (windows, architecture) in new[] {
            (false, Architecture.X86), (true, Architecture.X64), (true, Architecture.Arm64) })
        {
            try { Gd101LoaderReview.RequirePlatform(windows, architecture); check(false, "unexpected worker platform"); }
            catch (PlatformNotSupportedException) { check(true, "reject unsupported platform " + architecture); }
        }
        Gd101LoaderReview.RequirePlatform(true, Architecture.X86);
        string folder = Path.GetFullPath("fixture");
        string path = Path.Combine(folder, "GODIAG", "GODIAG J2534 Driver", "GODIAG_PT32.dll");
        check(!Gd101LoaderReview.IsInstallationPath("", path) && !Gd101LoaderReview.IsInstallationPath("fixture", path) &&
            !Gd101LoaderReview.IsInstallationPath(folder, path + ".old") &&
            Gd101LoaderReview.IsInstallationPath(folder, path.ToLowerInvariant()), "exact absolute installation path required");

        const int image=0x10000, start=0x20000;
        var region = new Gd101LoaderReview.MemoryRegion32
        {
            BaseAddress=start, AllocationBase=image, RegionSize=16, State=0x1000, Type=0x1000000, Protect=0x20
        };
        nuint size = (nuint)Marshal.SizeOf<Gd101LoaderReview.MemoryRegion32>();
        bool Allowed(Gd101LoaderReview.MemoryRegion32 value, int address=start) =>
            Gd101LoaderReview.CanSample(image,address,value,size);
        foreach (uint access in new uint[]{0x20,0x40,0x80})
            check(Allowed(region with { Protect=access },start+10), "six bytes fit at the exact end " + access);
        check(!Allowed(region,start-1) && !Allowed(region,start+11), "no sample before or beyond the region");
        check(!Gd101LoaderReview.CanSample(image,start,region,size-1), "partial memory description");
        foreach (var conflict in new[]{region with {AllocationBase=0}, region with {State=0}, region with {Type=0},
                 region with {Protect=0x120}, region with {Protect=0x04}, region with {RegionSize=5}})
            check(!Allowed(conflict), "unreadable, foreign or incomplete region");

        bool Sample(int address, Action<byte[]> copy) =>
            Gd101LoaderReview.CheckSample(image, address, region, size, copy);
        check(!Sample(start+11, _ => throw new Exception("Invalid region read")),
            "invalid region stops before requesting a sample");
        check(!Sample(start+10, sample => Array.Clear(sample)) && Sample(start+10, sample => sample[5] = 1),
            "all six synthetic bytes checked for initialization");
    }
}
