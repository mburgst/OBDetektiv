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
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        var html = VisitReport.Render(new(DateTimeOffset.Now, "", "", null, false, null, null, FaultHistory: lab));
        check(html.Contains("Fehlercode-Verlauf") && html.Contains("SIMULATION"), "Report contains the fault history and marks simulation");
    }
}
