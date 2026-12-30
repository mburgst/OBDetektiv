using OBDetektiv.Cli;
using OBDetektiv.Core;
using OBDetektiv.J2534;

namespace OBDetektiv.CliChecks;

// No CLI dispatch, worker process, Windows discovery or serial port. These are
// synthetic contract checks, including successful inputs that would require hardware in the app.
internal static class Suite
{
    private static readonly string Hash = new('A', 64);
    private static readonly ElmPort Port = new("COM7", Hash);
    private const string Marker = "--internal-worker";
    private const string Parked = "--confirm-stationary-stable";
    private const string Mode01 = "--confirm-mode01";

    private static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }

    private static T Reject<T>(Action action, string description) where T : Exception
    {
        try { action(); }
        catch (T error) { Console.WriteLine("PASS " + description); return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name + " for " + description);
    }

    public static void Main()
    {
        Contracts();
        ElmCommandSelection();
        Supervisor();
        Serial();
        Discovery();
        Registry();
        Outcomes();
    }

    private sealed record Request(string Kind, ElmPort Selected, int? Seconds = null, ElmLivePlan? Plan = null);

    private sealed class RequestRecorder : IElmRequests<Request>
    {
        public int Count { get; private set; }

        private Request Record(Request request)
        {
            Count++;
            return request;
        }

        public Request Probe(ElmPort port) => Record(new("probe", port));
        public Request Faults(ElmPort port) => Record(new("faults", port));
        public Request Data(ElmPort port) => Record(new("data", port));
        public Request Battery(ElmPort port, int seconds) => Record(new("battery", port, seconds));
        public Request Live(ElmPort port, ElmLivePlan plan) => Record(new("live", port, Plan: plan));
    }

    private static void ElmCommandSelection()
    {
        var recorder = new RequestRecorder();
        Request Match(string[] args) => ElmCommands.Match(args, recorder,
            _ => throw new InvalidOperationException("Internal ELM verb reached the public command path"));

        (string[] Fields, Request Expected)[] cases =
        [
            (["_elm-worker", Port.Port, Marker, Hash], new("probe", Port)),
            (["_elm-data-worker", Port.Port, Marker, Hash, Parked, "--confirm-standard-read"], new("data", Port)),
            (["_elm-faults-worker", Port.Port, Marker, Hash, Parked, "--confirm-0100-03"], new("faults", Port)),
            (["_elm-battery-worker", Port.Port, Marker, Hash, "30", "--confirm-stationary", "--confirm-start-test"],
                new("battery", Port, 30)),
            (["_elm-live-worker", Port.Port, Marker, Hash, "3", "2", ElmLive.DriveConsent, Mode01],
                new("live", Port, Plan: new ElmLivePlan(3, 2)))
        ];
        foreach (var (fields, expected) in cases)
        {
            int before = recorder.Count;
            Check(Match(fields) == expected && recorder.Count == before + 1, expected.Kind + " selects one typed request");
            Reject<ArgumentException>(() => Match(fields[..^1]), expected.Kind + " rejects truncated request");
            Reject<ArgumentException>(() => Match([fields[0], Port.Port, "--confirm", .. fields[3..]]),
                expected.Kind + " rejects public confirmation as internal marker");
            Check(recorder.Count == before + 1, expected.Kind + " validates before handing off");
        }

        Check(Match([.. cases[4].Fields, "--extended-values"]) == new Request("live", Port, Plan: new ElmLivePlan(3, 2, true)),
            "live preserves extended selection");
        int accepted = recorder.Count;
        Reject<ArgumentException>(() => Match(["_elm-worker", .. cases[1].Fields[1..]]), "probe rejects data arguments");
        Reject<ArgumentException>(() => Match(["_elm-data-worker", .. cases[0].Fields[1..]]), "data rejects probe arguments");
        foreach (string[] fields in new string[][] { [], ["elm-probe"], ["_ELM-worker"], ["_elm-data-worker "], ["_elm-unknown-worker"] })
        {
            var fallback = new Request("other", Port);
            Check(ElmCommands.Match(fields, recorder, args => ReferenceEquals(args, fields) ? fallback :
                throw new InvalidOperationException("Changed fallback arguments")) == fallback,
                "unmatched command stays unchanged " + fields.FirstOrDefault());
        }
        Check(recorder.Count == accepted, "mismatched and unrelated commands never reach an ELM request");
    }

    private static void Contracts()
    {
        static void Validate(string[] fields, Func<string[], bool> parse)
        {
            string label = fields[0] + "/" + fields.Length;
            Check(parse(fields), label + " valid");
            Reject<ArgumentException>(() => parse(null!), label + " missing array");
            Reject<ArgumentException>(() => parse(fields[..^1]), label + " truncated");
            Reject<ArgumentException>(() => parse([.. fields, "extra"]), label + " trailing");
            for (int i = 0; i < fields.Length; i++)
            {
                string[] bad = [.. fields];
                bad[i] = "invalid";
                Reject<ArgumentException>(() => parse(bad), label + " invalid field " + i);
            }
        }

        Validate(["_elm-worker", Port.Port, Marker, Hash], a => WorkerProtocol.Probe(a) == Port);
        Validate(["_elm-faults-worker", Port.Port, Marker, Hash, Parked, "--confirm-0100-03"],
            a => WorkerProtocol.Faults(a) == Port);
        Validate(["_elm-data-worker", Port.Port, Marker, Hash, Parked, "--confirm-standard-read"],
            a => WorkerProtocol.Data(a) == Port);
        // Check the two contracts in memory, without entering either command dispatcher.
        Reject<ArgumentException>(() => WorkerProtocol.Probe(["_elm-data-worker", Port.Port, Marker, Hash]),
            "data verb cannot be used with the shorter probe contract");
        Reject<ArgumentException>(() => WorkerProtocol.Data(["_elm-worker", Port.Port, Marker, Hash, Parked, "--confirm-standard-read"]),
            "probe verb cannot inherit a data confirmation");
        Reject<ArgumentException>(() => WorkerProtocol.Data(["_elm-data-worker", Port.Port, Marker, Hash,
            ElmLive.DriveConsent, "--confirm-standard-read"]), "passive driving consent never permits a stationary data read");

        string[] Battery(string seconds) =>
            ["_elm-battery-worker", Port.Port, Marker, Hash, seconds, "--confirm-stationary", "--confirm-start-test"];
        Validate(Battery("15"), a => WorkerProtocol.Battery(a) == (Port, 15));
        Check(WorkerProtocol.Battery(Battery("60")) == (Port, 60), "maximum battery duration");
        foreach (var seconds in new[] { "14", "61", "2147483648" })
            Reject<ArgumentException>(() => WorkerProtocol.Battery(Battery(seconds)), "battery duration " + seconds);

        string[] Live(string count, string interval, string consent = Parked) =>
            ["_elm-live-worker", Port.Port, Marker, Hash, count, interval, consent, Mode01];
        const string extended = "--extended-values";
        var battery = AdapterOptions.Battery(["elm-battery", Port.Port, Hash, "30", "--confirm-stationary", "--confirm-start-test"]);
        Check(battery.Port == Port && battery.Seconds == 30 &&
            WorkerProtocol.Battery(["_elm-battery-worker", battery.Port.Port, Marker, .. battery.Options]) == (Port, 30),
            "battery options round trip");
        Reject<ArgumentException>(() => AdapterOptions.Battery(["elm-battery", Port.Port, Hash, "+30",
            "--confirm-stationary", "--confirm-start-test"]), "battery requires unsigned duration");
        Reject<ArgumentException>(() => AdapterOptions.Battery(["elm-battery", Port.Port, Hash, "30",
            ElmLive.DriveConsent, "--confirm-start-test"]), "no passive consent for battery test");
        Reject<ArgumentException>(() => AdapterOptions.Battery(["wrong", Port.Port, Hash, "30",
            "--confirm-stationary", "--confirm-start-test"]), "wrong battery action");

        string[] fields = ["elm-live", Port.Port, Hash, "2", "2", ElmLive.DriveConsent, Mode01];
        var capture = AdapterOptions.Live([.. fields, "--extended", "--out", "only-supervisor.json"]);
        Check(capture.Port == Port && capture.Plan == new ElmLivePlan(2, 2, true) &&
            capture.Output == "only-supervisor.json" &&
            capture.Options.SequenceEqual([Hash, "2", "2", ElmLive.DriveConsent, Mode01, extended]) &&
            WorkerProtocol.Live(["_elm-live-worker", Port.Port, Marker, .. capture.Options]) == (Port, capture.Plan),
            "extended passive consent retained without leaking output path");
        fields[5] = Parked;
        var normal = AdapterOptions.Live(fields);
        Check(normal.Output == null && normal.Options.SequenceEqual([Hash, "2", "2", Parked, Mode01]),
            "standard stationary live options");
        foreach (int i in Enumerable.Range(0, fields.Length))
        {
            string[] bad = [.. fields];
            bad[i] = "invalid";
            Reject<ArgumentException>(() => AdapterOptions.Live(bad), "invalid public live field " + i);
        }
        Validate(Live("1", "1"), a => WorkerProtocol.Live(a) == (Port, new ElmLivePlan(1, 1)));
        Check(WorkerProtocol.Live([.. Live("300", "10", ElmLive.DriveConsent), extended]) ==
            (Port, new ElmLivePlan(300, 10, true)), "bounded extended passive recording");
        Check(WorkerProtocol.Live([.. Live("2", "2"), extended]).Plan.Extended, "stationary extended recording");
        Reject<ArgumentException>(() => WorkerProtocol.Live(Live("0", "1")), "zero samples");
        Reject<ArgumentException>(() => WorkerProtocol.Live(Live("301", "1")), "excess samples");
        Reject<ArgumentException>(() => WorkerProtocol.Live(Live("1", "11")), "interval too long");
        Reject<ArgumentException>(() => WorkerProtocol.Live([.. Live("1", "1"), extended]), "extended interval too short");
        Reject<ArgumentException>(() => WorkerProtocol.Live([.. Live("1", "2"), extended, extended]), "duplicate suffix");
        Reject<ArgumentException>(() => WorkerProtocol.Faults(
            ["_elm-faults-worker", Port.Port, Marker, Hash, ElmLive.DriveConsent, "--confirm-0100-03"]),
            "passive consent cannot authorize fault reading");
    }

    private static void Supervisor()
    {
        string path = Path.GetFullPath("synthetic.dll");
        string[] opts = ["--sha256", Hash, "--dll-path", path];
        var expected = new ProbeDriverBinding("fixture", path, Hash);
        Reject<ArgumentException>(() => AdapterOptions.Standard([]), "missing OBD action");
        Reject<ArgumentException>(() => AdapterOptions.Select([]), "missing ELM action");
        string[] Standard(string action, params string[] tail) =>
            [action, "fixture", "--confirm-stationary", .. opts, .. tail];
        Check(AdapterOptions.Standard(Standard("obd-route")) == ("_route-worker", expected, (string?)null), "bound route");
        Check(AdapterOptions.Standard(Standard("obd-faults")) == ("_fault-worker", expected, (string?)null), "bound faults");
        Check(AdapterOptions.Standard(Standard("obd-snapshot", "--out", "demo.json")) ==
            ("_obd-worker", expected, "demo.json"), "snapshot output stays with supervisor");
        Reject<ArgumentException>(() => AdapterOptions.Standard(Standard("unknown")), "unknown OBD action");
        Reject<ArgumentException>(() => AdapterOptions.Standard(Standard("obd-route", "--out", "demo.json")), "no route output");
        Reject<ArgumentException>(() => AdapterOptions.Standard(Standard("obd-snapshot", "--out", " ")), "empty output path");
        Reject<ArgumentException>(() => AdapterOptions.Standard(Standard("obd-snapshot", "--out", "--flag")), "flag as output path");
        Check(AdapterOptions.Engine(["engine-uds", "fixture", "part", "--confirm-stationary",
            "--confirm-engine-route", .. opts]) == expected, "bound engine route");
        Reject<ArgumentException>(() => AdapterOptions.Engine(["engine-uds", "fixture", "part",
            ElmLive.DriveConsent, "--confirm-engine-route", .. opts]), "no engine route with passive consent");

        foreach (var fields in new string[][]
        {
            ["elm-probe", Port.Port, Hash, "--confirm-stationary"],
            ["elm-faults", Port.Port, Hash, Parked, "--confirm-0100-03"],
            ["elm-data", Port.Port, Hash, Parked, "--confirm-standard-read"]
        })
        {
            Check(AdapterOptions.Select(fields) == Port, "confirmed " + fields[0]);
            Reject<ArgumentException>(() => AdapterOptions.Select(fields[..^1]), "missing consent " + fields[0]);
            fields[2] = "invalid";
            Reject<ArgumentException>(() => AdapterOptions.Select(fields), "wrong binding " + fields[0]);
        }
        Reject<ArgumentException>(() => AdapterOptions.Select(["unknown"]), "unknown ELM action");
        var engine = WorkerProtocol.Arguments("dotnet", "cli.dll", "_engine-uds-worker", "fixture", "dtc", opts);
        Check(engine.SequenceEqual(["cli.dll", "_engine-uds-worker", "fixture", Marker, "dtc", .. opts]) &&
              WorkerProtocol.EcuWorkerBinding(engine.Skip(1).ToArray(), 4) == expected, "managed host UDS option positions");
        var obd = WorkerProtocol.Arguments("cli.exe", "cli.dll", "_obd-worker", "fixture", options: opts);
        Check(obd.SequenceEqual(["_obd-worker", "fixture", Marker, .. opts]) &&
              WorkerProtocol.EcuWorkerBinding(obd.ToArray(), 3) == expected, "app host snapshot option positions");
        Reject<ArgumentException>(() => WorkerProtocol.EcuWorkerBinding([], 3), "missing binding");
        Reject<ArgumentException>(() => WorkerProtocol.EcuWorkerBinding(["x", "fixture", "--confirm", .. opts], 3),
            "public consent is not an internal marker");
        Reject<ArgumentException>(() => WorkerProtocol.EcuWorkerBinding(["x", "fixture", Marker, .. opts, "extra"], 3),
            "trailing binding argument");
        Reject<InvalidOperationException>(() => WorkerProtocol.Arguments(null, "", "x", "fixture"), "missing process");
        var probe = WorkerProtocol.Arguments("cli", "cli.dll", "_probe-worker", "fixture");
        Check(WorkerProtocol.ProbeOptions(probe.ToArray(), Marker) == (null, null), "unbound probe");
        Check(WorkerProtocol.ProbeOptions([.. probe, .. opts], Marker) == (Hash, path), "bound probe");
        Check(WorkerProtocol.ProbeOptions([.. probe, .. opts[..2]], Marker) == (Hash, (string?)null), "hash-only probe");
        Reject<ArgumentException>(() => WorkerProtocol.ProbeOptions(["x"], Marker), "probe requires marker");
        Reject<ArgumentException>(() => WorkerProtocol.ProbeOptions([.. probe, "--sha256", "bad"], Marker), "bad probe hash");
        var failed = Reject<InvalidOperationException>(() =>
            WorkerProtocol.RequireSuccess(new(2, "stale", " error ")), "failed child");
        var journal = Reject<InvalidOperationException>(() =>
            WorkerProtocol.RequireSuccess(new(1, "stale", " error ", "fixture")), "failed child with journal");
        Check(failed.Message == "error" && journal.Message == "error Journal-ID: fixture", "errors preserve journal only when present");
        Check(WorkerProtocol.RequireSuccess(new(0, " data ", "")) == " data ", "raw success output");
        Check(WorkerProtocol.SnapshotOutput(" ok ", null) == "ok", "console-only output");

        string dir = Directory.CreateTempSubdirectory("obd-contract-").FullName;
        try
        {
            string file = Path.Combine(dir, "recording.json");
            var demo = Telemetry.MakeDemo(10);
            var json = ReportJson.Serialize(demo);
            WorkerProtocol.SaveLive(null, demo);
            WorkerProtocol.SaveLive(file, null);
            Reject<InvalidDataException>(() => WorkerProtocol.SnapshotOutput("null", file), "empty snapshot");
            Check(!File.Exists(file), "missing recording creates no file");
            WorkerProtocol.SaveLive(file, demo);
            Check(Telemetry.Load(file).Frames.Count == 10, "save simulated live recording");
            Reject<IOException>(() => WorkerProtocol.SaveLive(file, demo), "do not overwrite recording");
            string snapshot = Path.Combine(dir, "snapshot.json");
            Check(WorkerProtocol.SnapshotOutput(json, snapshot) == json.Trim() &&
                Telemetry.Load(snapshot).Frames.Count == 10, "save simulated snapshot");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void Serial()
    {
        Check(ElmSelection.Started(0x18, 0) && !ElmSelection.Started(0, 0) &&
            !ElmSelection.Started(8, 1), "only started devices without problems");
        var other = Port with { Port = "COM3" };
        var duplicate = Port with { Binding = new string('B', 64) };
        Check(ElmSelection.Unique([Port, other, duplicate]).SequenceEqual([other]), "exclude ambiguous mapping");
        Check(ElmSelection.Unique([Port, other]).SequenceEqual([other, Port]), "stable port order");
        ElmSelection.CheckConflict("CarPort", 0);
        Reject<InvalidOperationException>(() => ElmSelection.CheckConflict("CarPort", 1), "concurrent diagnostics");
        var link = new FakeLink();
        Check(link.ReadAvailableByte() == -1 && link.Reads == 0, "empty buffer does not read");
        link.Available = 1;
        Check(link.ReadAvailableByte() == 0 && link.Reads == 1, "zero is a received byte");
        link.Next = -1;
        Reject<IOException>(() => link.ReadAvailableByte(), "unexpected end of input");
        Reject<IOException>(() => link.Send(ElmRequest.Identify), "pending data before ATI");
        Reject<IOException>(() => link.Send(ElmFaultStep.Route), "pending data before route");
        Reject<IOException>(() => link.SendCommand("0904"), "pending data before vehicle data");
        Reject<IOException>(() => link.SendPid(0x0C), "pending data before PID");
        link.Available = 0;
        Reject<ArgumentOutOfRangeException>(() => link.Send((ElmRequest)99), "unknown adapter operation");
        Reject<ArgumentOutOfRangeException>(() => link.Send((ElmFaultStep)99), "unknown fault step");
        Reject<ArgumentOutOfRangeException>(() => link.SendCommand("0904\r0904"), "multiple commands");
        Reject<ArgumentOutOfRangeException>(() => link.SendPid(0xff), "unlisted PID");
        Check(link.Frames.Count == 0, "no frames on refusal");
        link.Send(ElmRequest.Identify);
        link.Send(ElmRequest.ReadVoltage);
        link.Send(ElmFaultStep.Route);
        link.SendCommand("0904");
        link.SendPid(0x5E);
        Check(link.Frames.SequenceEqual(["ATI\r", "ATRV\r", "0100\r", "0904\r", "015E\r"]), "exact serial framing");
        link.Close();
        link.Stuck = true;
        Reject<IOException>(link.Close, "unconfirmed port closure");
        Check(link.CloseCalls == 2, "one close attempt per request");
    }

    private sealed class Handle : IDisposable
    {
        public int Closed { get; private set; }
        public void Dispose() => Closed++;
    }

    private sealed class Ports : ElmWindows.IPorts
    {
        internal int Reads { get; private set; }
        internal bool Unreadable { get; set; }
        public ElmPort[] Read()
        {
            Reads++;
            if (Unreadable) throw new IOException();
            return [Port];
        }
    }

    private static void Discovery()
    {
        var seen = new List<string>();
        string[] Keys() => ["gone","lost","disabled","broken","empty","wrong","other","duplicate","first","second","ok"];
        uint? Locate(string instance)
        {
            Check(instance.StartsWith(ElmPort.Gd101UsbKey + "\\", StringComparison.Ordinal), "bounded device instance");
            return instance.Split('\\')[^1] switch { "gone" => null, "lost" => 1, "disabled" => 2, "broken" => 3, _ => 4 };
        }
        static (uint, uint)? Status(uint node) => node switch
        {
            1 => null, 2 => (0,0), 3 => (8,1), _ => (8,0)
        };
        (object?,object?) Read(string key)
        {
            seen.Add(key);
            return key switch
            {
                "empty" => (null,null), "wrong" => (4,"usbser"), "other" => ("COM4","foreign"),
                "duplicate" => ("COM8","usbser"), "ok" => ("COM7","usbser"), _ => ("COM5","usbser")
            };
        }
        static string[] Mapped(string port) => port == "COM8"
            ? [@"\Device\USBSER1", @"\Device\USBSER2"] : [@"\Device\USBSER3"];
        Check(ElmDiscovery.Select(null, Mapped, Locate, Status, Read).Length == 0, "absent USB tree");
        Check(ElmDiscovery.Select(() => throw new Exception("Must not enumerate"), null, Locate, Status, Read).Length == 0,
            "absent map stops before enumeration");
        var ports = ElmDiscovery.Select(Keys, Mapped, Locate, Status, Read);
        Check(seen.SequenceEqual(Keys().Skip(4)), "read only started nodes with confirmed status");
        Check(ports is [{ Port: "COM7" }] && ports[0] == ElmPort.FromWindows(ElmPort.Gd101UsbKey + @"\ok",
            "usbser","COM7", Mapped("COM7")), "unique service, mapping and port required");

        var catalog = new Ports();
        var error = Reject<PlatformNotSupportedException>(() => ElmWindows.Discover(false, catalog), "unsupported port discovery");
        Check(catalog.Reads == 0 && error.Message == "GD101-Erkennung benötigt Windows.", "no search on unsupported systems");
        Check(ElmWindows.Discover(true, catalog).Single() == Port && catalog.Reads == 1, "preserve selected port and binding");
        catalog.Unreadable = true;
        Reject<IOException>(() => ElmWindows.Discover(true, catalog), "discovery failure cannot imply empty ports");
        Check(catalog.Reads == 2, "no second search after failure");

        ElmDiscovery.RequireWindows(true);
        var unsupported = Reject<PlatformNotSupportedException>(() => ElmDiscovery.RequireWindows(false), "unsupported serial platform");
        Check(unsupported.Message == "GD101 benötigt Windows.", "serial access fails before the adapter lock");
        if (!OperatingSystem.IsWindows())
        {
            Reject<PlatformNotSupportedException>(() => ElmWindows.Discover(), "unsupported discovery platform");
            Reject<PlatformNotSupportedException>(() => ElmWindows.Probe(Port), "unsupported probe platform");
        }

        var names = new List<string>();
        ElmDiscovery.CheckConflicts(n => { names.Add(n); return []; });
        Check(names.SequenceEqual(["J1979Tester","CarPort"]), "both conflicting programs checked");
        foreach (var name in names)
        {
            var a = new Handle();
            var b = new Handle();
            var conflict = Reject<InvalidOperationException>(() =>
                ElmDiscovery.CheckConflicts(n => n == name ? [a,b] : []), "conflict " + name);
            Check(a.Closed == 1 && b.Closed == 1 && conflict.Message.Contains(name,StringComparison.Ordinal),
                "release every process handle before reporting conflict");
        }
    }

    private sealed class Key(string path) : IDisposable
    {
        public string Path => path;
        public int Closed { get; private set; }
        public void Dispose() => Closed++;
    }

    private sealed class DeviceKeys : ElmDiscovery.IDeviceKeys<Key>
    {
        public readonly List<Key> Opened = [];
        public bool Fail;
        public string[] Children(Key key) => key.Path == "root"
            ? ["missing", "unknown", "gone", "no-parameters", "numeric", "ok"] : throw new Exception(key.Path);
        public string[] Names(Key key) => key.Path == "map"
            ? [@"\Device\USBSER1", @"\Device\USBSER2", "invalid"] : throw new Exception(key.Path);
        public Key? Open(Key key, string name)
        {
            if (name is "missing" or "unknown") throw new Exception("Inspected a node with a failed status");
            if (name == "gone" || key.Path == "no-parameters") return null;
            var child = new Key(key.Path == "root" ? name : key.Path + "/" + name);
            Opened.Add(child);
            return child;
        }
        public object? Value(Key key, string name) => (key.Path, name) switch
        {
            ("numeric/Device Parameters", "PortName") => 7,
            ("ok/Device Parameters", "PortName") => Fail ? throw new IOException("reading port") : "COM7",
            ("ok", "Service") => "usbser",
            ("map", @"\Device\USBSER1") => "com7",
            ("map", @"\Device\USBSER2") => "COM70",
            ("map", "invalid") => 7,
            _ => throw new Exception(key.Path + " " + name)
        };
    }

    private static void Registry()
    {
        using var root = new Key("root");
        using var map = new Key("map");
        var keys = new DeviceKeys();
        // Nonzero return codes invalidate even plausible output parameters.
        static (uint, uint) Locate(string id) => id.Split('\\')[^1] switch
        {
            "missing" => (1, 123), "unknown" => (0, 4), _ => (0, 5)
        };
        static (uint, uint, uint) Status(uint node) => node switch
        {
            4 => (1, 8, 0), 5 => (0, 8, 0), _ => throw new Exception("Queried a missing node")
        };
        ElmPort[] Find(Key? usb, Key? serial) => ElmDiscovery.FromRegistry(usb, serial, keys, Locate, Status);
        Check(Find(null, map).Length == 0 && Find(root, null).Length == 0 && keys.Opened.Count == 0,
            "both synthetic registry roots required before looking up devices");
        Check(Find(root, map) is [{ Port: "COM7" }] && keys.Opened.Count == 5 && keys.Opened.All(k => k.Closed == 1),
            "ignore vanished and malformed registrations and close keys after matching the serial mapping");
        keys.Opened.Clear();
        keys.Fail = true;
        Reject<IOException>(() => Find(root, map), "propagate an interrupted registration read");
        Check(keys.Opened.Count == 5 && keys.Opened.All(k => k.Closed == 1) && root.Closed == 0 && map.Closed == 0,
            "close nested keys on error and leave borrowed roots open");
    }

    private static void Outcomes()
    {
        foreach (string scenario in new[] { "mil-on", "low-voltage" })
        {
            var result = ElmDataLab.Run(scenario).Result;
            var expected = new { result, findings = scenario == "mil-on" ? VehicleDataAnalysis.Analyze(result.Data!) : null };
            Check(ReportJson.Serialize(CliOutcome.Vehicle(result)) == ReportJson.Serialize(expected),
                "only completed snapshots supply findings in the CLI output for " + scenario);
        }
        Check(CliOutcome.Lab(true) == 0 && CliOutcome.Lab(false) == 1, "lab mismatch fails the command");
        foreach (var state in new[] { "simulated","supply-stop","read-timeout","unexpected-id","cleanup-unconfirmed" })
            Check(CliOutcome.Gateway(state) == 0, "expected simulation outcome " + state);
        Check(CliOutcome.Gateway("status-error") == 1 && CliOutcome.Gateway("worker-error") == 1,
            "an unexpected gateway outcome fails the command");
        foreach (var (platform, label) in new[] { (System.Runtime.InteropServices.OSPlatform.Windows,"Windows"),
            (System.Runtime.InteropServices.OSPlatform.Linux,"Linux"), (System.Runtime.InteropServices.OSPlatform.OSX,"macOS"),
            (System.Runtime.InteropServices.OSPlatform.FreeBSD,"Other") })
            Check(CliOutcome.Platform(p => p == platform) == label, "support metadata " + label);
        foreach (var missing in new string?[] { null, "", " " })
            Reject<InvalidOperationException>(() => CliOutcome.ProcessPath(missing), "no child process without an executable path");
        Check(CliOutcome.ProcessPath("demo path") == "demo path", "preserve spaces in an executable path");
        // Validate arity only. Never invoke discovery or open a worker.
        foreach (var (args, syntax) in new[] {
            (new[] { "driver-check", "fixture" }, "driver-check DRIVER"), (new[] { "elm-ports" }, "elm-ports") })
        {
            CliOutcome.RequireArguments(args, args.Length, syntax);
            foreach (var invalid in new string[][] { args[..^1], [..args,"unexpected"] })
                Check(Reject<ArgumentException>(() => CliOutcome.RequireArguments(invalid, args.Length, syntax),
                    "wrong argument count before discovery").Message == syntax, "show usage for " + args[0]);
        }
        var driver = new Driver("id","test","","fixture","04.04","",false,"unknown");
        Check(CliOutcome.Driver([driver],"id") == driver, "driver selection by exact key");
        Reject<ArgumentException>(() => CliOutcome.Driver([driver],"ID"), "unknown registration");
        Reject<InvalidOperationException>(() => CliOutcome.Driver([driver,driver],"id"), "ambiguous registration");

        using var plain = System.Text.Json.JsonDocument.Parse(CliOutcome.Error(new IOException("fixture")));
        Check(plain.RootElement.GetProperty("details").GetArrayLength() == 0, "single failure has no nested details");
        var nested = new AggregateException(new AggregateException(Enumerable.Range(0,10).Select(n => new IOException("e"+n))));
        using var details = System.Text.Json.JsonDocument.Parse(CliOutcome.Error(nested));
        var entries = details.RootElement.GetProperty("details");
        Check(entries.GetArrayLength() == 8 && entries[0].GetString() == "e0" && entries[7].GetString() == "e7",
            "nested process failures are flattened and capped");
        using var console = new StringWriter();
        using var pipe = new MemoryStream();
        CommandHelp.Write(["help"],false,() => throw new Exception("Unexpected pipe"),console);
        CommandHelp.Write(["help"],true,() => pipe,TextWriter.Null);
        Check(pipe.CanWrite && pipe.ToArray().SequenceEqual(System.Text.Encoding.UTF8.GetBytes(console.ToString())) &&
            console.ToString().Contains("Steuergeräte",StringComparison.Ordinal), "console help equals BOM-free UTF-8 output");

        const string faults = "_elm-faults-worker";
        Check(WorkerProtocol.Timeout(faults).TotalSeconds == ElmFaults.WorkerSeconds &&
            WorkerProtocol.Timeout("_elm-worker").TotalSeconds == 25, "operation-specific worker deadlines");
        Check(WorkerProtocol.Output(new(0," ok ",""),"_elm-worker",Port.Port,null,null) == "ok", "ordinary response");
        var stopped = new ElmReading(ElmReading.Live,Port.Port,"port-unavailable",null,null,null,null,false,false,"","","");
        var response = new WorkerResult(0,ReportJson.Serialize(new ElmFaultTrace(stopped,[])),"");
        Reject<InvalidDataException>(() => WorkerProtocol.Output(response,faults,Port.Port,[],null), "missing response binding");
        Reject<InvalidDataException>(() => WorkerProtocol.Output(response,faults,"COM9",[Hash],null), "wrong response port");
        Check(WorkerProtocol.Output(response,faults,Port.Port,[Hash],null).Contains("port-unavailable",StringComparison.Ordinal),
            "unavailable adapter does not become an empty error memory");
    }

    private sealed class FakeLink : ElmSerialLink
    {
        public int Available, Next, Reads, CloseCalls;
        public bool Stuck;
        public List<string> Frames { get; } = [];
        public override long Milliseconds => 0;
        public override void Open() => throw new NotSupportedException();
        public override void Wait() => throw new NotSupportedException();
        protected override int Pending => Available;
        protected override int ReadByte() { Reads++; return Next; }
        protected override void WriteFrame(string frame) => Frames.Add(frame);
        protected override bool IsOpen => Stuck;
        protected override void ClosePort() => CloseCalls++;
    }
}
