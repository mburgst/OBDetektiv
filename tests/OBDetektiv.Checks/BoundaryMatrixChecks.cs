using System.Text.Json;
using System.Text.Json.Nodes;
using OBDetektiv.Core;

internal static class BoundaryMatrixChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true, reason); return; }
            check(false, reason);
        }

        // Every bit position is independently known. Only the addressed bit is set.
        foreach (byte page in new byte[] { 0, 32, 64 })
        {
            for (int bit = 0; bit < 32; bit++)
            {
                byte[] map = [0x41, page, 0, 0, 0, 0];
                map[2 + bit / 8] = (byte)(128 >> (bit % 8));
                check(Enumerable.Range(page, 34).All(i => ObdMode01.Supports(page, map, (byte)i) == (i == page + 1 + bit)),
                    $"Support bitmap {page:X2} bit {bit} neither leaks nor shifts");
            }
        }
        foreach (var (page, reply) in new (byte,byte[])[] {
            (1, [0x41,1,1,2,3,4]), (0, [0x41]), (0, [0x42,0,1,2,3,4]), (32, [0x41,0,1,2,3,4]) })
            Invalid(() => ObdMode01.Supports(page, reply, 1), $"Reject wrong support envelope {page}:{Convert.ToHexString(reply)}");

        foreach (var pid in ObdMode01.Live(true))
        {
            byte[] data = pid.Bytes == 1 ? [0x41,pid.Id,0x80] : [0x41,pid.Id,0x01,0x02];
            var observation = ObdMode01.Decode(pid, data);
            check(observation is { Quality: "ok", Value: not null } && observation.Unit == pid.Unit &&
                  observation.Raw == Convert.ToHexString(data), $"Decode {pid.Key} preserves units and trace");
            data[1] ^= 1;
            check(ObdMode01.Decode(pid, data) is { Quality: "invalid-response", Value: null } &&
                ObdMode01.Decode(pid, data[..^1]).Value == null, $"Bad {pid.Key} echo or length is unknown");
        }

        var demo = Telemetry.MakeDemo(2);
        foreach (var invalid in new[] {
            demo with { Schema = "unknown" }, demo with { Vehicle = " " }, demo with { Source = "unverified" },
            demo with { Frames = null! }, demo with { Frames = [] },
            demo with { Frames = Enumerable.Repeat(demo.Frames[0], Telemetry.MaxFrames + 1).ToArray() },
            demo with { Stop = new("rpm", "timeout") } })
            Invalid(() => Telemetry.Validate(invalid), "Reject inconsistent demo metadata or frame count");

        var json = JsonNode.Parse(ReportJson.Serialize(demo))!;
        var first = json["frames"]![0]!;
        var value = first["values"]![0]!;
        foreach (var (obj, key, wrong) in new (JsonNode, string, string[])[] {
            (json,"frames",["null","0","[]","[null]","[{}]","["+string.Join(',',Enumerable.Repeat("{}",Telemetry.MaxFrames+1))+"]"]),
            (first,"capturedAt",["null","42","\"2026-02-01T10:20:30\""]),
            (first,"values",["false","[]","["+string.Join(',',Enumerable.Repeat("{}",ObdMode01.Live(true).Count+1))+"]"]),
            (value,"receivedUtc",["true","\"2026-02-01T10:20:30\"","\"bad\""]) })
        {
            var original = obj[key];
            foreach (var replacement in wrong)
            {
                obj[key] = JsonNode.Parse(replacement);
                Invalid(() => Telemetry.Parse(json.ToJsonString()), $"Reject recording field {key} {replacement[..Math.Min(16,replacement.Length)]}");
            }
            obj.AsObject().Remove(key);
            if (key != "receivedUtc") Invalid(() => Telemetry.Parse(json.ToJsonString()), "Reject absent " + key);
            obj[key] = original;
        }
        check(Telemetry.Parse(json.ToJsonString()).Frames.Count == 2, "Explicit null response time is accepted");
        Invalid(() => Telemetry.Parse(null!), "Missing JSON");
        Invalid(() => Telemetry.Parse(new string('ä', 8*1024*1024+1)), "Recording bound counts UTF-8 bytes");

        var warm = ElmLiveLab.Run("warm-idle").Result.Recording!;
        foreach (var source in new[] { ElmLive.SimulationSource, ElmLive.Source })
        {
            var recording = warm with { Source = source };
            foreach (var reason in new[] { "interrupted","deadline","timeout","incomplete","invalid","unsupported","no-data","missing","pending","rejected" })
            {
                var stopped = recording with { Stop = new("rpm", reason) };
                check(Telemetry.Parse(ReportJson.Serialize(stopped)).Stop == stopped.Stop, $"Preserve {source} stop {reason}");
            }
            foreach (var stop in new RecordingStop[] { new("rpm","complete"), new("x","deadline"), new("rpm","") })
                Invalid(() => Telemetry.Validate(recording with { Stop = stop }), $"Invalid stop {source} {stop}");
        }
        var when = DateTimeOffset.Parse("2026-02-05T11:30:00Z");
        var frame = warm.Frames[0] with { CapturedAt = when };
        var originalValues = frame.Values.ToArray();
        int measured = Array.FindIndex(originalValues, x => x.Value != null);
        TelemetryRecording WithTime(DateTimeOffset t, string source = ElmLive.Source, bool missing = false)
        {
            var values = (Measurement[])originalValues.Clone();
            var m = values[measured];
            values[measured] = m with { ReceivedUtc = t, Value = missing ? null : m.Value, Quality = missing ? "unsupported" : "ok" };
            return warm with { Source = source, Frames = [frame with { CapturedAt = when.AddSeconds(-1) }, frame with { Values = values }] };
        }
        foreach (var invalid in new[] { WithTime(when.AddTicks(1)), WithTime(when.AddSeconds(-1).AddTicks(-1)),
            WithTime(when.ToOffset(TimeSpan.FromHours(1))), WithTime(when, ElmLive.SimulationSource), WithTime(when, missing:true) })
            Invalid(() => Telemetry.Validate(invalid), "Receipt timestamp requires a measured response in the correct UTC interval");
        foreach (var time in new[] { when, when.AddSeconds(-1) })
            check(Telemetry.Parse(ReportJson.Serialize(WithTime(time))).Frames[1].Values[measured].ReceivedUtc == time,
                "Preserve exact boundary of receipt interval " + time);
        var temp = Directory.CreateTempSubdirectory("obdetektiv-branches-");
        try
        {
            var path = Path.Combine(temp.FullName, "measurements.csv");
            Telemetry.ExportCsv(WithTime(when), path);
            var csv = File.ReadAllLines(path);
            check(csv.Length == 1 + 2 * originalValues.Length && csv[1 + originalValues.Length + measured].EndsWith(when.ToString("O")),
                "Exported rows retain exact received time");
            using (var stream = File.Create(Path.Combine(temp.FullName, "oversize.json"))) stream.SetLength(16*1024*1024+1);
            Invalid(() => Telemetry.Load(Path.Combine(temp.FullName, "oversize.json")), "Oversized recording file rejected before parsing");
        }
        finally { temp.Delete(true); }

        Visits(check, Invalid);
        FreezeFrames(check);
    }

    private static void Visits(Action<bool,string> check, Action<Action,string> invalid)
    {
        var run = Guid.NewGuid();
        var example = new VisitSnapshot(Guid.NewGuid(), "abcdef1234567890abcdef1234567890", DateTimeOffset.UtcNow, VisitOrigin.Example,
            "Test", "", "", "", "", new(run, VisitFaultReading.From(ElmFaultLab.Run("multi").Result,true)!), "",
            new(run, ElmLiveLab.Run("drive-boost-low").Result.Recording!), ["P0128"],
            new(run, ElmDataLab.Run("mil-on").Result.Data!), new(run, VisitBattery.From(ElmBatteryLab.Run("weak").Result)));
        var bytes = VisitCodec.Encode(example);
        check(VisitCodec.Decode(bytes).Id == example.Id, "Initial stored visit is valid");
        invalid(() => VisitCodec.Decode(new byte[VisitCodec.MaxBytes+1]), "Limit applied before JSON processing");
        invalid(() => VisitCodec.Decode(Array.Empty<byte>()), "Empty visit payload");

        // Change just one item in a valid stored envelope. Test the load path independently of export redaction.
        void Change(string path, object? replacement)
        {
            var tree = JsonNode.Parse(bytes)!;
            var target = tree["visit"]!;
            var parts = path.Split('.');
            foreach (var key in parts[..^1])
                target = int.TryParse(key,out var i) ? target[i]! : target[key]!;
            target[parts[^1]] = JsonSerializer.SerializeToNode(replacement);
            var modified = JsonSerializer.SerializeToUtf8Bytes(tree);
            invalid(() => VisitCodec.Decode(modified), "Reject changed visit " + path);
        }

        Change("profileId",Guid.Empty.ToString("N"));
        Change("profileId",example.ProfileId!.ToUpperInvariant());
        Change("started",default(DateTimeOffset));
        foreach (var group in new[] { "battery","data","faults","recording" })
            Change(group+".acquisition",Guid.Empty);
        foreach (var (key,length) in new (string,int)[] { ("ambient",65),("conditions",241),("reason",241),("lastAttempt",1025),
            ("notes",VisitReport.MaxNotes+1),("vehicle",VisitReport.MaxVehicle+1),("faults.value.sections.0.label",129),
            ("faults.value.sections.0.note",1025),("battery.value.message",1025),("battery.value.state",65) })
            Change(key,new string('X',length));
        foreach (string code in new[] {"P123", "Z0000", "PZ000", "P4000", "P1xyz","P/000","P12ab"})
        {
            Change("scenarioCodes",new[]{code});
            Change("faults.value.sections.0.codes",new[]{code});
        }
        Change("scenarioCodes", Enumerable.Repeat("P0001",33));
        Change("faults.value.sections.0.codes", Enumerable.Repeat("P0001",256));
        Change("faults.value.sections.0.read",false);
        Change("faults.value.sections", new[] {
            new { label="stored", read=true, codes=Array.Empty<string>(), note="" },
            new { label="pending", read=false, codes=new[]{"P0128"}, note="" },
            new { label="permanent", read=false, codes=Array.Empty<string>(), note="" }
        });
        Change("faults.value.sections",Array.Empty<object>());
        Change("faults.value.source","elm-mode03-experimental");
        Change("faults.value.responder","7E9");
        Change("data.value.source",ElmVehicleData.Source);
        Change("data.value.readiness.raw","unexpected");
        Change("data.value.readiness.source","unverified");
        Change("data.value.values.0.raw","unexpected");
        Change("recording.value.frames.0.values.0.raw","unexpected");
        Change("battery.value.source",ElmBatteryTest.Source);
        Change("battery.value.points",Array.Empty<object>());
        foreach (double v in new[]{-0.1,100.1}) Change("battery.value.points.0.volts",v);
        foreach (double s in new[]{-0.1,ElmBatteryTest.MaxSeconds+6}) Change("battery.value.points.1.seconds",s);
        var empty = example with { Origin = VisitOrigin.Empty, Faults=null, Data=null, Battery=null, Recording=null, ScenarioCodes=null };
        foreach (var bad in new[] { empty with { Data=example.Data }, empty with { Battery=example.Battery },
            empty with { LastAttempt="failed" }, empty with { Origin=VisitOrigin.Import }, empty with { ScenarioCodes=["P0128"] },
            empty with { Origin=VisitOrigin.Experimental, Recording=example.Recording },
            empty with { Origin=VisitOrigin.Example, Recording=new(run,Telemetry.MakeDemo(1)), ScenarioCodes=["P0128"] } })
            invalid(() => VisitCodec.Encode(bad), "Reject mismatched observation and visit origin");
    }

    private static void FreezeFrames(Action<bool,string> check)
    {
        var sample = ElmDataLab.Run("mil-on").Result.Data!;
        var temperatures = new (double? temp, EngineTemperatureState expected)[] {
            (null,EngineTemperatureState.Unknown), (59,EngineTemperatureState.Cold), (60,EngineTemperatureState.WarmingUp),
            (80,EngineTemperatureState.Warm), (105,EngineTemperatureState.Warm), (106,EngineTemperatureState.Hot) };
        var operations = new (double? rpm, double? speed, double? load, OperatingState expected)[] {
            (null,null,null,OperatingState.Unknown),(null,0,20,OperatingState.Unknown),(0,0,0,OperatingState.Standstill),
            (800,2,20,OperatingState.Idle),(1200,3,29,OperatingState.LowLoad),(1800,40,30,OperatingState.PartLoad),
            (2500,70,70,OperatingState.HighLoad) };
        foreach (var (temp,temperature) in temperatures)
        foreach (var (rpm,speed,load,operation) in operations)
        {
            var signals = new Dictionary<string,double?> { ["coolant"]=temp, ["iat"]=temp, ["rpm"]=rpm, ["speed"]=speed, ["load"]=load,
                ["map"]=135, ["ltft1"]=9, ["stft1"]=12 };
            var values = signals.Where(pair => pair.Value.HasValue).Select(pair =>
                new DataValue("",pair.Key,pair.Key,pair.Value,"","synthetic",null,null)).ToArray();
            foreach (var code in new[] {"P0128","P0171","P0299","P0300","B1000"})
            {
                var reading=FreezeFrameStory.Read(sample with { FreezeFrameDtc=code, FreezeFrame=values })!;
                check(reading.Code==code && reading.SpeedKmh==speed && reading.Temperature==temperature &&
                    reading.Operation==operation && FreezeFrameStory.Text(reading).Contains(code),
                    $"Freeze context {code} at {temp} C, {rpm} rpm, {speed} km/h, {load}%");
            }
        }
        foreach (var code in new[] { "P0115","P0119","P0125","P0126","P0217","P2181","P0172","P0174","P0175","P2187","P2190",
            "P0234","P0238","P0045","P0049","P2563","P0308","P0316","P1001","P2000","U1234" })
        {
            var reading=FreezeFrameStory.Read(sample with { FreezeFrameDtc=code, FreezeFrame=[] })!;
            check(reading is { Temperature: EngineTemperatureState.Unknown, Operation: OperatingState.Unknown, SpeedKmh: null },
                "No operating condition inferred from code "+code);
        }
    }
}
