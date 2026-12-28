using System.Text;
using OBDetektiv.Core;

// Replay only responses already produced by the synthetic labs. No serial implementation,
// Windows APIs, external worker process or persisted device identity is involved.
internal static class ElmLinkChecks
{
    private sealed class Script(ElmReading source, IEnumerable<ElmExchange> rows) : IElmDataLink, IElmLiveLink
    {
        private readonly Queue<byte> _bytes = new();
        private readonly Queue<(string Command, string Hex)> _responses = new(
            new[] { ("ATI", source.IdentityHex), ("ATRV", source.VoltageHex) }.Concat(rows.Select(e => (e.Command, e.Hex))));
        public int Opens, Closes, Sent;
        public int FailAt = -1;
        public int DelayAt = -1;
        public bool FailOpen, FailClose;
        public int Remaining => _responses.Count;
        public long Milliseconds { get; private set; }
        public void Open()
        {
            Opens++;
            if (FailOpen) throw new UnauthorizedAccessException();
            foreach (var b in Convert.FromHexString(source.InitialHex)) _bytes.Enqueue(b);
        }
        public void Close() { Closes++; if (FailClose) throw new IOException(); }
        public void Wait() => Milliseconds += 10;
        public int ReadAvailableByte() => _bytes.TryDequeue(out var b) ? b : -1;
        public void Send(ElmRequest request) => Reply(request == ElmRequest.Identify ? "ATI" : "ATRV");
        public void Send(ElmFaultStep step) => Reply(ElmFaults.Command(step));
        public void SendPid(byte pid) => Reply($"01{pid:X2}");
        public void SendCommand(string command) => Reply(command);
        private void Reply(string cmd)
        {
            var next = _responses.Dequeue();
            if (cmd != next.Command || _bytes.Count != 0) throw new Exception("Unexpected simulated command " + cmd);
            if (++Sent == FailAt) throw new IOException("Synthetic interruption");
            if (Sent == DelayAt) Milliseconds += 300_000;
            foreach (var b in Convert.FromHexString(next.Hex)) _bytes.Enqueue(b);
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        var port = new ElmPort("COM98", new string('A', 64));
        var bad = port with { Binding = "incomplete" };
        var setup = ElmDataLab.Run("mil-on").Result.Trace.Adapter;
        static string Json(object value) => ReportJson.Serialize(value);
        static string Hex(string value) => Convert.ToHexString(Encoding.ASCII.GetBytes(value));
        void Reject<T>(Action action, string reason) where T : Exception
        {
            try { action(); }
            catch (T) { check(true, reason); return; }
            check(false, reason);
        }

        // Even entering the in-memory open operation requires a valid selection and plan.
        string prefix = ElmPort.Gd101UsbKey + "\\";
        string[] devices = [@"\Device\USBSER1"];
        check(ElmPort.FromWindows(prefix, "usbser", port.Port, devices) == null &&
            ElmPort.FromWindows(prefix + "test", "usbser", "COM01", devices) == null,
            "Reject missing instance and leading-zero port even with one serial mapping");
        Reject<InvalidOperationException>(() => ElmPort.RequireSelected([bad], bad), "Invalid binding cannot select itself");
        var unopened = new Script(setup, []);
        foreach (Action read in new Action[] {
            () => Elm327.Probe(unopened, bad), () => ElmFaults.Read(unopened, bad),
            () => ElmVehicleData.Read(unopened, bad), () => ElmBatteryTest.Read(unopened, bad, 20),
            () => ElmLive.Read(unopened, bad, new(1, 1)), () => ElmLive.Read(unopened, port, new(1, 1, true)),
            () => ElmBatteryTest.Read(unopened, port, 14), () => ElmFaults.Command((ElmFaultStep)999) })
            Reject<ArgumentException>(read, "Invalid selection, timing or command rejected");
        check(unopened.Opens == 0 && unopened.Sent == 0, "Invalid arguments never touch even the fake transport");
        var denied = new Script(setup, []) { FailOpen = true };
        var none = Elm327.Probe(denied, port);
        check(!none.Opened && denied.Sent == 0 && denied.Closes == 0 && none.State == "port-unavailable", "Unavailable fake link");
        var good = Elm327.Probe(new Script(setup, []), port);
        check(ElmEvidence.ParseWorker(Json(good), port) == good && good.IdentityUtc <= good.VoltageUtc, "Timestamped synthetic adapter roundtrip");
        foreach (var id in new[] { "ELM327 V10.22Z", "ELM327 v0.0", "ELM327 v11.0", "ELM327 v1.23" })
        {
            var reading = Elm327.Probe(new Script(setup with { IdentityHex = Hex(id + ">") }, []), port);
            check(reading.Identity == id && reading.Voltage == good.Voltage, "Accept bounded version " + id);
        }
        foreach (var id in new[] { "ELM327 v000.0", "ELM327 v1.", "ELM327 v.2a", "ELM327 V1x2", "ELM327 v1.123",
            "ELM327 11.01", "ELM327 V1.1aa", "ELM327 v1.0#", "ELM328 v1.2", "ELM327 X2.00" })
        {
            var fake = new Script(setup with { IdentityHex = Hex(id + ">") }, []);
            check(Elm327.Probe(fake, port).State == "identity-invalid" && fake.Sent == 1, "Reject identity before voltage " + id);
        }
        foreach (var (value, expected) in new (string, decimal?)[] {
            ("0v", 0m), ("11.800  V", 11.8m), ("15.50V", 15.5m), ("40 V", 40m),
            ("40.001V", null), ("0.1.1V", null), ("1.V", null), ("1.2", null), ("111V", null),
            ("+12V", null), ("1.1234V", null), ("1.0VV", null), ("12!V", null), ("1  x", null) })
        {
            var reading = Elm327.Probe(new Script(setup with { VoltageHex = Hex(value + ">") }, []), port);
            check(reading.Voltage == expected && reading.State == (expected == null ? "voltage-invalid" :
                expected is >= 11.8m and <= 15.5m ? "within-development-limits" : "voltage-out-of-range"), "Voltage grammar " + value);
        }
        var utc = good.IdentityUtc!.Value;
        var stored = System.Text.Json.Nodes.JsonNode.Parse(Json(good))!;
        foreach (var time in new[] { "2026-01-02T03:04:05Z", "2026-01-02T03:04:05.1234567+00:00" })
        {
            stored["identityUtc"] = time;
            stored["voltageUtc"] = time;
            var parsed = ElmEvidence.Parse(Encoding.UTF8.GetBytes(stored.ToJsonString()));
            check(parsed.VoltageUtc == DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture),
                "Explicit UTC capture time survives the offline adapter archive");
        }
        foreach (var time in new[] { "2026-01-02T03:04:05", "2026-01-02T03:04:05+01:00", "2026-02-29T03:04:05Z" })
        {
            stored["identityUtc"] = time;
            Reject<InvalidDataException>(() => ElmEvidence.Parse(Encoding.UTF8.GetBytes(stored.ToJsonString())),
                "Missing zone, non-UTC offset or invalid calendar date cannot establish a capture time");
        }
        var invalidId = none with { State = "identity-invalid", Opened = true, Closed = true, IdentityHex = Hex("?>") };
        var rejected = ElmEvidence.Parse(Encoding.UTF8.GetBytes(Json(invalidId)));
        check(rejected.Stop && rejected.Identity == null && rejected.Voltage == null && rejected.Phases[1].ReceivedBytes == 2,
            "An unusable identification reply preserves the byte count without inventing voltage");
        var unexpected = invalidId with { State = "unexpected-input", InitialHex = Hex("extra>"), IdentityHex = "" };
        check(ElmEvidence.Parse(Encoding.UTF8.GetBytes(Json(unexpected))).Phases[0] is
            { Finding: "unklare Eingangsdaten", Attention: true }, "Unsolicited initial bytes require attention");
        check(ElmEvidence.Parse(Encoding.UTF8.GetBytes("\uFEFF" + Json(none))).State == "port-unavailable",
            "BOM accepted without inferring an open connection");
        Reject<InvalidDataException>(() => ElmEvidence.Parse("null"u8), "Null archive");
        Reject<InvalidDataException>(() => ElmEvidence.ParseWorker(new string(' ', ElmEvidence.MaxBytes + 1), port), "Excessive input");
        var archive = Directory.CreateTempSubdirectory("OBDetektiv-evidence-");
        try
        {
            string target = Path.Combine(archive.FullName,"evidence.json");
            var unavailable = none with { IdentityUtc=null, VoltageUtc=null };
            foreach (var invalid in new[] {
                good with { State="identity-invalid" },
                good with { IdentityUtc=DateTimeOffset.MinValue }, good with { VoltageUtc=DateTimeOffset.MinValue },
                good with { IdentityUtc=utc.ToOffset(TimeSpan.FromHours(-1)) },
                good with { VoltageUtc=utc.ToOffset(TimeSpan.FromHours(1)) },
                good with { VoltageUtc=utc.AddMilliseconds(-1) }, good with { Identity=null }, good with { Voltage=null },
                good with { IdentityHex=null! }, good with { InitialHex=new string('0',Elm327.MaxBytes*2+2) },
                good with { State="voltage-invalid" }, good with { State="voltage-invalid", Voltage=null, VoltageUtc=null, VoltageHex="" },
                unavailable with { State="voltage-timeout", Opened=true, Closed=true },
            unavailable with { State="identity-invalid", Opened=true, Closed=true },
            unavailable with { State="voltage-unsupported", Opened=true, Closed=true },
            unavailable with { IdentityHex=Hex("?>") },
            good with { State="identity-timeout" }, good with { State="voltage-timeout" },
            good with { Identity=null, Voltage=null, IdentityUtc=null, VoltageUtc=null },
            good with { Voltage=null, IdentityUtc=null, VoltageUtc=null, VoltageHex="", State="communication-error",
                InitialHex=Hex("unexpected>") },
            unavailable with { Closed=true }, unavailable with { InitialHex="0D" },
                unavailable with { VoltageHex="0D" }, unavailable with { Voltage=12m } })
            {
                Reject<InvalidDataException>(() => ElmEvidence.SaveNew(invalid,target), "Invalid evidence rejected on save");
                check(!File.Exists(target), "Rejected evidence leaves no file");
            }
        }
        finally { archive.Delete(true); }
        foreach (var invalid in new[] {
            good with { Source = "other" }, good with { Port = "COM0" }, good with { Port = "COM97" },
            good with { IdentityUtc = null }, good with { VoltageUtc = null }, good with { IdentityUtc = DateTimeOffset.MinValue },
            good with { VoltageUtc = DateTimeOffset.MinValue }, good with { VoltageUtc = utc.AddSeconds(-1) },
            good with { VoltageUtc = utc.ToOffset(TimeSpan.FromHours(1)) }, good with { Identity = null },
            good with { Voltage = null }, good with { IdentityHex = "ZZ" }, good with { VoltageHex = "1" },
            good with { InitialHex = Hex("unexpected>") }, good with { Opened = false }, good with { State = "bogus" },
            none with { Closed = true }, none with { InitialHex = "0D" }, none with { Voltage = 12m } })
            Reject<InvalidDataException>(() => ElmEvidence.ParseWorker(Json(invalid), port), "Adapter rejects inconsistent provenance, state or timestamps");
        Reject<InvalidDataException>(() => ElmEvidence.ParseWorker(Json(good), bad), "Invalid fixture binding");
        var undated = ElmEvidence.Parse(Encoding.UTF8.GetBytes(Json(good with { IdentityUtc = null, VoltageUtc = null })));
        check(undated.Summary.Contains("Zeit unbekannt") && undated.Html().Contains("ELM327"), "Historical unknown time stays unknown");
        foreach (var (fixture, expected) in new[] {
            (setup with { InitialHex = Hex("unrelated>") }, "unexpected-input"),
            (setup with { IdentityHex = "" }, "identity-timeout"), (setup with { IdentityHex = Hex("?>") }, "identity-invalid"),
            (setup with { VoltageHex = "" }, "voltage-timeout"), (setup with { VoltageHex = Hex("12.") }, "voltage-invalid"),
            (setup with { VoltageHex = Hex("?>") }, "voltage-unsupported"), (setup with { VoltageHex = Hex("10.0V>") }, "voltage-out-of-range") })
        {
            var link = new Script(fixture, []);
            var result = Elm327.Probe(link, port);
            check(result.State == expected && result.Stop && link.Closes == 1, "Probe stops on " + expected);
            var view = ElmEvidence.Parse(Encoding.UTF8.GetBytes(Json(result)));
            check(view.State == expected && view.Stop && view.Summary.Contains("Stopp"), "Offline evidence retained for " + expected);
        }
        foreach (int failure in new[] { 1, 2 })
        {
            var link = new Script(setup, []) { FailAt = failure };
            var interrupted = Elm327.Probe(link, port);
            check(ElmEvidence.ParseWorker(Json(interrupted), port).State == "communication-error" && link.Closes == 1, "Interrupt probe " + failure);
        }

        ElmDataResult Data(ElmDataTrace trace) => ElmVehicleData.ParseWorker(Json(trace), port);
        ElmLiveResult Live(ElmLiveTrace trace) => ElmLive.ParseWorker(Json(trace), port, trace.Plan);
        ElmFaultResult Faults(ElmFaultTrace trace) => ElmFaults.ParseWorker(Json(trace), port);
        foreach (var id in new[] { "mil-on", "minimal", "timeout", "low-voltage", "no-route", "mode06-fail" })
        {
            var fixture = ElmDataLab.Run(id).Result;
            var t = fixture.Trace;
            var link = new Script(t.Adapter, t.Setup.Concat(t.Requests));
            var wire = ElmVehicleData.Read(link, port);
            var review = Data(wire);
            check(link.Closes == 1 && link.Remaining == 0 && review.State == fixture.State, "Vehicle response sequence " + id);
            check(review.Data?.Values.Count == fixture.Data?.Values.Count && review.Data?.FreezeFrameDtc == fixture.Data?.FreezeFrameDtc,
                "Vehicle values decoded from synthetic bytes " + id);
        }
        var d = ElmDataLab.Run("mil-on").Result.Trace;
        var full = ElmVehicleData.Read(new Script(d.Adapter, d.Setup.Concat(d.Requests)), port);
        var stopped = full with { Adapter = none, Setup = [], Requests = [] };
        check(Data(stopped).State == none.State && Data(stopped).Data == null, "Unavailable adapter yields no vehicle snapshot");
        foreach (var trace in new[] { stopped with { Setup = full.Setup }, full with { Setup = [null!] },
            full with { Requests = [null!] }, full with { Setup = [..full.Setup,full.Setup[0]] } })
            Reject<InvalidDataException>(() => Data(trace), "Bad vehicle sequence");
        foreach (var when in new DateTimeOffset?[] { null, utc.AddDays(-1), utc.ToOffset(TimeSpan.FromHours(2)) })
        {
            var item = full.Setup[0] with { ReceivedUtc = when };
            Reject<InvalidDataException>(() => Data(full with { Setup = [item, ..full.Setup.Skip(1)] }), "Vehicle requires ordered UTC");
        }
        foreach (var id in new[] { "warm-idle", "nothing-supported", "no-page20", "extended-ok", "no-route", "low-voltage", "wrong-pid", "drop-out" })
        {
            var fixture = ElmLiveLab.Run(id).Result;
            var t = fixture.Trace;
            var link = new Script(t.Adapter, t.Setup.Concat(t.Bitmaps).Concat(t.Samples.SelectMany(x => x)));
            var trace = ElmLive.Read(link, port, t.Plan);
            var review = Live(trace);
            check(link.Closes == 1 && link.Remaining == 0 && review.State == fixture.State && review.CompleteSamples == fixture.CompleteSamples,
                "Replay live read plan " + id);
            check(review.Supported.SequenceEqual(fixture.Supported) && review.Unsupported.SequenceEqual(fixture.Unsupported),
                "PID support remains distinct " + id);
        }
        var l = ElmLiveLab.Run("extended-ok").Result.Trace;
        Script Series() => new(l.Adapter, l.Setup.Concat(l.Bitmaps).Concat(l.Samples.SelectMany(x => x)));
        var complete = ElmLive.Read(Series(), port, l.Plan);
        var first = complete.Samples[0];
        var shortRow = Live(complete with { Samples = [first[..1]] });
        check(shortRow.State == "incomplete" && shortRow.Recording == null, "A partial row cannot become a recorded frame");
        var missing = complete with { Adapter = none, Setup = [], Bitmaps = [], Samples = [] };
        check(Live(missing).State == none.State, "No live reading on adapter failure");
        var stoppedPage = complete.Bitmaps[0] with { Hex = "", ReceivedUtc = null, Outcome = "interrupted" };
        foreach (var invalid in new[] { complete with { Plan = null! },
            complete with { Setup = [complete.Setup[0] with { Hex = Hex("?>") }] },
            complete with { Samples = [[first[0] with { Hex = Hex("?>") }, first[1]]] },
            missing with { Setup = complete.Setup }, complete with { Plan = new(0, 1) },
            complete with { Bitmaps = [null!] }, complete with { Bitmaps = [complete.Bitmaps[1]] },
            complete with { Bitmaps = [stoppedPage] }, complete with { Bitmaps = [stoppedPage, complete.Bitmaps[1]], Samples = [] },
            complete with { Bitmaps = [..complete.Bitmaps,stoppedPage] }, complete with { Samples = [null!] },
            complete with { Samples = [[]] }, complete with { Samples = [[null!]] },
            complete with { Samples = [[..first, first[0]]] }, complete with { Samples = [first[..1], first] },
            complete with { Samples = [[first[0] with { ReceivedUtc = null }]] },
            complete with { Samples = [[first[0] with { ReceivedUtc = utc.AddDays(-1) }]] },
            complete with { Samples = [[first[0] with { ReceivedUtc = utc.ToOffset(TimeSpan.FromHours(-2)) }]] } })
            Reject<InvalidDataException>(() => Live(invalid), "Reject inconsistent live timing, bitmap or sample boundaries");
        for (int i = 0; i < l.Bitmaps.Length; i++)
        {
            var link = Series();
            link.FailAt = 3 + l.Setup.Length + i;
            var result = Live(ElmLive.Read(link, port, l.Plan));
            check(link.Closes == 1 && link.Sent == link.FailAt && result.State == "interrupted" && result.Recording == null,
                "Interruption on bitmap page " + i);
        }
        var failedClose = Series();
        failedClose.FailClose = true;
        check(Live(ElmLive.Read(failedClose, port, l.Plan)).State == "close-failed", "No successful live result when closing fails");
        foreach (var id in new[] { "pending-unsupported", "permanent-silent", "pending-timeout", "pending-codes", "permanent-codes", "empty", "wrong", "identity" })
        {
            var fixture = ElmFaultLab.Run(id).Result;
            var link = new Script(fixture.Trace.Adapter, fixture.Trace.Exchanges);
            var parsed = Faults(ElmFaults.Read(link, port));
            check(link.Closes == 1 && parsed.State == fixture.State && parsed.Report?.Codes.Count == fixture.Report?.Codes.Count, "Fault replay " + id);
            foreach (var mode in parsed.Additional ?? [])
                check(ElmFaults.Describe(mode).Contains(mode.Report is null ? "Keine Aussage" : "Codes") ||
                    mode.Report?.Codes.Count > 0, "Additional mode language " + id + " " + mode.Kind);
        }
        var fault = ElmFaultLab.Run("multi").Result.Trace;
        // Advancing the scripted clock during the first setup command exhausts each
        // operation's total budget without delaying the test or sending the next command.
        var lateData = new Script(d.Adapter, d.Setup) { DelayAt = 3 };
        var lateLive = new Script(l.Adapter, l.Setup) { DelayAt = 3 };
        var lateFault = new Script(fault.Adapter, fault.Exchanges) { DelayAt = 3 };
        check(Data(ElmVehicleData.Read(lateData, port)) is { State: "deadline", Data: null },
            "Expired setup cannot create vehicle data");
        check(Live(ElmLive.Read(lateLive, port, l.Plan)) is { State: "deadline", Recording: null },
            "Expired setup cannot start a measurement");
        check(Faults(ElmFaults.Read(lateFault, port)) is { State: "deadline", Report: null },
            "Expired setup cannot establish a fault list");
        check(new[] { lateData, lateLive, lateFault }.All(x => x is { Sent: 3, Closes: 1 }),
            "Every expired setup stops before another command, then closes once");
        var raw = ElmFaults.Read(new Script(fault.Adapter, fault.Exchanges), port);
        foreach (var time in new DateTimeOffset?[] { null, utc.AddDays(-1), utc.ToOffset(TimeSpan.FromHours(1)) })
            Reject<InvalidDataException>(() => Faults(raw with { Exchanges = [raw.Exchanges[0] with { ReceivedUtc = time }] }), "Fault timestamps");
        Reject<InvalidDataException>(() => Faults(raw with { Exchanges = [null!] }), "Fault null exchange");
        check(ElmVehicleData.WorkerSeconds == 300 && ElmBatteryTest.WorkerSeconds(15) == 45, "Finite process budgets");

        var b = ElmBatteryLab.Run("good").Result.Trace;
        var batteryLink = new Script(b.Adapter, b.Samples.Select(s => s.Exchange));
        var battery = ElmBatteryTest.Read(batteryLink, port, b.Seconds);
        ElmBatteryResult Battery(ElmBatteryTrace t) => ElmBatteryTest.ParseWorker(Json(t), port, t.Seconds);
        check(Battery(battery).Points.Count == b.Samples.Length && batteryLink.Closes == 1, "Fake clock drives all battery samples");
        var one = battery.Samples[0];
        foreach (var trace in new[] { battery with { Seconds = 14 }, battery with { Samples = [null!] },
            battery with { Samples = [] },
            battery with { Samples = [one with { Ms = -1 }] }, battery with { Samples = [one with { Ms = 999999 }] },
            battery with { Samples = [one with { Exchange = one.Exchange with { ReceivedUtc = utc.AddDays(-1) } }] },
            battery with { Samples = [one with { Exchange = one.Exchange with { ReceivedUtc = utc.ToOffset(TimeSpan.FromHours(1)) } }] },
            battery with { Samples = [one with { Exchange = one.Exchange with { ReceivedUtc = null } }] },
            battery with { Samples = Enumerable.Repeat(one, ElmBatteryTest.MaxSamples + 1).ToArray() },
            battery with { Adapter = none } })
            Reject<InvalidDataException>(() => Battery(trace), "Invalid battery trail");
        foreach (var e in new[] { one.Exchange with { Command = "invalid" }, one.Exchange with { Hex = "F" },
            one.Exchange with { Hex = "ZZ" }, one.Exchange with { Hex = Hex("20.1V>") } })
        {
            var sample = one with { Exchange = e };
            check(Battery(battery with { Samples = [sample] }).State == "invalid", "Malformed battery frame " + e.Hex);
            Reject<InvalidDataException>(() => Battery(battery with { Samples = [sample, one] }), "No battery samples after invalid frame");
        }
    }
}
