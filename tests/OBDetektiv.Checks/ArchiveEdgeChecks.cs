using OBDetektiv.Core;

// All reads and writes are confined to synthetic records in a unique temporary folder.
internal static class ArchiveEdgeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var stamp = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        void Reject(Action action, string why)
        {
            try { action(); }
            catch (InvalidDataException) { check(true, why); return; }
            check(false, why);
        }

        var sample = ElmDataLab.Run("mil-on").Result.Data!;
        var ready = sample.Readiness!;
        var rawValue = sample.Values[0];
        var test = new MonitorTest("01", "Synthetic", "05", 1, 0, 0, 10, true);
        foreach (var changed in new[] {
            sample with { Source = "other" }, sample with { Values = [null!] }, sample with { Tests = [null!] },
            sample with { FreezeFrame = [null!] }, sample with { Readiness = ready with { Monitors = [null!] } },
            sample with { CalibrationIds = [null!] }, sample with { Cvns = [null!] }, sample with { NotAnswered = [null!] },
            sample with { Values = Enumerable.Repeat(rawValue, 301).ToArray() },
            sample with { Tests = Enumerable.Repeat(test, 401).ToArray() },
            sample with { FreezeFrame = Enumerable.Repeat(rawValue, 301).ToArray() } })
            Reject(() => VehicleDataFile.Parse(VehicleDataFile.Serialize(changed)), "Snapshot rejects invalid array, source or count");
        var max = sample with { Values = Enumerable.Repeat(rawValue, 300).ToArray(), Tests = Enumerable.Repeat(test, 400).ToArray(),
            FreezeFrame = Enumerable.Repeat(rawValue, 300).ToArray() };
        var accepted = VehicleDataFile.Parse(VehicleDataFile.Serialize(max));
        check(accepted is { Values.Count: 300, Tests.Count: 400, FreezeFrame.Count: 300 }, "Snapshot accepts exact collection limits");
        foreach (var json in new[] { "null", "{", new string(' ', VehicleDataFile.MaxBytes + 1), VehicleDataFile.Serialize(sample).Replace(VehicleDataFile.Schema, "old") })
            Reject(() => VehicleDataFile.Parse(json), "Reject incompatible, malformed or oversized snapshot");
        var recorded = sample with { Source = ElmVehicleData.Source, CapturedUtc = stamp };
        foreach (var (before, after) in new (DateTimeOffset?, DateTimeOffset?)[] {
            (null, null), (stamp, null), (null, stamp), (stamp, stamp), (stamp, stamp.AddDays(-1)) })
            check(VehicleDataFile.Compare(recorded with { CapturedUtc = before }, recorded with { CapturedUtc = after })
                is [{ Area: "Reihenfolge", Level: FindingLevel.NotAssessable }], "Uncertain order is not a comparison");
        check(VehicleDataFile.Compare(recorded, recorded with { CapturedUtc = stamp.AddSeconds(1) }).Count > 1, "Separate times allow comparison");
        var missing = sample with { Readiness = null, Values = [], FreezeFrameDtc = null, Tests = [], FreezeFrame = [] };
        foreach (var (a,b) in new[] { (sample,missing), (missing,sample) })
        {
            var diff = VehicleDataFile.Compare(a,b);
            check(diff is [{ Area: "Freeze Frame" }], "Only a known trigger change is shown across a missing snapshot");
        }
        foreach (var was in new[] { false, true })
        foreach (var now in new[] { false, true })
        foreach (var count in new[] { 0, 2 })
        {
            var a = sample with { Readiness = ready with { MilRequested = was, ReportedDtcCount = 0 } };
            var b = sample with { Readiness = ready with { MilRequested = now, ReportedDtcCount = count } };
            var lamp = VehicleDataFile.Compare(a,b).Single(x => x.Area == "Motorkontrollleuchte");
            check(lamp.Observation.Contains("Unverändert") == (now == was && count == 0) &&
                (lamp.Level == FindingLevel.Abnormal) == now, $"Lamp comparison {was}/{now}/{count}");
            var reading = VehicleDataAnalysis.Analyze(b).Single(x => x.Area == lamp.Area);
            check(reading.Level == (now ? FindingLevel.Abnormal : count == 0 ? FindingLevel.Normal : FindingLevel.Notice), "MIL and stored count are independent");
        }
        foreach (bool? before in new bool?[] { null,true,false })
        foreach (bool? after in new bool?[] { null,true,false })
        {
            VehicleDataSnapshot Reading(bool? passed) => sample with { Tests = [test with { Passed = passed, Value = passed == false ? 12 : 1 }] };
            var result = VehicleDataFile.Compare(Reading(before),Reading(after)).SingleOrDefault(x => x.Area == "Bordprüfungen");
            check(before == null || after == null ? result == null : result?.Level == (after.Value ? FindingLevel.Normal : FindingLevel.Abnormal),
                $"Comparable self tests {before}/{after}");
        }
        check(VehicleDataAnalysis.Analyze(sample with { Tests = [test with { Passed = null, Value = 2 }] })
            .Single(f => f.Area.StartsWith("Bordprüfungen")).Level == FindingLevel.Notice, "Counter is not a failed monitor");

        LiveFinding? Analyze(string area, params (string Key, double Value)[] values) =>
            VehicleDataAnalysis.Analyze(missing with { Values = values.Select(x => rawValue with { Key = x.Key, Value = x.Value }).ToArray() })
                .SingleOrDefault(f => f.Area == area);
        foreach (var (baro, rpm, map, level) in new[] {
            (69,0,69,FindingLevel.Abnormal), (107,0,107,FindingLevel.Abnormal), (70,0,64,FindingLevel.Normal),
            (106,0,113,FindingLevel.Notice), (98,1,112,FindingLevel.Normal), (98,0,91,FindingLevel.Notice) })
            check(Analyze("Luftdruck", ("baro",baro), ("rpm",rpm), ("map",map))?.Level == level, $"Pressure thresholds {baro}/{rpm}/{map}");
        foreach (var (value,level) in new[] { (10,FindingLevel.Normal), (11,FindingLevel.Notice), (20,FindingLevel.Notice), (21,FindingLevel.Abnormal) })
        foreach (int sign in new[] { -1, 1 })
            check(Analyze("Gemischkorrektur", ("ltft2",value*sign), ("ltft1",3))?.Level == level, $"Trim boundaries {sign*value}");
        check(Analyze("AGR", ("rpm",500), ("egr-error",40)) == null && Analyze("AGR", ("egr-error",40)) == null, "No EGR judgement without operating speed");
        check(Analyze("AGR", ("rpm",501), ("egr-error",25))?.Level == FindingLevel.Normal &&
            Analyze("AGR", ("rpm",501), ("egr-error",-26))?.Level == FindingLevel.Notice, "EGR boundary is strict");

        var first = new BatteryRecord(stamp,12.1,10.6,13.1,10);
        static string Records(params BatteryRecord[] rows) => ReportJson.Serialize(new { schema = BatteryHistory.Schema, records = rows });
        foreach (var bad in new[] { first with { Rest = 4.99 }, first with { Rest = 20.01 }, first with { CrankMin = 2.99 },
            first with { CrankMin = 20.01 }, first with { Charge = 4.99 }, first with { Charge = 20.01 },
            first with { AmbientC = -51 }, first with { AmbientC = 61 }, null! })
            Reject(() => BatteryHistory.Parse(Records(bad)), "Battery import rejects impossible value");
        foreach (var bad in new[] { "{", "null", Records(Enumerable.Repeat(first,501).ToArray()), Records(first).Replace(BatteryHistory.Schema, "bad") })
            Reject(() => BatteryHistory.Parse(bad), "Invalid battery history");
        var limits = BatteryHistory.Parse(Records(first with { Rest = 5, CrankMin = 3, Charge = 5, AmbientC = -50 },
            first with { Rest = 20, CrankMin = 20, Charge = 20, AmbientC = 60 }));
        check(limits.Count == 2, "Battery sample limits are inclusive");
        foreach (var prior in new double?[] { null, 4.9, 5 })
        foreach (var current in new double?[] { null, 4.9, 5 })
        foreach (var last in new[] { 10.1, 10.15, 10.2 })
        {
            var rows = new[] { first with { AmbientC = prior }, first with { CapturedUtc = stamp.AddDays(1), AmbientC = current, CrankMin = last } };
            var findings = BatteryHistory.Analyze(rows.Reverse().ToArray());
            var crank = findings.Single(x => x.Area.StartsWith("Startspannung"));
            check((crank.Level == FindingLevel.Notice) == (last == 10.1) &&
                crank.Meaning.Contains("Kälte") == (last == 10.1 && current < 5 && !(prior < 5)), "Ambient and crank evidence " + (prior,current,last));
            check(findings.Count(x => x.Level == FindingLevel.Notice && x.Area.StartsWith("Lade")) == 2, "Repeated low rest and charging values");
        }
        var codes = new[] { "P0128" };
        FaultReading ReadingAt(int day, string state) => new(stamp.AddDays(day),true,
            [new("confirmed",true,state == "confirmed" ? codes : []),
             new("pending",state != "missing",state == "pending" ? codes : []),
             new("permanent",true,state == "permanent" ? codes : [])]);
        var read = ReadingAt(0,"confirmed");
        foreach (var invalid in new[] { read with { CapturedUtc = default }, read with { Sets = [] }, read with { Sets = [null!] },
            read with { Sets = [..read.Sets,read.Sets[0]] }, read with { Sets = [new("other",true,[])] },
            read with { Sets = [new("confirmed",false,[])] }, read with { Sets = [new("pending",true,[])] },
            read with { Sets = [new("confirmed",true,Enumerable.Repeat("P0128",256).ToArray())] } })
            Reject(() => FaultHistoryStore.Parse(FaultHistoryStore.Serialize(invalid)), "Fault archive rejects missing, duplicate or unbounded sets");
        check(FaultHistory.Analyze([]).Findings.Single().Level == FindingLevel.NotAssessable &&
            FaultHistory.CardText(null,"P0128") == "", "Empty fault history is unknown");
        foreach (var (series,trend) in new (string[],FaultTrend)[] {
            (["pending"],FaultTrend.Once), (["permanent"],FaultTrend.Once), (["missing","pending"],FaultTrend.Once),
            (["pending","missing"],FaultTrend.Unknown), (["pending","confirmed"],FaultTrend.Escalated),
            (["pending","pending"],FaultTrend.Persisting), (["permanent","permanent"],FaultTrend.Persisting),
            (["empty","pending"],FaultTrend.New), (["empty","permanent"],FaultTrend.New), (["permanent","empty"],FaultTrend.Gone),
            (["confirmed","empty","confirmed"],FaultTrend.Recurring) })
        {
            var history = FaultHistory.Analyze(series.Select((v,i) => ReadingAt(i,v)).ToArray());
            check(history.Codes.Single().Trend == trend, "History trend " + string.Join("/",series));
            check((FaultHistory.CardText(history,"P0128").Length == 0) == (trend is FaultTrend.Once or FaultTrend.Unknown or FaultTrend.Gone)
                && FaultHistory.CardText(history,"P0401") == "", "Only applicable trends appear on a fault card");
            check(FaultHistory.SectionHtml(history).Contains("P0128"), "History HTML includes known evidence");
        }
        var noCodes = FaultHistory.Analyze([ReadingAt(0,"missing"),ReadingAt(1,"empty")]);
        check(!FaultHistory.SectionHtml(noCodes).Contains("P0128") && noCodes.Codes.Count == 0, "Unread group does not create codes");

        var temp = Directory.CreateTempSubdirectory("obdetektiv-archive-");
        try
        {
            var path = Path.Combine(temp.FullName,"broken.json");
            File.WriteAllBytes(path,[0xC3,0x28]);
            Reject(() => VehicleDataFile.Load(path), "Vehicle data requires UTF-8");
            Reject(() => DeclarativeWorkflow.Load(path), "Workflow requires UTF-8");
            foreach (var payload in new[] { "{}", "{" })
            {
                File.WriteAllText(path,payload);
                Reject(() => ReferenceDrive.Load(path), "Malformed reference JSON");
            }
        }
        finally { temp.Delete(true); }
    }
}
