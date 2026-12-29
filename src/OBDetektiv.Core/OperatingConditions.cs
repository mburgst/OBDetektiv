using System.Globalization;

namespace OBDetektiv.Core;

// Coarse, explicit matching windows for offline comparisons. No manufacturer tolerances.
public sealed record ConditionBand(string Key, double Minimum, double Maximum, string Unit)
{
    internal bool Includes(TelemetryFrame frame) =>
        ObservationCoverage.Value(frame, Key) is { } value && value >= Minimum && value <= Maximum;

    public override string ToString() => string.Create(CultureInfo.GetCultureInfo("de-DE"),
        $"{ObdMode01.Find(Key)?.Label} {Minimum:0.#}–{Maximum:0.#} {Unit}");
}

public sealed record ConditionCoverage(string State, ConditionBand[] Conditions, int MatchingFrames,
    int UnknownFrames, int LongestRun, double LongestSpanSeconds, string Note)
{
    public string Summary => $"{Note} · {string.Join(", ", Conditions.Select(c => c.ToString()))} · " +
        $"{MatchingFrames} passende Rahmen, {UnknownFrames} unbekannt, längste Folge {LongestRun} Rahmen. {State switch
        {
            "covered" => "Unter diesen Bedingungen beobachtbar.",
            "not-covered" => "Keine ausreichende vergleichbare Gelegenheit. Befund offen.",
            _ => "Zuordnung oder Bedingungen offen."
        }}";
}

public static class OperatingConditions
{
    internal static EngineTemperatureState Temperature(double? coolant) => coolant switch
    {
        null => EngineTemperatureState.Unknown,
        < 60 => EngineTemperatureState.Cold,
        < 80 => EngineTemperatureState.WarmingUp,
        <= 105 => EngineTemperatureState.Warm,
        _ => EngineTemperatureState.Hot
    };

    internal static OperatingState LoadBand(double load) => load switch
    {
        < 30 => OperatingState.LowLoad,
        < 70 => OperatingState.PartLoad,
        _ => OperatingState.HighLoad
    };

    internal static ConditionCoverage Assess(IReadOnlyList<TelemetryFrame> frames, ConditionBand[] bands,
        double earliest, int minimumFrames, double minimumSpan, double maxGap, string note,
        EventCondition[]? context = null)
    {
        context ??= [];
        if (bands.Length == 0 && context.Length == 0) return new("unknown", [], 0, 0, 0, 0, note);
        var required = bands.Select(b => b.Key).Concat(context.Select(c => c.Metric)).Distinct().ToArray();
        if (context.Length > 0) note += " · " + string.Join(", ", context.Select(c => $"{c.Metric} {c.Operator} {c.Threshold} {c.Unit}"));
        int matching = 0, unknown = 0, longest = 0, run = 0;
        double span = 0;
        bool covered = false;
        DateTimeOffset first = default, previous = default;
        foreach (var frame in frames)
        {
            if ((frame.CapturedAt - frames[0].CapturedAt).TotalSeconds < earliest) continue;
            if (required.Any(key => ObservationCoverage.Value(frame, key) is null))
            {
                unknown++;
                run = 0;
                continue;
            }
            if (!bands.All(b => b.Includes(frame)) ||
                !context.All(c => OfflineDiagnosticPackages.Matches(ObservationCoverage.Value(frame, c.Metric)!.Value, c)))
            {
                run = 0;
                continue;
            }
            matching++;
            if (run == 0 || (frame.CapturedAt - previous).TotalSeconds > maxGap || frame.CapturedAt <= previous)
            {
                run = 0;
                first = frame.CapturedAt;
            }
            previous = frame.CapturedAt;
            double seconds = (previous - first).TotalSeconds;
            longest = Math.Max(longest, ++run);
            span = Math.Max(span, seconds);
            covered |= run >= minimumFrames && seconds >= minimumSpan;
        }
        return new(covered ? "covered" : "not-covered", bands, matching, unknown, longest, span, note);
    }

    internal static ConditionCoverage[] ForEvents(TelemetryRecording before, TelemetryRecording after,
        EventRuleReview review, IReadOnlyList<DetectedMeasurementEvent> events)
    {
        var rule = review.Definition;
        var results = new List<ConditionCoverage>();
        // For a rule such as low coolant temperature while moving, the later samples must also be moving.
        var context = rule.Conditions.Where(c => c.Metric is "rpm" or "speed" or "load").ToArray();
        if (context.Length == rule.Conditions.Count) context = [];
        if (review.EventCount > 0 && context.Length > 0)
            results.Add(Assess(after.Frames, [], rule.EarliestSeconds, rule.MinimumFrames, rule.MinimumSpanSeconds,
                rule.MaximumGapSeconds, "Betriebsbedingungen der Regel", context));
        foreach (var e in events)
        {
            if (e.RuleId != rule.Id) continue;
            var window = before.Frames.Skip(e.FirstFrame).Take(e.MatchingFrames).ToArray();
            var loads = window.Select(f => ObservationCoverage.Value(f, "load")).OfType<double>().ToArray();
            // The measured fault variable must never be its own opportunity criterion.
            if (loads.Length == window.Length && rule.Conditions.Any(c => c.Metric != "load"))
            {
                // Check each occupied ten-point band rather than filling gaps between unrelated events.
                foreach (var bucket in loads.Select(n => Math.Min(90, Math.Floor(n / 10) * 10)).Distinct())
                {
                    var band = new ConditionBand("load", bucket, Math.Min(bucket + 10, 100), "%");
                    results.Add(Assess(after.Frames, [band], rule.EarliestSeconds, rule.MinimumFrames,
                        rule.MinimumSpanSeconds, rule.MaximumGapSeconds, $"Ereignis ab Rahmen {e.FirstFrame}", context));
                }
                continue;
            }
            if (loads.Length > 0) results.Add(new("unknown", [], 0, 0, 0, 0, "Last nicht durchgehend als Kontext verfügbar"));
        }
        if (review.OmittedEvents > 0) results.Add(new("unknown", [], 0, 0, 0, 0, "Ereignisliste gekürzt"));
        return results.ToArray();
    }

    internal static ConditionBand? FreezeBand(IReadOnlyList<DataValue> frame, string key, int tolerance)
    {
        if (ObdMode01.Find(key) is not { } pid) return null;
        var values = frame.Where(v => v.Key == key).ToArray();
        if (values.Length != 1 || values[0].Value is not double value || values[0].Unit != pid.Unit) return null;
        return new(key, value - tolerance, value + tolerance, pid.Unit);
    }

    public static ConditionCoverage FreezeFrame(VehicleDataSnapshot snapshot, TelemetryRecording later)
    {
        Telemetry.Validate(later);
        var story = FreezeFrameStory.Read(snapshot) ?? throw new InvalidDataException("Kein auswertbarer Freeze Frame.");
        if (snapshot.Source != ElmVehicleData.Source || later.Source != ElmLive.Source ||
            snapshot.CapturedUtc is not { } read || read >= later.Frames[0].CapturedAt)
            return new("unknown", [], 0, 0, 0, 0, "Getrennte Beispiele, Quellen oder zeitliche Reihenfolge offen");
        var bands = new List<ConditionBand>();
        foreach (var (key, tolerance) in new[] { ("load", 5), ("speed", 10), ("rpm", 250), ("coolant", 5) })
        {
            if (FreezeBand(snapshot.FreezeFrame, key, tolerance) is { } band) bands.Add(band);
        }
        return Assess(later.Frames, bands.ToArray(), 0, 3, 1, TripSummary.MaxGapSeconds,
            $"{story.Code} · {story.Situation} Nur gespeicherte Bedingungen, Fahrzeugzuordnung ungeprüft");
    }
}
