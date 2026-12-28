using OBDetektiv.Core;
using System.Text;

internal static class OfflineBitmapChecks
{
    internal static void Verify(Action<bool, string> check)
    {
        // Only replay recorded strings. The first page advertises PID 02 and no live values.
        var source = ElmDataLab.Run("mil-on").Result.Trace;
        static ElmExchange Answer(string request, string response) => new(request, "received",
            Convert.ToHexString(Encoding.ASCII.GetBytes(response + "\r>")), null);
        var setup = source.Setup.ToArray();
        setup[^2] = Answer("0100", "7E8 06 41 00 40 00 00 00");
        ElmDataResult Replay(params ElmExchange[] exchanges) =>
            ElmVehicleData.ReviewSimulation(source with { Setup = setup, Requests = exchanges });
        var code = Answer("0102", "7E8 04 41 02 01 28");
        var empty = Answer("0102", "7E8 04 41 02 00 00");
        var noInfo = Answer("0900", "7E8 06 49 00 00 00 00 00");
        var noTests = Answer("0600", "7E8 06 46 00 00 00 00 00");
        var noFrameCode = Replay(code, Answer("020000", "7E8 07 42 00 00 08 00 00 00"),
            Answer("020500", "7E8 04 42 05 00 6E"), noTests, noInfo);
        check(noFrameCode is { State: "ok", Data: { FreezeFrameDtc: null, FreezeFrame: [{ Value: 70 }] } },
            "A measured freeze temperature does not establish a Mode 02 DTC");
        var next = Answer("0600", "7E8 06 46 00 80 00 00 01");
        var monitor = Answer("0601", "7E8 10 0A 46 01 01 10 00 01\r7E8 21 00 02 00 08");
        var partial = Replay(empty, next, Answer("0620", "NO DATA"), monitor, noInfo);
        check(partial is { State: "ok", Data.Tests: [{ Value: 1, Min: 2, Max: 8, Passed: false }] } &&
            partial.Data.NotAnswered.Any(x => x.Contains("0620")), "Missing next page retains earlier monitor below minimum");

        // The first page offers 31 IDs. The second offers more than the remaining budget.
        var announced = Enumerable.Range(1, 31).Concat(Enumerable.Range(33, 9)).ToArray();
        var capped = Replay([empty, Answer("0600", "7E8 06 46 00 FF FF FF FF"),
            Answer("0620", "7E8 06 46 20 FF FF FF FE"),
            .. announced.Select(mid => Answer($"06{mid:X2}", "?")), noInfo]);
        check(capped is { State: "ok", Data.Tests.Count: 0 } && capped.Data.NotAnswered.Count == ElmVehicleData.MaxMonitorIds,
            "The 40 monitor limit is shared across bitmap pages");

        var continuation = new[] { "20", "40", "60", "80", "A0", "C0", "E0" }
            .Select(page => Answer("06" + page, $"7E8 06 46 {page} 00 00 00 01"));
        var lastPage = Replay([empty, Answer("0600", "7E8 06 46 00 00 00 00 01"), .. continuation, noInfo]);
        check(lastPage is { State: "ok", Data.Tests.Count: 0 }, "Last bitmap cannot wrap into a repeated query of page zero");
        foreach (var bad in new[] { "7E8 02 46 01", "7E8 10 0B 46 01 01 10 00 01\r7E8 21 00 02 00 08 00" })
            check(Replay(empty, next, Answer("0620", "?"), Answer("0601", bad)) is { State: "invalid", Data.Tests.Count: 0 },
                "Wrong monitor record length cannot produce a test");
        foreach (var cmd in new[] { "", "0a00", "010", "01000Z", "020201", "020300", "0902", "090A00" })
            check(!ElmVehicleData.Allowed(cmd), "Reject command outside fixed vehicle data plan " + cmd);
    }
}
