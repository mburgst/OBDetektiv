using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class OfflineTransportChecks
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (ArgumentException) { check(true, reason); return; }
            check(false, "Unexpected acceptance: " + reason);
        }

        // All time and data originate in this test. There is no worker, port or native library.
        byte[] bytes = [0, 0, 7, 0xe8, 0x41];
        check(EngineEnvelope.Extract(5, 0, 5, 5, bytes) == null &&
            EngineEnvelope.Extract(6, 1, 5, 5, bytes) == null, "Reject foreign protocol and status frames");
        foreach (var (size, extra, elapsed, id) in new (uint, uint, int, int)[] {
            (4, 4, 0, 0x7e8), (13, 13, 0, 0x7e8), (6, 6, 0, 0x7e8), (5, 4, 0, 0x7e8),
            (5, 5, 0, 0), (5, 5, 0, 0x800), (5, 5, -1, 0x7e8), (5, 5, 0, 0x7e9) })
            check(Tp20CanEnvelope.Extract(5, 0, size, extra, bytes, elapsed, id) == null, "Invalid classical CAN envelope");
        int writes = 0;
        var times = new Queue<long>([0, 99, 100]);
        byte[]? Exchange(int budget) => EngineExchange.Run(() => { writes++; return new(0, 1); },
            _ => throw new Exception("Read after deadline"), times.Dequeue,
            _ => throw new Exception("Unexpected pause"), EngineExchange.ClassifyRoute, budget);
        Reject(() => Exchange(0), "Zero exchange budget");
        Reject(() => Exchange(4001), "Excessive exchange budget");
        check(writes == 0 && Exchange(100) == null && writes == 1 && times.Count == 0,
            "Budget expires between loop condition and read with no second write");
        Reject(() => RouteCheck.Interpret(null, "simulation"), "Unknown route provenance");
        foreach (byte[] reply in new byte[][] { [], [0x41], [0x42, 0, 0, 0, 0, 0], [0x41, 1, 0, 0, 0, 0] })
        {
            check(EngineExchange.ClassifyRoute(reply) == (reply.Length == 1 ? UdsReplyKind.Positive : UdsReplyKind.Unrelated),
                "Classify response prefix separately from payload validity");
            check(RouteCheck.Interpret(reply, "offline-unverified") is { Outcome: "invalid", SupportedPids.Count: 0 },
                "Invalid reply supplies no PID bitmap");
        }

        // Invalid timeouts must fail before enumerating arguments or starting a process.
        foreach (var timeout in new[] { TimeSpan.Zero, TimeSpan.FromMinutes(2).Add(TimeSpan.FromTicks(1)) })
        {
            try
            {
                ProbeWorker.RunAsync("", [], timeout, new CancellationToken(true)).GetAwaiter().GetResult();
                check(false, "Worker accepted an invalid timeout");
            }
            catch (ArgumentOutOfRangeException e) when (e.ParamName == "timeout")
            {
                check(true, "Worker rejects timeout outside (0, 120s]");
            }
        }
        var dir = Path.Combine(root, "bad-journal");
        var key = Guid.NewGuid().ToString("N");
        Reject(() => WorkerStageJournal.Append(dir, "bad", WorkerStage.Open, StageState.Enter), "Malformed journal ID");
        Reject(() => WorkerStageJournal.Append(dir, key, (WorkerStage)999, StageState.Enter), "Unknown stage");
        Reject(() => WorkerStageJournal.Append(dir, key, WorkerStage.Open, (StageState)999), "Unknown stage state");
        check(!Directory.Exists(dir), "Bad metadata creates no journal");
        var t = DateTimeOffset.UnixEpoch;
        JournalObservation enter = new(t, "Process", "Enter"), open = new(t, "Open", "Enter"),
            end = new(t, "Process", "Completed"), close = new(t, "Close", "Enter");
        foreach (var events in new JournalObservation[][] {
            [], [null!], [open], [end], [enter, open with { Utc = t.AddSeconds(-1) }],
            [enter, enter], [enter, end, end], [enter, open, end], [enter, end],
            [enter, open, open with { State = "Completed" }, end],
            [enter, open, open with { State = "Completed" }, new(t, "Version", "Enter"),
                new(t, "Version", "Completed"), close, close with { State = "Failed" }, end],
            [enter, open, open with { State = "Completed" }, new(t, "Version", "Enter"),
                new(t, "Version", "Failed"), close, close with { State = "Completed" }, end] })
        {
            var timeline = ProbeTimeline.Read(new("test", "simulation", "Completed", [], events, false, [], ""));
            check(timeline is { Finding: "ambiguous", Phases.Length: 0 }, "Contradictory timeline has no inferred durations");
        }
        check(ProbeAssessment.ReviewReportedValues(null, 12.5, "ok").State == "api-mismatch",
            "Missing API version blocks positive voltage assessment");

        foreach (Action run in new Action[] {
            () => ElmLab.Run("unknown"), () => ElmDataLab.Run("unknown"), () => ElmLiveLab.Run("unknown"),
            () => ElmFaultLab.Run("unknown"), () => GraLab.Example("unknown"), () => GraDirectLab.Sample("01"),
            () => VehicleHistoryLab.Series("unknown"), () => VirtualEcuLab.Run("part", "unknown"),
            () => VirtualEcuLab.Run("part", "empty-faults"), () => VirtualAdapterLab.Run("unknown"),
            () => VirtualLifecycleLab.Run("unknown"), () => StandTestLab.Run("unknown") })
            Reject(run, "Unsupported simulation must not silently use a default scenario");
    }
}
