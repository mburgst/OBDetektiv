using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Text;
using System.Text.Json;

internal static class ElmChecks
{
    internal static void Run(Action<bool,string> check)
    {
        static ElmEvidence Review(ElmReading reading)=>ElmEvidence.Parse(JsonSerializer.SerializeToUtf8Bytes(reading,ReportJson.Options));
        void Invalid(Action action,string reason)
        {
            try{action();}catch(InvalidDataException){check(true,reason);return;}
            throw new Exception(reason);
        }
        Invalid(() => ElmFaults.DecodeCanPayload([], "7E8"), "Missing CAN frame");
        Invalid(() => ElmFaults.DecodeCanPayload(["7E8 01 43"], "7E"), "Short expected CAN identifier");
        Invalid(() => ElmFaults.DecodeCanPayload(["7E8 01 43"], "7EX"), "Non-hexadecimal expected CAN identifier");
        Invalid(() => ElmVehicleData.Decode(new("0902", "received", "", null)), "Unsupported information request");
        InterruptedChecks(check);
        foreach (var example in ElmLab.Scenarios)
        {
            var run = ElmLab.Run(example.Id);
            check(run.Passed && run.Result.Source == "simulation" && run.Result.Port == "DEMO" &&
                run.Result.IdentityUtc == null && run.Result.VoltageUtc == null, "ELM simulation: " + example.Id);
            var replay=Review(run.Result);
            check(replay is {Source:"simulation",Phases.Length:4} && replay.State==example.Expected &&
                replay.Stop==run.Result.Stop && replay.Identity==run.Result.Identity && replay.Voltage==run.Result.Voltage &&
                replay.Phases.All(x=>x.Utc==null),"Offline ELM phase replay: "+example.Id);
        }
        var low = ElmLab.Run("low").Result;
        check(low is { Identity: "ELM327 v1.3a", Voltage: 11.79m, Closed: true, Stop: true } &&
            low.IdentityHex == "454C4D3332372076312E33610D0D3E" && low.VoltageHex == "31312E3739560D3E",
            "ELM wire format preserves both replies and never rounds low voltage into acceptance");
        check(ElmLab.Run("close").Result is { Closed: false, Stop: true }, "ELM close failure prevents success");
        const string instance = @"USB\VID_E327&PID_2534\SYNTHETIC";
        const string mapped = @"\Device\USBSER000";
        var selected = ElmPort.FromWindows(instance,"usbser","COM4",[mapped])!;
        check(selected.Valid() && !ReportJson.Serialize(selected).Contains("SYNTHETIC"), "ELM discovery omits USB serial");
        check(ElmPort.FromWindows(instance+"2","usbser","COM4",[mapped]) != selected &&
              ElmPort.FromWindows(instance,"usbser","COM4",[mapped+"1"]) != selected, "ELM binding changes with device or mapping");
        check(ElmPort.FromWindows(instance,"other","COM4",[mapped]) == null &&
              ElmPort.FromWindows(instance.Replace("2534","0001"),"usbser","COM4",[mapped]) == null &&
              ElmPort.FromWindows(instance,"usbser","COM4",[]) == null &&
              ElmPort.FromWindows(instance,"usbser","COM4",[mapped,mapped]) == null &&
              ElmPort.FromWindows(instance,"usbser","COM4",[@"\Device\Serial0"]) == null,
              "ELM rejects unrelated hardware, wrong service and inconsistent Windows mappings");
        check(ElmPort.RequireSelected([selected],selected) == selected, "ELM port binding matches exactly");
        foreach (string port in new[] { "COM0", "COM04", "com4", "COM4 ", "COM1234", @"\\.\COM4", "COM4\rATI" })
            check(!(selected with {Port=port}).Valid(), "Reject noncanonical ELM serial target");
        foreach (var available in new ElmPort[][] { [], [selected with { Port="COM5" }],
                     [selected with { Binding=new string('B',64) }], [selected, selected] })
        {
            try { ElmPort.RequireSelected(available, selected); throw new Exception("Stale ELM mapping accepted"); }
            catch (InvalidOperationException) { check(true, "ELM rejects missing, stale or ambiguous mapping"); }
        }

        // All links below use an in-memory clock and fragmented bytes only.
        ElmReading Run(Fixture fixture) => Elm327.Probe(fixture, selected);
        var observed=Run(new Fixture());
        var response=ReportJson.Serialize(observed);
        check(ElmEvidence.ParseWorker(response,selected)==observed,"ELM validates the selected worker reply against its bytes and capture times");
        Invalid(()=>ElmEvidence.ParseWorker(response,selected with{Port="COM5"}),"ELM mismatched port refused");
        Invalid(()=>ElmEvidence.ParseWorker(ReportJson.Serialize(low),selected),"ELM simulation cannot become a live result");
        Invalid(()=>ElmEvidence.ParseWorker(ReportJson.Serialize(observed with{VoltageUtc=null}),selected),"ELM worker needs a timestamp on a value");
        var historical=Review(observed with{VoltageUtc=null});
        check(historical.VoltageUtc==null && historical.Source=="offline-unverified","Unknown historical time remains unknown");
        Invalid(()=>Review(observed with{Identity="ELM327 v3.0"}),"ELM identity must match the captured bytes");
        Invalid(()=>Review(observed with{Voltage=12.4m}),"Incorrect voltage rejected even inside limits");
        Invalid(()=>Review(low with{State="within-development-limits"}),"Forged ELM voltage assessment rejected");
        Invalid(()=>Review(observed with{State="voltage-timeout",Voltage=null,VoltageUtc=null}),"ELM timeout cannot contain voltage bytes");
        Invalid(()=>Review(observed with{VoltageUtc=observed.IdentityUtc!.Value.AddSeconds(-1)}),"ELM timestamps out of sequence");
        Invalid(()=>Review(observed with{IdentityUtc=observed.IdentityUtc!.Value.ToOffset(TimeSpan.FromHours(1))}),"ELM local timestamp refused");
        Invalid(()=>Review(observed with{Opened=false}),"ELM reply cannot predate opening");
        Invalid(()=>Review(observed with{InitialHex="3F3E"}),"Unclear initial input blocks reported follow-up");
        Invalid(()=>Review(observed with{VoltageHex="12Z"}),"ELM malformed hex");
        Invalid(()=>Review(observed with{InitialHex=new string('A',514)}),"ELM per-phase cap");
        Invalid(()=>Review(low with{Port="COM4"}),"ELM simulation cannot claim a real port");
        Invalid(()=>ElmEvidence.Parse(Encoding.UTF8.GetBytes(response.Insert(1,"\"stop\":true,"))),"ELM duplicate field");
        Invalid(()=>ElmEvidence.Parse(Encoding.UTF8.GetBytes(response.Insert(1,"\"extra\":true,"))),"ELM unknown field");
        Invalid(()=>ElmEvidence.Parse(Encoding.UTF8.GetBytes(response.Replace("\"baud\": 115200","\"baud\": 38400"))),"ELM altered baud");
        Invalid(()=>ElmEvidence.Parse(Encoding.UTF8.GetBytes(response.Replace("\"stop\": false","\"stop\": true"))),"ELM altered stop");
        Invalid(()=>ElmEvidence.Parse(new byte[ElmEvidence.MaxBytes+1]),"ELM bounded import");
        var incomplete=Review(observed with{State="voltage-invalid",Voltage=null,VoltageUtc=null});
        check(incomplete.Stop && incomplete.Voltage==null,"Syntactically valid bytes cannot restore a value after incomplete reception");
        var output=JsonSerializer.SerializeToNode(observed,ReportJson.Options)!;
        output["advice"]="discard-untrusted-notice";
        var summary=ElmEvidence.Parse(Encoding.UTF8.GetBytes(output.ToJsonString()));
        var visible=summary.Html()+ReportJson.Serialize(summary);
        check(summary is {Source:"offline-unverified",Voltage:12.50m,Stop:false} && summary.Phases[1].Utc==observed.IdentityUtc &&
            summary.Phases[2].Utc==observed.VoltageUtc && !visible.Contains("discard-untrusted-notice") &&
            !visible.Contains(selected.Port) && !visible.Contains(observed.IdentityHex) && !visible.Contains(observed.VoltageHex),
            "ELM summary preserves capture times without raw bytes, port or arbitrary advice");
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        try
        {
            var cleanup=observed with{Closed=false};
            ElmEvidence.SaveNew(cleanup,path);
            var single=ElmEvidence.Load(path);
            var series=SupplyReplay.Load(path);
            check(single.Stop && single.Phases[^1].Attention && series is {FirstStop:1,Origin:ElmReading.Live,Points:[{State:"close-failed",Volts:12.5m}]} &&
                series.Points[0].Utc==observed.VoltageUtc,"ELM close failure persists in stand-session supply input");
            try{ElmEvidence.SaveNew(observed,path);throw new Exception("ELM overwrite");}
            catch(IOException){check(ElmEvidence.Load(path).Stop,"ELM original file protected");}
            var stand=StandSessions.Create(Guid.NewGuid().ToString("N"),"First",null,"on","unknown","none","",series,null);
            check(StandSessions.Review(stand).A.HasStop && !ReportJson.Serialize(stand).Contains(observed.IdentityHex),
                "Stand log contains a stopped single point without ELM raw data");
        }
        finally{File.Delete(path);}
        foreach (var input in new[] { "NO DATA\r>", ">\r>", "OK", "\0>", "ATRV\r12.6V\r>", "ELM327 v1.3a\r", new string('x', 256) })
        {
            var link = new Fixture { Initial = input };
            check(Run(link) is { State:"unexpected-input", Identity:null, Voltage:null, Closed:true } &&
                  link.Commands.Count == 0, "ELM pending input blocks all sends");
        }
        foreach (var id in new[] { "ATI\r>", "OK\r>", "ELM327 v1.5\r>>", "?\r>", "ELM327 v1.3a\r12.4V\r>", "ATI\rELM327 v1.3a" })
        {
            var link = new Fixture { Id = id };
            check(Run(link).State=="identity-invalid" && link.Commands.SequenceEqual([ElmRequest.Identify]),
                "ELM requires a complete identity before voltage");
        }
        foreach (var bad in new[] { "NaNV", "12,3V", "12.5", "41V", "-12V", "12.5V\r12.6V", "11.7999V", "NO DATA", "12V\0" })
        {
            var result = Run(new Fixture { Volts = bad + "\r>" });
            check(result is { Voltage:null, State:"voltage-invalid", Identity:"ELM327 v1.3a", VoltageUtc:null, Stop:true },
                "ELM invalid voltage stays missing while identity survives");
        }
        foreach (var (volts,stop) in new[] { ("0.00",true), ("11.799",true), ("11.80",false), ("15.50",false), ("15.501",true) })
        {
            var link = new Fixture { Initial = "\r>", Volts = "ATRV\r" + volts + "V\r>" };
            var result = JsonSerializer.Deserialize<ElmReading>(ReportJson.Serialize(Run(link)),ReportJson.Options)!;
            check(result.Stop == stop && result.Voltage == decimal.Parse(volts,System.Globalization.CultureInfo.InvariantCulture)
                && result.IdentityUtc <= result.VoltageUtc && link.CloseCount == 1 &&
                link.Commands.SequenceEqual([ElmRequest.Identify,ElmRequest.ReadVoltage]), "ELM exact threshold " + volts);
        }
        var failure = new Fixture { BreakVoltage=true, BreakClose=true };
        check(Run(failure) is { State:"communication-error", Identity:not null, Voltage:null, Closed:false, Stop:true } &&
              failure.CloseCount == 1 && failure.Commands.Count == 2, "ELM handles read and cleanup failures without retry");
        check(Review(Run(new Fixture{BreakVoltage=true,BreakClose=true})) is
            {State:"communication-error",Identity:not null,Voltage:null,Closed:false,Stop:true},"ELM combined read and release failure survives replay");
    }

    private static void InterruptedChecks(Action<bool, string> check)
    {
        foreach (Exception failure in new Exception[]
            { new IOException(), new TimeoutException(), new InvalidOperationException(), new UnauthorizedAccessException() })
        {
            var battery = new Fixture { Interrupt = failure };
            var series = ElmBatteryTest.Run(battery, "DEMO", ElmBatteryTest.MinSeconds, simulation: true);
            check(series.Samples is [_, { Exchange: { Outcome: "interrupted", Hex: "", ReceivedUtc: null } }] &&
                ElmBatteryTest.ReviewSimulation(series) is { State: "interrupted", Points: [{ Volts: 12.5 }] } &&
                battery.CloseCount == 1 && battery.Commands.Count == 4,
                $"Battery read interrupted by {failure.GetType().Name} keeps only the preceding sample");

            var snapshot = new Fixture { Interrupt = failure };
            var trace = ElmVehicleData.Run(snapshot, "DEMO", simulation: true);
            check(trace.Setup is [{ Outcome: "interrupted", ReceivedUtc: null }] && trace.Requests.Length == 0 &&
                ElmVehicleData.ReviewSimulation(trace) is { State: "interrupted", Data: null } &&
                snapshot.CloseCount == 1 && snapshot.Commands.Count == 2,
                $"Snapshot interrupted by {failure.GetType().Name} stops before acquiring data");
        }
    }

    private sealed class Fixture : IElmDataLink
    {
        public string Initial { get; init; } = "";
        public string Id { get; init; } = "ATI\rELM327 v1.3a\r\r>";
        public string Volts { get; init; } = "12.50V\r>";
        public Exception? Interrupt { get; init; }
        public bool BreakVoltage { get; init; }
        public bool BreakClose { get; init; }
        public long Milliseconds { get; private set; }
        public int CloseCount { get; private set; }
        public List<ElmRequest> Commands { get; } = [];
        private Queue<byte> _queue = new();
        private long _next;
        public void Open() => _queue = new(Encoding.ASCII.GetBytes(Initial));
        public void Wait() => Milliseconds += 10;
        public void Close() { CloseCount++; if (BreakClose) throw new IOException(); }
        public int ReadAvailableByte()
        {
            if (_next > Milliseconds || !_queue.TryDequeue(out var b)) return -1;
            _next = Milliseconds + 10;
            return b;
        }
        public void Send(ElmFaultStep step) => throw Interrupt ?? new Exception("Unexpected setup");
        public void SendCommand(string command) => throw new Exception("Unexpected data request");
        public void Send(ElmRequest command)
        {
            Commands.Add(command);
            if (Commands.Count == 4 && Interrupt != null) throw Interrupt;
            if (command == ElmRequest.ReadVoltage && BreakVoltage) throw new IOException();
            _queue = new(Encoding.ASCII.GetBytes(command == ElmRequest.Identify ? Id : Volts));
        }
    }
}
