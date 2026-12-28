namespace OBDetektiv.J2534;

public sealed record AdapterLabScenario(string Id, string ExpectedOutcome);
public sealed record AdapterLabResult(string Source, string Scenario, string ExpectedOutcome,
    string Outcome, bool MatchesExpectation, int Writes, int Reads, long ElapsedMs,
    RouteTimeline Timeline, RouteEvidence? Evidence, string? Error);

// Synthetic J2534 delivery envelopes and return codes; no DLL or device is opened.
public static class VirtualAdapterLab
{
    public static IReadOnlyList<AdapterLabScenario> Scenarios { get; } = Array.AsReadOnly<AdapterLabScenario>([
        new("positive", "positive"), new("pending-positive", "positive"),
        new("foreign-positive", "positive"), new("status-positive", "positive"),
        new("negative", "negative"), new("truncated", "invalid"),
        new("silent", "no-final-response"), new("late", "no-final-response"),
        new("write-error", "write-error"), new("write-count", "write-count"),
        new("read-error", "read-error"), new("read-count", "read-count"),
        new("timeout-with-data", "read-count"), new("invalid-index", "invalid-envelope"),
        new("pending-limit", "pending-limit"), new("event-cap", "no-final-response")]);

    public static AdapterLabResult Run(string id)
    {
        var scenario = Scenarios.SingleOrDefault(x => x.Id == id) ?? throw new ArgumentException("Unbekanntes Adapter-Laborszenario.");
        long clock = 0;
        int writes = 0, reads = 0;
        var trace = new RouteRecorder(() => clock);
        DriverRead Frame(byte[] payload, uint rx = 0, byte address = 0xE8, uint? extra = null, int status = 0)
        {
            byte[] data = [0, 0, 7, address, .. payload];
            return new(status, 1, 6, rx, (uint)data.Length, extra ?? (uint)data.Length, data);
        }
        DriverRead Positive() => Frame([0x41, 0, 8, 0, 0, 1]);
        DriverRead Empty(int status = 16) => new(status, 0, 6, 0, 0, 0, []);
        DriverRead Read(uint timeout)
        {
            reads++;
            clock += id == "late" ? 801 : id == "silent" ? timeout : 1;
            return id switch
            {
                "positive" or "late" => Positive(),
                "pending-positive" => reads == 1 ? Frame([0x7F, 1, 0x78]) : Positive(),
                "foreign-positive" => reads == 1 ? Frame([0x41, 0, 8, 0, 0, 1], address: 0xE9) : reads == 2 ? Frame([0x41, 5, 80]) : Positive(),
                "status-positive" => reads == 1 ? Frame([0x41, 0, 8, 0, 0, 1], rx: 2) : Positive(),
                "negative" => Frame([0x7F, 1, 0x31]),
                "truncated" => Frame([0x41, 0]),
                "silent" => Empty(),
                "event-cap" => Frame([0x41, 5, 80]),
                "read-error" => Empty(7),
                "read-count" => Positive() with { Count = 2 },
                "timeout-with-data" => Positive() with { Status = 9 },
                "invalid-index" => Frame([0x41, 0, 8, 0, 0, 1], extra: 0),
                "pending-limit" => Frame([0x7F, 1, 0x78]),
                _ => throw new InvalidOperationException("Keine virtuelle Leseoperation erwartet.")
            };
        }
        RouteEvidence? evidence = null;
        string? error = null;
        string outcome;
        try
        {
            var payload = EngineExchange.Run(() => { writes++; return new(id == "write-error" ? 7 : 0, id == "write-count" ? 0u : 1u); },
                Read, () => clock, ms => clock += ms, EngineExchange.ClassifyRoute, 800, trace);
            // RouteEvidence has an existing offline-only provenance; outer lab result remains simulation.
            evidence = RouteCheck.Interpret(payload, "offline-unverified") with
            { CapturedAt = DateTimeOffset.UnixEpoch, Timeline = trace.Finish() };
            evidence = RouteTimelineReview.Replay(evidence);
            outcome = evidence.Outcome;
        }
        catch (ExchangeFailure ex) { outcome = ex.Reason; error = ex.Message; }
        catch (InvalidDataException ex) { outcome = "invalid-envelope"; error = ex.Message; }
        return new("simulation", id, scenario.ExpectedOutcome, outcome,
            Matches(scenario, outcome, writes, evidence),
            writes, reads, clock, trace.Finish(), evidence, error);
    }
    internal static bool Matches(AdapterLabScenario scenario, string outcome, int writes, RouteEvidence? evidence) =>
        outcome == scenario.ExpectedOutcome && writes == 1 && (evidence is null || !RouteCheck.IsPositive(evidence));

    public static IReadOnlyList<AdapterLabResult> Suite() => Scenarios.Select(s => Run(s.Id)).ToArray();
}
