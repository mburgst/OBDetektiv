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
    internal static ConditionCoverage Assess(IReadOnlyList<TelemetryFrame> frames, ConditionBand[] bands,
        double earliest, int minimumFrames, double minimumSpan, double maxGap, string note)
    {
        if (bands.Length == 0) return new("unknown", [], 0, 0, 0, 0, note);
        int matching = 0, unknown = 0, longest = 0, run = 0;
        double span = 0;
        bool covered = false;
        DateTimeOffset first = default, previous = default;
        foreach (var frame in frames)
        {
            if ((frame.CapturedAt - frames[0].CapturedAt).TotalSeconds < earliest) continue;
            if (bands.Any(b => ObservationCoverage.Value(frame, b.Key) is null))
            {
                unknown++;
                run = 0;
                continue;
            }
            if (!bands.All(b => b.Includes(frame))) { run = 0; continue; }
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
        foreach (var e in events.Where(e => e.RuleId == rule.Id))
        {
            var window = before.Frames.Skip(e.FirstFrame).Take(e.MatchingFrames).ToArray();
            var loads = window.Select(f => ObservationCoverage.Value(f, "load")).OfType<double>().ToArray();
            // The measured fault variable must never be its own opportunity criterion.
            if (loads.Length == window.Length && (rule.Conditions.Any(c => c.Metric != "load")))
            {
                // Check each occupied ten-point band rather than filling gaps between unrelated events.
                foreach (var bucket in loads.Select(n => Math.Floor(n / 10) * 10).Distinct())
                {
                    var band = new ConditionBand("load", bucket, Math.Min(bucket + 10, 100), "%");
                    results.Add(Assess(after.Frames, [band], rule.EarliestSeconds, rule.MinimumFrames,
                        rule.MinimumSpanSeconds, rule.MaximumGapSeconds, $"Ereignis ab Rahmen {e.FirstFrame}"));
                }
                continue;
            }
            if (loads.Length > 0) results.Add(new("unknown", [], 0, 0, 0, 0, "Last nicht durchgehend als Kontext verfügbar"));
        }
        if (review.OmittedEvents > 0) results.Add(new("unknown", [], 0, 0, 0, 0, "Ereignisliste gekürzt"));
        return results.ToArray();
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
            var values = snapshot.FreezeFrame.Where(v => v.Key == key).ToArray();
            if (values is not [{ Value: { } value } item] || item.Unit != ObdMode01.Find(key)?.Unit) continue;
            bands.Add(new(key, value - tolerance, value + tolerance, item.Unit));
        }
        return Assess(later.Frames, bands.ToArray(), 0, 3, 1, TripSummary.MaxGapSeconds,
            $"{story.Code} · {story.Situation} Nur gespeicherte Bedingungen, Fahrzeugzuordnung ungeprüft");
    }
}
