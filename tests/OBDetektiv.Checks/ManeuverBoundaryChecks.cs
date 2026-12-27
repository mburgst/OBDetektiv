using OBDetektiv.Core;

internal static class ManeuverBoundaryChecks
{
    internal static void Verify(ManeuverSection target, Action<bool, string> check)
    {
        foreach (var (ids, minimum, maximum) in new (string, double, double)[]
        {
            ("speed map baro", 0, 255), ("load egr-cmd", 0, 100), ("rpm", 0, 16383.75),
            ("coolant iat ambient oil", -40, 215), ("voltage", 0, 65.535), ("maf", 0, 655.35),
            ("rail", 0, 6553.5), ("fuel-rate", 0, 3276.75)
        })
        foreach (string id in ids.Split(' '))
        {
            bool Valid(double n) => ManeuverDiagnostics.InRange(id, n);
            check(Valid(minimum) && Valid(maximum) && !Valid(Math.BitDecrement(minimum)) &&
                !Valid(Math.BitIncrement(maximum)) && !Valid(double.NaN) && !Valid(double.PositiveInfinity),
                $"{id} includes both representable endpoints only");
        }
        foreach (string id in new[] { "egr-error", "stft1", "stft2", "ltft1", "ltft2" })
            check(ManeuverDiagnostics.InRange(id, -100) && ManeuverDiagnostics.InRange(id, Math.BitDecrement(100d)) &&
                !ManeuverDiagnostics.InRange(id, 100) && !ManeuverDiagnostics.InRange(id, -101),
                $"Signed correction {id} includes -100 but excludes +100");
        check(!ManeuverDiagnostics.InRange("unknown", 0), "No representation is inferred for an unknown metric");

        ManeuverValue Value(double mean, double? median) => new(mean, 6, 6, 0, ["ok"]) { Median = median };
        ManeuverMetric Pressure(double mean, double? median) =>
            new("map", "MAP", "kPa", Value(180, 180), Value(mean, median));
        var drop = Pressure(140, 140);
        var idleAir = new ManeuverMetric("maf", "Air", "g/s", Value(60, 60), Value(60, 60));
        foreach (var metric in new[] { drop with { Before = null }, drop with { After = null },
            drop with { Before = Value(180, null) }, Pressure(150, null), drop with { Id = "unsupported" } })
            check(ManeuverDiagnostics.Evaluate(metric, target) is { Level: FindingLevel.NotAssessable, Threshold: null },
                "No threshold without a known rule and complete medians");
        foreach (var pressure in new[] { Pressure(210, 180), Pressure(180, 210), Pressure(140, 210) })
            check(ManeuverDiagnostics.Evaluate(pressure, target) is { Level: FindingLevel.Notice, ConfirmedContextShift: false },
                "Disagreement between median and mean is never a confirmed context change");
        var valid = Value(100, 100);
        var absent = new ManeuverValue(null, 0, 6, 6, []);
        ManeuverMatch Match(ManeuverValue? left, ManeuverValue? right, bool assessed = true)
        {
            var metric = new ManeuverMetric("baro", "Umgebungsdruck", "kPa", left, right);
            return new(left == null ? null : target, right == null ? null : target,
                assessed ? ManeuverDiagnostics.Assess(target, [metric]) : [metric]);
        }
        foreach (var unpaired in new[] { Match(null, valid), Match(valid, null), Match(absent, valid), Match(valid, absent),
            Match(valid, valid, assessed: false) })
        {
            var partial = new ManeuverSignals([unpaired]);
            check(partial.Read("baro") == SignalShift.Unknown && partial.Missing.Contains("baro") &&
                !partial.Unsupported("baro"), "An absent or unassessed channel is not a confirmed unsupported channel");
        }
        var empty = new ManeuverSignals([]);
        check(empty.Read("baro") == SignalShift.Unknown, "No pressure trend from zero pairs");
        foreach (var reason in new[] { "external-missing", "invalid-response", "no-response", "unsupported" })
        {
            var gap = new ManeuverValue(null, 0, 6, 0, [reason]);
            var partial = new ManeuverSignals([Match(valid, gap), Match(valid, valid)]);
            check(partial.Read("baro") == SignalShift.Unknown && partial.Evidence.Contains(reason) &&
                partial.MissingContext.Contains("baro") && partial.Unsupported("baro") == (reason == "unsupported"),
                $"A partly missing context channel preserves {reason}");
        }
        var alone = ManeuverDiagnostics.Assess(target, [drop]).Single().Assessment;
        check(alone is { Level: FindingLevel.Abnormal } &&
            ManeuverDiagnostics.Assess(target, [idleAir, drop])[1].Assessment == alone &&
            ManeuverDiagnostics.Assess(target, [idleAir]).Single().Assessment!.Level == FindingLevel.Normal,
            "No joint interpretation without two abnormal air channels");
        foreach (DrivingMotion motion in Enum.GetValues<DrivingMotion>())
        {
            var section = target with { Motion = motion };
            double expected = motion switch
            {
                DrivingMotion.Stationary => 5,
                DrivingMotion.Accelerating or DrivingMotion.Steady => 20,
                _ => 15
            };
            check(ManeuverDiagnostics.Evaluate(drop, section).Threshold == expected,
                $"Pressure threshold for {motion} respects the motion as well as load");
            foreach (var band in new[] { OperatingState.LowLoad, OperatingState.PartLoad, OperatingState.HighLoad })
            {
                var warm = section with { LoadBand = band, Temperature = EngineTemperatureState.Warm };
                bool drive = motion is DrivingMotion.Accelerating or DrivingMotion.Steady;
                check(ManeuverSample.LowerDrive(warm) == (drive && band != OperatingState.HighLoad) &&
                    ManeuverSample.WarmLoadedDrive(warm) == (drive && band != OperatingState.LowLoad) &&
                    !ManeuverSample.WarmLoadedDrive(warm with { Temperature = EngineTemperatureState.Unknown }),
                    $"Countercheck selection for {motion} and {band}");
            }
        }
    }

    internal static void Manual(ManeuverCapturePlan plan, Action<bool, string> check)
    {
        ManeuverCaptureReview Pair(string unit, string a, string b) =>
            ManeuverCaptureReview.Manual(plan with { Unit = unit }, a, b, "Quelle");
        foreach (string unit in new[] { "bar", "kPa", "V", "g/s", "1/min", "l/h" })
            check(Pair(unit, "0", "0").Complete && !Pair(unit, "-0.1", "1").Complete &&
                !Pair(unit, "1", "-0,1").Complete, $"Unsigned pair rejects either negative value in {unit}");
        foreach (string unit in new[] { "°C", "%" })
            check(Pair(unit, " -8,5 ", "+2.2") is { Complete: true, Note: { } note } && note.Contains(unit),
                $"Signed pair preserves negative {unit}");
        foreach (var bad in new[] { "NaN", "1,2.3", "12 kPa", "1e2", "3\t", "1\n2", new string('1', 21), " " })
            check(Pair("bar", bad, "1").Note == null && Pair("bar", "1", bad).Note == null,
                "Invalid manual values cannot create a note on either side");
        check(Pair("bar", new string('1', 20), new string('2', 20)).Complete, "Twenty digits still fit both inputs");
        var context = plan with { Kind = ManeuverCaptureKind.Context };
        string full = new('X', 90);
        var exact = ManeuverCaptureReview.Manual(context, full, full, full);
        check(exact is { Complete: true, Note.Length: > 270 and <= ManeuverCheckResult.MaxNoteLength },
            "Ninety characters per field fit in the saved note");
        for (int i = 0; i < 3; i++)
        {
            string[] fields = [full, full, full];
            fields[i] += "!";
            check(!ManeuverCaptureReview.Manual(context, fields[0], fields[1], fields[2]).Complete,
                $"Overlong context field {i} is not truncated");
        }
    }
}
