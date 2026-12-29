using OBDetektiv.Core;
using OBDetektiv.J2534;
using static OBDetektiv.J2534.PassThruAbi;

// Fixed synthetic PID 00 and RPM only. No driver discovery, library, device, worker or external input.
internal static class SyntheticChannelChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var calls = new List<string>();
        string failAt = "";
        bool snapshot = false;
        byte ExpectedPid() => snapshot && calls.Contains("read") ? (byte)0x0C : (byte)0;
        int Call(string phase)
        {
            calls.Add(phase);
            return phase == failAt ? 7 : 0;
        }

        static bool Payload(Msg message, params byte[] bytes) =>
            message.ProtocolId == 6 && message.TxFlags == 0x40 && message.DataSize == bytes.Length &&
            message.Data.AsSpan(0, bytes.Length).SequenceEqual(bytes);

        var api = new StandardObd.ChannelFunctions(
            (nint name, out uint device) =>
            {
                check(name == 0, "open with no device name");
                device = 41;
                return Call("open");
            },
            device => { check(device == 41, "close original device"); return Call("close"); },
            (uint device, uint protocol, uint flags, uint baud, out uint channel) =>
            {
                check(device == 41 && protocol == 6 && flags == 0 && baud == 500000, "fixed ISO15765 channel parameters");
                channel = 42;
                return Call("connect");
            },
            channel => { check(channel == 42, "disconnect original channel"); return Call("disconnect"); },
            (uint device, uint command, nint input, out uint mv) =>
            {
                check(device == 41 && command == 3 && input == 0, "voltage checked before connection");
                mv = 12600;
                return Call("voltage");
            },
            (uint channel, uint type, ref Msg mask, ref Msg pattern, ref Msg flow, out uint id) =>
            {
                check(channel == 42 && type == 3 && Payload(mask, 255,255,255,255) &&
                    Payload(pattern, 0,0,7,0xE8) && Payload(flow, 0,0,7,0xE0), "fixed physical route filter");
                id = 43;
                return Call("filter");
            },
            (uint channel, ref Msg message, ref uint count, uint timeout) =>
            {
                check(channel == 42 && count == 1 && timeout is > 0 and <= 100, "bounded single read");
                message = ExpectedPid() == 0
                    ? Msg.Create(0,0,7,0xE8,0x41,0,0,0x10,0,0)
                    : Msg.Create(0,0,7,0xE8,0x41,0x0C,0x0C,0x80);
                message.ExtraDataIndex = failAt == "malformed" ? 0 : message.DataSize;
                return Call("read");
            },
            (uint channel, ref Msg message, ref uint count, uint timeout) =>
            {
                check(channel == 42 && count == 1 && timeout == 300 && Payload(message, 0,0,7,0xE0,1,ExpectedPid()),
                    "one bounded request matching the synthetic bitmap");
                return Call("write");
            });

        RouteEvidence Route() => (RouteEvidence)StandardObd.RunChannel(api, false, null, routeOnly: true);
        string[] phases = ["open", "voltage", "connect", "filter", "write", "read", "disconnect", "close"];
        check(RouteCheck.IsPositive(Route()) && calls.SequenceEqual(phases), "synthetic channel returns the route and closes in order");
        calls.Clear();
        failAt = "malformed";
        try { Route(); check(false, "accepted invalid response bounds"); }
        catch (InvalidDataException) { }
        check(calls.SequenceEqual(phases), "invalid response bounds close the channel and device without retry");
        for (int i = 0; i < phases.Length; i++)
        {
            failAt = phases[i];
            calls.Clear();
            try { Route(); check(false, "unexpected channel success after " + failAt); }
            catch (IOException) { }
            var expected = phases.Take(i + 1).ToList();
            if (i is >= 3 and <= 5) expected.Add("disconnect");
            if (i is > 0 and < 7) expected.Add("close");
            check(calls.SequenceEqual(expected), "stop once and release acquired handles after " + failAt);
        }

        calls.Clear();
        failAt = "";
        snapshot = true;
        var result = (TelemetryRecording)StandardObd.RunChannel(api, false, null, routeOnly: false);
        var values = result.Frames.Single().Values;
        check(calls.SequenceEqual(["open", "voltage", "connect", "filter", "write", "read", "write", "read", "disconnect", "close"]) &&
            values.Single(v => v.Id == "rpm") is { Value: 800, Quality: "ok" } &&
            values.Where(v => v.Id != "rpm").All(v => v is { Value: null, Quality: "unsupported" }),
            "one channel carries bitmap and only supported RPM while unavailable metrics stay unknown");
    }
}
