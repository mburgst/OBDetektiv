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
        var unassessed = new ManeuverSignals([Match(valid, valid, assessed: false)]);
        check(!unassessed.MissingContext.Any(), "An absent assessment cannot assert a missing ambient channel");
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

    internal static void Pairs(ManeuverSection target, Action<bool, string> check)
    {
        ManeuverCheckSuggestion Evaluate(string metric, string cause, bool higher, double first, double second,
            double? baseline = 100, bool conflict = false, bool stationary = false)
        {
            var section = stationary ? target with { Motion = DrivingMotion.Stationary } : target;
            var pair = new ManeuverPairCheck(metric, section, higher, conflict, baseline);
            var plan = new ManeuverCapturePlan(cause, ManeuverCaptureKind.Pair, "Demo", "", [],
                "Referenz", "Vergleich", ObdMode01.Find(metric)!.Unit);
            var result = pair.Evaluate(plan, first, second);
            check(result.Source == "manual-unverified" && result.CauseId == cause && result.Evidence.Length > 0,
                $"Evidence stays manual for {metric} and {cause}");
            return result;
        }

        foreach (bool higher in new[] { false, true })
        {
            double sign = higher ? 1 : -1;
            var shifted = 100 + 5 * sign;
            check(Evaluate("map", "pressure-reference", higher, shifted, shifted).Outcome == CheckOutcome.Supports &&
                Evaluate("map", "pressure-reference", higher, 100 + sign * 11, 100).Outcome == CheckOutcome.Contradicts &&
                Evaluate("map", "pressure-reference", higher, shifted, 100).Outcome == CheckOutcome.Inconclusive &&
                Evaluate("map", "pressure-reference", higher, shifted, shifted, baseline: null).Outcome == CheckOutcome.Inconclusive,
                $"Ambient pressure must move in the original direction at the inclusive threshold (higher = {higher})");
            check(Evaluate("map", "measurement", higher, 100 + sign * 11, 100).Outcome == CheckOutcome.Supports &&
                Evaluate("map", "measurement", higher, 100 - sign * 11, 100).Outcome == CheckOutcome.Inconclusive &&
                Evaluate("map", "measurement", higher, 100 + sign * 5, 100).Outcome == CheckOutcome.Contradicts,
                $"Pressure offset is directional and independent of ambient trend (higher = {higher})");
        }
        check(Evaluate("map", "pressure-reference", true, 120, 105).Outcome == CheckOutcome.Inconclusive &&
            Evaluate("map", "measurement", true, 256, 100).Reason.Contains("Vergleichsbereich") &&
            Evaluate("map", "measurement", false, 80, 100, conflict: true).Reason.Contains("widersprechen"),
            "Conflicting or out-of-range evidence cannot establish a pressure explanation");
        check(Evaluate("voltage", "supply", true, 14, 14).Outcome == CheckOutcome.Inconclusive &&
            Evaluate("voltage", "supply", true, 14, 13).Outcome == CheckOutcome.Inconclusive &&
            Evaluate("voltage", "supply", false, 13, 14).Outcome == CheckOutcome.Supports,
            "Only a drop toward the controller supports a supply path issue");
        check(Evaluate("stft1", "measurement", true, 10, 0).Evidence.Contains("Prozentpunkte") &&
            Evaluate("maf", "measurement", false, 1, 10, stationary: true).Reason.Contains("Vergleichsschwelle"),
            "Percent differences are points and idle-off readings do not acquire a driving threshold");
    }

    internal static void PressureReference(RecurringManeuverFinding finding, Action<bool, string> check)
    {
        var hit = finding.Hits[0];
        var sample = hit.Sample!;
        var baro = sample.Match.Metrics.Single(m => m.Id == "baro");
        ManeuverCaptureReview Review(IReadOnlyList<PressureCheck> stops, params ManeuverMetric[] metrics)
        {
            var changed = sample with { EngineOff = stops, Match = sample.Match with { Metrics = metrics } };
            var input = finding with { Hits = [hit with { Sample = changed }, .. finding.Hits.Skip(1)] };
            var plan = ManeuverCapturePlan.For(input, "pressure-reference", new HashSet<string>(), true)!;
            return ManeuverCaptureReview.Manual(plan, "85", "85", "Separate pressure pair");
        }

        var valid = sample.EngineOff.Single();
        check(Review([valid], baro).Suggestion?.Outcome == CheckOutcome.Supports,
            "One close reference pair with a known ambient median allows a directional comparison");
        foreach (var review in new[]
        {
            Review([], baro), Review([valid, valid], baro), Review([valid with { Reference = null }], baro),
            Review([valid with { Reference = new(-11, -11) }], baro), Review([valid]),
            Review([valid], baro with { Before = null }), Review([valid], baro with { Before = baro.Before! with { Median = null } })
        })
            check(review is { Complete: true, Suggestion.Outcome: CheckOutcome.Inconclusive } &&
                review.Suggestion.Reason.Contains("ersten Aufnahme"),
                "No ambient reference from ambiguous stops, divergent pairs or missing barometer history");
    }

    internal static void Counterchecks(RecurringManeuverFinding rail, Action<bool, string> check)
    {
        foreach (var (id, word) in new[]
        {
            ("air-path", "Last"), ("air-control", "AGR"), ("egr-control", "Luftmasse"),
            ("fuel-demand", "Leerlauf"), ("pressure-reference", "Umgebungsdruck"),
            ("boost-control", "Druckbezug"), ("rail-control", "Raildruck"), ("supply", "Batterie"),
            ("charge", "Ruhezeit"), ("idle", "Klimabetrieb"), ("cooling", "Kaltstarts"),
            ("stand-time", "Standzeit"), ("thermal", "Standzeit"), ("mixture", "Bank"),
            ("reference", "Aufnahme"), ("conditions", "Einflussgröße"), ("measurement", "unabhängigen")
        })
            check(ManeuverCountercheck.StepFor(id, "Signal").Contains(word),
                $"An independent countercheck for {id} identifies the relevant control ({word})");

        var original = rail.Hypotheses.Single(h => h.Id == "rail-control");
        ManeuverCountercheck? Review(CauseSupport initial, CheckOutcome decision, bool mixed = false)
        {
            var hypothesis = new ManeuverHypothesis(original.Id, initial, original.Title, original.Reason,
                original.NextCheck, original.Interpretation);
            var answered = hypothesis.WithResult(new(decision, "private", DateTimeOffset.UnixEpoch));
            var finding = rail with { Hypotheses = [answered], Notices = mixed ? 1 : 0 };
            return ManeuverCountercheck.For(finding).SingleOrDefault();
        }

        check(Review(CauseSupport.Corroborated, CheckOutcome.Contradicts)?.Trigger == CountercheckTrigger.Conflict &&
            Review(CauseSupport.Weakened, CheckOutcome.Supports)?.Trigger == CountercheckTrigger.Conflict,
            "An indeterminate rail test retains contradictory supporting and weakening measurements");
        check(Review(CauseSupport.Weakened, CheckOutcome.Contradicts) == null &&
            Review(CauseSupport.Corroborated, CheckOutcome.Supports) == null,
            "A consistent single decision cannot invent a competing explanation");
        check(Review(CauseSupport.Open, CheckOutcome.Inconclusive, true) is
            { Trigger: CountercheckTrigger.MixedEvidence } mixed && mixed.Reason.Contains("nicht einheitlich") &&
            Review(CauseSupport.Weakened, CheckOutcome.Supports, true)?.Trigger == CountercheckTrigger.Conflict,
            "Mixed readings take precedence over a generic gap but remain secondary to a direct conflict");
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
        var detached = System.Text.Json.JsonSerializer.Deserialize<ManeuverCapturePlan>(
            ReportJson.Serialize(plan), ReportJson.Options)!;
        check(ManeuverCaptureReview.Manual(detached, "600", "590", "Externe Messung") is
            { Complete: true, Suggestion: { Outcome: CheckOutcome.Inconclusive, Source: "manual-unverified" } },
            "A reloaded public plan cannot recreate internal comparison evidence");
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
