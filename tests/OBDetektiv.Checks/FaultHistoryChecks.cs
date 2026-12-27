using OBDetektiv.Core;

internal static class FaultHistoryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var lab = FaultHistory.Analyze(FaultHistoryLab.Series());
        FaultCodeHistory C(string code) => lab.Codes.Single(c => c.Code == code);
        check(lab.Readings == 4 && lab.Simulated && lab.Codes.Count == 3, "Lab series: four readings, three codes, marked simulated");
        check(C("P0128").Trend == FaultTrend.Recurring && C("P0128").Level == FindingLevel.Abnormal && string.Join(" ", C("P0128").Marks) == "B – P B",
            "P0128 cleared and back is recurring; permanent outranks confirmed");
        check(C("P0171").Trend == FaultTrend.Escalated && C("P0401").Trend == FaultTrend.New && lab.Codes[0].Code == "P0128", "Pending to confirmed is escalated, new code, recurring first");
        check(lab.Findings.Any(f => f.Area == "Verlauf P0128" && f.NextStep.Contains("Thermostat")), "Finding names the fitting check");

        var t = DateTimeOffset.UtcNow;
        FaultReading R(int d, bool read, params string[] c) => new(t.AddDays(d), false, [new("confirmed", read, c)]);
        var gone = FaultHistory.Analyze([R(0, true, "P0420"), R(10, true, "P0420"), R(20, true)]);
        check(gone.Codes.Single().Trend == FaultTrend.Gone && gone.Codes.Single().Level == FindingLevel.Normal, "Code absent in last read list is gone");
        var unread = FaultHistory.Analyze([R(0, true, "P0420"), R(10, false)]);
        check(unread.Codes.Single().Level == FindingLevel.NotAssessable && unread.Codes.Single().Marks[1] == "?", "Unread list never counts as no fault");
        var stays = FaultHistory.Analyze([R(0, true, "P0420"), R(10, true, "P0420")]);
        check(stays.Codes.Single().Trend == FaultTrend.Persisting, "Code in consecutive readings stays");
        var once = FaultHistory.Analyze([R(0, true, "P0420")]);
        check(once.Codes.Single().Trend == FaultTrend.Once && once.Findings.Any(f => f.Level == FindingLevel.NotAssessable), "One reading gives no trend");
        var clean = FaultHistory.Analyze([R(0, true), R(5, true)]);
        check(clean.Codes.Count == 0 && clean.Findings.Single().Level == FindingLevel.Normal, "No codes in two readings");

        var pending = new FaultReading(t, false, [new("confirmed", true, []), new("pending", true, ["P0128"])]);
        var partial = new FaultReading(t.AddDays(1), false, [new("confirmed", true, []), new("pending", false, [])]);
        var incomplete = FaultHistory.Analyze([pending, partial]);
        check(incomplete.Codes.Single() is { Level: FindingLevel.NotAssessable, Marks: ["A", "?"] },
            "An unread pending list cannot clear a pending code");
        check(incomplete.Codes.Single().Trend == FaultTrend.Unknown && incomplete.Findings.Single().Level == FindingLevel.NotAssessable,
            "An unread list has its own trend instead of a disappearance");
        var again = pending with { CapturedUtc = t.AddDays(2) };
        check(FaultHistory.Analyze([pending, partial, again]).Codes.Single().Trend == FaultTrend.Persisting,
            "A missing reading cannot make a code recurring");
        check(FaultHistory.Analyze([partial, again]).Codes.Single().Trend == FaultTrend.Once,
            "First observation without comparable prior list does not imply a new code");
        var permanentOnly = new FaultReading(t.AddDays(3), false, [new("confirmed", true, []), new("permanent", true, ["P0128"])]);
        check(FaultHistory.Analyze([pending, permanentOnly]).Codes.Single().Trend != FaultTrend.Escalated,
            "Permanent alone is not confirmation");
        var both = permanentOnly with { Sets = [new("confirmed", true, ["P0128"]), new("permanent", true, ["P0128"])] };
        check(FaultHistory.Analyze([both, R(4, true)]).Codes.Single().Trend == FaultTrend.Unknown,
            "The strongest displayed mark does not erase the other lists");
        check(FaultHistory.Analyze([R(0, false), R(1, false)]).Findings.Single().Level == FindingLevel.NotAssessable,
            "No read lists means no negative finding");
        var timeline = VehicleTimeline.Build([], [pending, partial, again], [], []);
        check(timeline[1].Level == FindingLevel.NotAssessable && !timeline[1].Detail.Contains("nicht mehr gespeichert") &&
              !timeline[0].Detail.Contains("neu:"), "Timeline agrees with incomplete history in both directions");
        check(FaultHistory.Analyze([pending, partial with { Sets = [new("confirmed", true, []), new("pending", true, [])] }])
            .Codes.Single().Trend == FaultTrend.Gone, "Positive-empty pending list establishes absence in that list");

        static bool Invalid(Action action)
        {
            try { action(); return false; }
            catch (InvalidDataException) { return true; }
        }
        check(Invalid(() => FaultHistory.Analyze([pending, again with { Simulated = true }])), "Cannot mix a simulation into a real series");

        var dir = Path.Combine(Path.GetTempPath(), "obd-fh-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FaultHistoryStore(dir);
            bool refused = false;
            try { store.Add(FaultHistoryLab.Series()[0]); } catch (ArgumentException) { refused = true; }
            store.Add(R(0, true, "P0128")); store.Add(R(0, true, "P0128")); store.Add(R(3, true));
            File.WriteAllText(Path.Combine(dir, "zz-broken.json"), "{\"Schema\":\"x\"}");
            var (readings, skipped) = store.LoadAll();
            check(refused && readings.Count == 3 && skipped == 1 && readings[^1].Sets[0].Codes.Count == 0, "Store refuses simulations, keeps order, skips damaged files");
            var elm = ElmFaultLab.Run("multi").Result with { CapturedUtc = DateTimeOffset.UtcNow };
            check(FaultHistory.FromElm(ElmFaultLab.Run("multi").Result, false) == null, "Reading without time is not stored");
            var fr = FaultHistory.FromElm(elm, false)!;
            check(fr.Sets[0].Codes.SequenceEqual(["P0100", "P0133", "P0300", "P0420"]) && FaultHistoryStore.Parse(FaultHistoryStore.Serialize(fr)).Sets[0].Codes.Count == 4,
                "Reading from ELM result round-trips");
            check(fr.Simulated, "A simulated response keeps its origin even if given a timestamp");
            bool Rejected(FaultReading r) => Invalid(() => FaultHistoryStore.Parse(FaultHistoryStore.Serialize(r)));
            check(Rejected(pending with { Sets = [.. pending.Sets, pending.Sets[0]] }) &&
                  Rejected(pending with { Sets = [pending.Sets[0], new("pending", false, ["P0128"])] }),
                "Duplicate lists and codes on unread lists are invalid");
            check(Rejected(R(2, true, "P0000")) && Rejected(R(2, true, "P0128", "P0128")) &&
                  Rejected(R(2, true, "P0128\n")) && Rejected(R(2, true, "bad")) && Rejected(R(2, true, null!, "P0128")),
                "Reject zero, duplicate, malformed and null codes");
            var json = FaultHistoryStore.Serialize(pending);
            var mode03 = elm with { Additional = null, Report = elm.Report! with { Source = "offline-unverified" } };
            check(FaultHistory.FromElm(mode03, false) is { Simulated: false, Sets.Count: 1 } &&
                FaultHistory.FromElm(mode03, true) is { Simulated: true, Sets.Count: 1 },
                "No extra fault lists or unrequested simulation status inferred for Mode 03 alone");
            var mixed = mode03 with { Additional = [new("07", "pending", "ok", "", elm.CapturedUtc, elm.Report)] };
            check(FaultHistory.FromElm(mixed, false) is { Simulated: true, Sets.Count: 2 },
                "A simulated additional list prevents treating the combined result as real");
            check(FaultHistory.Analyze([partial, again]).Codes.Single() is
                { Trend: FaultTrend.Once, Level: FindingLevel.Notice } &&
                FaultHistory.Analyze([R(0, false), R(1, true, "P0420")]).Codes.Single() is
                { Trend: FaultTrend.Once, Level: FindingLevel.Abnormal },
                "First pending or confirmed finding after an unread list has no known onset");
            check(FaultHistoryStore.ForProfile(dir, null).Directory == dir &&
                FaultHistoryStore.ForProfile(dir, new string('a', 32)).Directory == Path.Combine(dir, new string('a', 32)),
                "Unassigned memory remains outside profile history");
            try { FaultHistoryStore.ForProfile(dir, "../other"); check(false, "Unsafe fault profile accepted"); }
            catch (ArgumentException) { check(true, "No parent segments in fault memory profiles"); }
            check(Invalid(() => FaultHistoryStore.Parse(new string('ä', FaultHistoryStore.MaxBytes / 2 + 1))) &&
                Invalid(() => FaultHistoryStore.Parse(json.Replace(FaultHistoryStore.Schema, "unknown-schema"))) &&
                Rejected(pending with { CapturedUtc = default }) && Rejected(pending with { Sets = [] }) &&
                Rejected(pending with { Sets = [..pending.Sets, ..pending.Sets] }),
                "Fault envelopes reject oversized UTF-8 data, unknown schemas, missing times and invalid list counts");
            check(Invalid(() => FaultHistoryStore.Parse(json.Replace("+00:00", ""))) &&
                  Invalid(() => FaultHistoryStore.Parse(json.Replace("\"simulated\": false,", ""))) &&
                  Invalid(() => FaultHistoryStore.Parse(json.Replace("\"simulated\": false", "\"simulated\": true, \"simulated\": false"))),
                "History needs explicit timezone and unambiguous simulation status");
            File.WriteAllText(Path.Combine(dir, "simulation.json"), FaultHistoryStore.Serialize(fr));
            File.WriteAllText(Path.Combine(dir, "large.json"), json.PadRight(FaultHistoryStore.MaxBytes + 1));
            check(store.LoadAll() is { Skipped: 3, Readings.Count: 3 }, "Store skips oversized files and misplaced simulations");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        var html = VisitReport.Render(new(DateTimeOffset.Now, "", "", null, false, null, null, FaultHistory: lab));
        check(html.Contains("Fehlercode-Verlauf") && html.Contains("SIMULATION"), "Report contains the fault history and marks simulation");
    }
}
