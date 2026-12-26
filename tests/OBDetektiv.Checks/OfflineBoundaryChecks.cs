using OBDetektiv.Core;

internal static class OfflineBoundaryChecks
{
    internal static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        foreach (var (time, value, expected) in new (string, string, string?)[] {
            ("0.1", "800", "."), ("0,1", "800", ","), ("0.1", "800,5", null),
            ("0,1", "800.5", null), ("2026-01-02T10:00:00.500Z", "800,5", ",") })
        {
            var csv = $"seconds;Engine RPM (rpm)\n{time};{value}\n";
            var suggestion = CsvAutoMapping.Suggest(csv);
            check(suggestion.DecimalSeparator == expected, $"CSV time and value separators {time}/{value}");
        }

        // Synthetic responses are never eligible as worker evidence. No processes or ports opened.
        var port = new ElmPort("COM999", new string('A', 64));
        var plan = new ElmLivePlan(10, 2);
        foreach (var (name, parse, max) in new (string, Action<string>, int)[] {
            ("faults", s => ElmFaults.ParseWorker(s, port), 65536),
            ("vehicle", s => ElmVehicleData.ParseWorker(s, port), 600000),
            ("live", s => ElmLive.ParseWorker(s, port, plan), 1500000),
            ("battery", s => ElmBatteryTest.ParseWorker(s, port, 30), 400000) })
        {
            foreach (var bad in new[] { "{}", "null", "{", "{\"adapter\":{},\"adapter\":{}}", new string(' ', max + 1) })
                reject(() => parse(bad), $"Reject {name} envelope of length {bad.Length}");
        }
        var adapter = ElmLab.Run(ElmLab.Scenarios[0].Id).Result;
        reject(() => ElmBatteryTest.ParseWorker(ReportJson.Serialize(new { adapter, seconds = 15, samples = Array.Empty<int>() }), port, 30),
            "Battery request duration cannot be changed in response");
        reject(() => ElmBatteryTest.ParseWorker(ReportJson.Serialize(new { adapter, seconds = 30, samples = Array.Empty<int>() }), port, 30),
            "No synthetic battery evidence from a worker");
        reject(() => ElmVehicleData.ParseWorker(ReportJson.Serialize(new { adapter, setup = Array.Empty<int>(), requests = Array.Empty<int>() }), port),
            "No synthetic vehicle evidence from a worker");
        reject(() => ElmFaults.ParseWorker(ReportJson.Serialize(new { adapter, exchanges = Array.Empty<int>() }), port),
            "No synthetic fault evidence from a worker");

        foreach (var test in GraCycleLab.Cases)
        {
            var pair = GraCycleLab.Run(test.Id);
            var next = NextInvestigation.FromCycles(pair);
            check(next.Revision == pair.A.Revision + "/" + pair.B.Revision && next.Summary.StartsWith("SIMULATION")
                && next.Next.Length > 0 && (pair.Plan.SupplyStops.Length == 0 ||
                    next.Quality == null && next.Alternatives.Count == 0), "Bound question " + test.Id);
        }

        static BatteryPoint[] Points(double rest, double min, double after) => Enumerable.Range(0, 20)
            .Select(i => new BatteryPoint(i, i < 4 ? rest : i == 4 ? min : after)).ToArray();
        var good = Points(12.6, 10.1, 14.0);
        foreach (var series in new BatteryPoint[][] {
            [], good[..9], good[3..], [new(-1, 12), ..good], [..good, new(1, 12)],
            [..good, new(double.NaN, 12)], [..good, new(25, double.PositiveInfinity)] })
            check(ElmBatteryTest.Measure(series) is null && ElmBatteryTest.Analyze(series).Single().Level == FindingLevel.NotAssessable,
                "No battery classification for missing baseline, invalid sample or time reversal");
        foreach (var (volts, expected) in new[] {
            (11.99, FindingLevel.Abnormal), (12.0, FindingLevel.Notice), (12.39, FindingLevel.Notice), (12.4, FindingLevel.Normal) })
            check(ElmBatteryTest.Analyze(Points(volts, 10, 14))[0].Level == expected, $"Rest threshold {volts}");
        foreach (var (volts, expected) in new[] {
            (9.59, FindingLevel.Abnormal), (9.6, FindingLevel.Notice), (9.99, FindingLevel.Notice), (10.0, FindingLevel.Normal),
            (11.61, FindingLevel.NotAssessable) })
            check(ElmBatteryTest.Analyze(Points(12.6, volts, 14))[1].Level == expected, $"Start threshold {volts}");
        foreach (var (volts, expected) in new[] {
            (13.19, FindingLevel.Abnormal), (13.2, FindingLevel.Normal), (14.9, FindingLevel.Normal), (14.91, FindingLevel.Abnormal) })
            check(ElmBatteryTest.Analyze(Points(12.6, 10, volts))[2].Level == expected, $"Charging threshold {volts}");
        check(ElmBatteryTest.Analyze(good[..10])[2].Level == FindingLevel.NotAssessable, "Insufficient post-start evidence");

        foreach (var (id, bytes, expected) in new (byte, byte[], double)[] {
            (0x0A, [255], 765), (0x0E, [1], -63.5), (0x22, [1, 0], 20.224),
            (0x3C, [0, 0], -40), (0x3E, [1, 144], 0), (0x43, [0, 255], 100),
            (0x44, [128, 0], 1), (0x5E, [0, 41], 2.05), (0x61, [0], -125), (0x62, [255], 130),
            (0xA6, [255, 255, 255, 255], 429496729.5) })
        {
            var pid = ObdCatalog.Find(id)!;
            check(!pid.Raw && pid.Bytes == bytes.Length && Math.Abs(pid.Formula!(bytes) - expected) < 1e-8, "Decode " + pid.Key);
        }
        foreach (var pid in ObdCatalog.Pids)
        {
            check(ObdCatalog.Find(pid.Id) == pid && pid.Key.Length > 0 && pid.Hex.Length == 2, "Catalog key " + pid.Hex);
            if (pid.Formula == null) continue;
            foreach (var fill in new byte[] { 0, 127, 255 })
                check(double.IsFinite(pid.Formula(Enumerable.Repeat(fill, pid.Bytes).ToArray())), "Finite " + pid.Key + " " + fill);
        }
        foreach (byte pid in new byte[] { 0x7A, 0x7B, 0x7C })
            check(ObdCatalog.Find(pid) is { Raw: true, Formula: null, Unit: "" }, "No unverified DPF unit " + pid);
        for (int code = 0; code <= 255; code++)
        {
            var mid = (byte)code;
            var monitor = ObdCatalog.MonitorName(mid);
            var standard = ObdCatalog.ObdStandard(code);
            var fuel = ObdCatalog.FuelType(code);
            if (string.IsNullOrEmpty(monitor) || monitor.Contains("Verbrennungsaussetzer") != ObdCatalog.IsMisfire(mid)
                || standard.StartsWith("Kennung") != (code is not (>= 1 and <= 10 or 13 or 17))
                || fuel.StartsWith("Kennung") != (code is not (>= 1 and <= 6 or 8 or 9 or 17 or 19 or 20)))
                throw new InvalidDataException($"Ambiguous catalog entry {code:X2}");
        }
        check(ObdCatalog.MonitorName(0x10).EndsWith("Bank 4 Sonde 4") && ObdCatalog.MonitorName(0xFF) == "Bordprüfung FF",
            "All 256 monitor, standard and fuel identifiers distinguish known and unknown");
    }
}
