using System.Globalization;
using System.Text.Json.Serialization;
using OBDetektiv.Core;

namespace OBDetektiv.J2534;

public sealed partial record StandSeries
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GraHistory? History { get; private init; }

    [JsonIgnore]
    public string HistorySummary
    {
        get
        {
            if (History == null || Guide is not { Causes.Length: > 0 }) return "";
            if (Pair?.Signals != null && Guide.Answers.FirstOrDefault()?.Value != "yes")
                return History.Summary + ". Erst nach bestätigter Zuordnung für die Rangfolge berücksichtigt.";
            foreach (var cause in Guide.Causes)
            {
                var priority = History.Priority(cause);
                if (priority.Basis is { } result)
                    return $"{History.Summary}. Wiederkehrender Hinweis · {cause.Title}.\n" +
                        $"Berücksichtigte Paare · {priority.Count}. Maßgeblich · {result.QualityLabel} · {result.AgeLabel}.";
            }
            return History.Summary + ". Kein Vorrang aus dem Verlauf.";
        }
    }

    public StandSeries CompareHistory(ICruiseGuideHistory store, DateTimeOffset? asOf = null)
    {
        if (VehicleProfileId == null || GuideBasis is not { } basis || Pair?.B == null || Guide == null) return this;

        var evaluated = (asOf ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var accepted = new List<StandSessionReview>();
        var recordings = CaptureRevisions().ToHashSet();
        var findings = new List<(string Cause, string Step, GraPastResult Result)>();
        int skipped = 0;
        bool limited = false;
        long remaining = 64 * 1024 * 1024;
        foreach (var source in store.EarlierCruiseGuides(VehicleProfileId, basis))
        {
            remaining -= source.Snapshot.Length;
            if (accepted.Count + skipped >= GraCycleSeries.Limit || remaining < 0)
            {
                limited = true;
                break;
            }
            try
            {
                var previous = ResumeGuide(VehicleProfileId, source.Basis, source.Snapshot, source.Answers);
                var pair = previous.Pair!;
                var revisions = previous.CaptureRevisions().ToArray();
                if (!Comparable(previous) || recordings.Overlaps(revisions))
                {
                    skipped++;
                    continue;
                }
                RequireSeparateStarts(Pair, pair);
                foreach (var other in accepted) RequireSeparateStarts(other, pair);
                recordings.UnionWith(revisions);
                accepted.Add(pair);
                findings.AddRange(previous.PastFindings(evaluated));
            }
            catch (InvalidDataException) { skipped++; }
        }
        if (accepted.Count == 0 && skipped == 0 && !limited && History == null) return this;
        var patterns = findings.GroupBy(f => (f.Cause, f.Step)).Select(g => new GraPattern(
            g.Key.Cause, g.Key.Step, g.Select(f => f.Result).ToArray())).ToArray();
        var history = new GraHistory(accepted.Count, skipped, limited, patterns) { EvaluatedUtc = evaluated };
        return this with { History = history, Guide = GraGuide.Build(Pair.Signals, Guide.Answers, history) };
    }

    private bool Comparable(StandSeries earlier) =>
        earlier.Source == Source && earlier.Pair!.A.LeverBefore == Pair!.A.LeverBefore &&
        earlier.Guide!.Answers.Length > 0 &&
        (earlier.Pair.Signals == null || earlier.Guide.Answers[0].Value == "yes");

    private IEnumerable<(string Cause, string Step, GraPastResult Result)> PastFindings(DateTimeOffset evaluated)
    {
        string name = $"{Pair!.A.CycleId} / {Pair.B!.CycleId}";
        foreach (var cause in Guide!.Causes)
        {
            if (cause.Status == "open") continue;
            var signals = cause.Evidence.Where(e => e.State is not ("manual" or "repeat") &&
                e.Relation is "supports" or "against").ToArray();
            bool measured = signals.Length > 0;
            bool confirmed = cause.Status != "mixed" && cause.Evidence.Any(e =>
                e.State == (measured ? "manual" : "repeat") && e.Relation is "supports" or "against");
            var reliability = measured
                ? (confirmed ? GraReliability.SignalWithAnswer : GraReliability.Signal)
                : (confirmed ? GraReliability.ManualWithRepeat : GraReliability.Manual);

            var result = GraPastResult.Assess(name, Time(Pair.A), Time(Pair.B), reliability, evaluated);
            if (cause.Status is "counterevidence" or "mixed") yield return (cause.Id, "against", result);
            else if (!measured) yield return (cause.Id, "manual", result);
            else foreach (var signal in signals) yield return (cause.Id, signal.State, result);

            // A save date never substitutes for the recording time or the reported ignition time.
            DateTimeOffset? Time(StandObservation start) =>
                (measured ? start.Gra?.CapturedUtc : start.IgnitionUtc) is { } raw
                    ? DateTimeOffset.Parse(raw, CultureInfo.InvariantCulture) : null;
        }
    }

    private IEnumerable<string> CaptureRevisions() => Inputs
        .Where(s => s.Gra != null && (s.CycleId == Pair!.A.CycleId || s.CycleId == Pair.B!.CycleId))
        .Select(s => GraCycles.Revision(s.Gra!.Capture));

    private static void RequireSeparateStarts(StandSessionReview left, StandSessionReview right)
    {
        foreach (var a in new[] { left.A, left.B! })
        foreach (var b in new[] { right.A, right.B! })
        {
            StandSessions.RequireDistinct(a, b);
            if (a.Gra == null || b.Gra == null) continue;
            if (a.Gra.CapturedUtc is { } x && b.Gra.CapturedUtc is { } y &&
                DateTimeOffset.Parse(x, CultureInfo.InvariantCulture) == DateTimeOffset.Parse(y, CultureInfo.InvariantCulture))
                throw new InvalidDataException("Signalaufnahme bereits berücksichtigt.");
            if (GraCycles.CompareTracks(a.Gra, b.Gra).Any(r => r.State == "blocked"))
                throw new InvalidDataException("Nicht vergleichbare Signalzuordnung.");
        }
    }
}
