using System.Buffers.Binary;
using OBDetektiv.Core;
using OBDetektiv.J2534;
using static OBDetektiv.J2534.PassThruAbi;

// Managed delegates only. The built-in simulated conversation is the sole source of frames.
internal static class OfflineSequenceChecks
{
    internal static void Verify(Action<bool, string> check)
    {
        var sample = Gd101Tp20Lab.LongSample("19");
        var frames = sample.Frames;
        void Reject(string reason, int edit = -1, string? reply = null, int? empty = null,
            uint voltage = 12500, bool reverse = false, Tp20Frame[]? custom = null)
        {
            var script = custom ?? frames;
            int index = 0, clock = 0, closed = 0, disconnected = 0, filters = 0;
            int Write(uint channel, ref Msg msg, ref uint count, uint timeout)
            {
                var expected = script[index++];
                if (expected.Direction != "tx" || !msg.Data.AsSpan(4, (int)msg.DataSize - 4)
                        .SequenceEqual(DiagnosticHex.Parse(expected.Hex, 8))) throw new InvalidOperationException("Unexpected lab write");
                clock = reverse ? -1 : expected.ElapsedUs;
                return 0;
            }
            int Read(uint channel, ref Msg msg, ref uint count, uint timeout)
            {
                if (empty is int code) { count = 0; return code; }
                var frame = script[index];
                if (frame.Direction != "rx") throw new InvalidOperationException("Unexpected lab read");
                var bytes = DiagnosticHex.Parse(index++ == edit ? reply! : frame.Hex, 8);
                clock = frame.ElapsedUs;
                msg.ProtocolId = 5;
                msg.DataSize = msg.ExtraDataIndex = (uint)bytes.Length + 4;
                BinaryPrimitives.WriteUInt32BigEndian(msg.Data, (uint)frame.CanId);
                bytes.CopyTo(msg.Data, 4);
                return 0;
            }
            var api = new Tp20Functions(
                (IntPtr _, out uint device) => { device = 1; return 0; },
                _ => { closed++; return 0; },
                (uint _, uint _, IntPtr _, out uint value) => { value = voltage; return 0; },
                (uint _, uint _, uint _, uint _, out uint channel) => { channel = 2; return 0; },
                _ => { disconnected++; return 0; },
                (uint _, uint _, ref Msg _, ref Msg _, IntPtr _, out uint filter) => { filter = 3; filters++; return 0; },
                (_, _) => { filters--; return 0; }, Write, Read);
            var session = new Tp20CanSession(api, () => clock);
            try { session.Rehearse("19"); check(false, "Unexpected completion: " + reason); }
            catch (IOException ex)
            {
                check(ex.Message == reason && session.Closed && closed == 1 && filters == 0 &&
                    disconnected == (voltage == 12500 ? 1 : 0) &&
                    index == (custom?.Length ?? (edit >= 0 ? edit + 1 : voltage != 12500 ? 0 : 1)),
                    $"Simulated {reason} stops at first failure and releases resources ({reply}, {empty}): {ex.Message}");
            }
        }

        Reject("voltage-out-of-range", voltage: 15501);
        Reject("deadline", reverse: true);
        foreach (var rc in new[] { 0, 9, 16 }) Reject("timeout", empty: rc);
        Reject("read-0x00000007", empty: 7);
        foreach (var response in new[] { "A1 03 8A FF 41 FF", "A1 04 89 FF 41 FF", "A1 04 8A FF 42 FF" })
            Reject("timing-profile", 3, response);
        Reject("sequence-error", 6, "40 00 04 5A 9B 01 02");
        var truncated = "10 00 06 5A 9B";
        var outcome = Tp20Offline.Decode(truncated).Outcome;
        check(outcome != "assembled", "Truncated final frame cannot be a complete response");
        Reject(outcome, 6, truncated);
        Reject("disconnect-failed", frames.Length - 1, "A3");

        // Two sequence-number wraps, with an ACK at every block boundary, but no final segment.
        var unfinished = frames.Take(6).ToList();
        for (int i = 0; i < 32; i++)
        {
            bool ack = (i + 1) % 4 == 0;
            int op = (ack ? 0 : 0x20) | (i & 15);
            string body = i == 0 ? "00305A" : "41";
            unfinished.Add(new(unfinished.Count * 3000, "rx", frames[3].CanId, $"{op:X2}" + body));
            if (ack) unfinished.Add(new(unfinished.Count * 3000, "tx", frames[2].CanId, $"{0xB0 | ((i + 1) & 15):X2}"));
        }
        Reject("frame-budget", custom: unfinished.ToArray());

        Tp20Capture Alter(int i, string hex)
        {
            var changed = frames.ToArray();
            changed[i] = changed[i] with { Hex = hex };
            return sample with { Frames = changed };
        }
        foreach (var change in new[] { Alter(0, "59 C0 00 10 60 03"), Alter(0, "59 C0 00 10 60 03 01 00"),
            Alter(1, "00 D0 60 03 40 07"), Alter(1, "00 D0 60 03 40 07 01 00"),
            Alter(2, "A0 04 8A FF 0A"), Alter(4, "10 00 02 1A"), Alter(4, "10 00 02 1A 9B 00") })
            check(!Gd101Tp20.Review(change).Complete, "Wrong protocol field count cannot complete a synthetic dialogue");
        foreach (var i in new[] { frames.Length - 2, frames.Length - 1 })
        foreach (var tail in new[] { "A3", "A8 00" })
            check(Gd101Tp20.Review(Alter(i, tail)) is { State: "disconnect-failed", Disconnected: false },
                "Both participants must finish with exactly one disconnect byte");
        foreach (var first in new[] { frames[0] with { Direction = "rx" }, frames[0] with { CanId = 0x201 },
            frames[0] with { Hex = "00 C0 00 10 60 03 01" }, frames[0] with { Hex = "59 C0 00 10 60 03" } })
            check(Tp20Observation.Inspect(sample with { Frames = [first] }).State == "missing-setup",
                "Incomplete or misdirected setup carries no inferred route");
        var id = Guid.NewGuid();
        var receipt = GatewayRehearsal.Simulate(id, "ok");
        foreach (var arch in new[] { "x86", "x64", "arm64" })
        {
            var report = GatewayRehearsal.Review(ReportJson.Serialize(receipt with { Architecture = arch }), id, arch, "ok");
            check(report.Complete && !report.LiveAllowed && !(report with { Identity = null }).Complete &&
                !(report with { Identity = report.Identity! with { Dialogue = null } }).Complete,
                "Synthetic receipt requires complete identity evidence for " + arch);
        }
    }
}
