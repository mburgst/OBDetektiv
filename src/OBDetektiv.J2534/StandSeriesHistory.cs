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
            var first = Guide.Causes.FirstOrDefault(c => History.Priority(c) > 0);
            return History.Summary + (first == null ? ". Kein Vorrang aus dem Verlauf." :
                $". Wiederkehrender Hinweis · {first.Title}. Frühere Paare mit diesem Hinweis · {History.Priority(first)}.");
        }
    }

    public StandSeries CompareHistory(ICruiseGuideHistory store)
    {
        if (VehicleProfileId == null || GuideBasis is not { } basis || Pair?.B == null || Guide == null) return this;

        var accepted = new List<StandSessionReview>();
        var recordings = CaptureRevisions().ToHashSet();
        var findings = new List<(string Cause, string Step, string Pair)>();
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
                findings.AddRange(previous.PastFindings());
            }
            catch (InvalidDataException) { skipped++; }
        }
        if (accepted.Count == 0 && skipped == 0 && !limited && History == null) return this;
        var patterns = findings.GroupBy(f => (f.Cause, f.Step)).Select(g => new GraPattern(
            g.Key.Cause, g.Key.Step, g.Select(f => f.Pair).ToArray())).ToArray();
        var history = new GraHistory(accepted.Count, skipped, limited, patterns);
        return this with { History = history, Guide = GraGuide.Build(Pair.Signals, Guide.Answers, history) };
    }

    private bool Comparable(StandSeries earlier) =>
        earlier.Source == Source && earlier.Pair!.A.LeverBefore == Pair!.A.LeverBefore &&
        earlier.Guide!.Answers.Length > 0 &&
        (earlier.Pair.Signals == null || earlier.Guide.Answers[0].Value == "yes");

    private IEnumerable<(string Cause, string Step, string Pair)> PastFindings()
    {
        string name = $"{Pair!.A.CycleId} / {Pair.B!.CycleId}";
        foreach (var cause in Guide!.Causes)
        {
            if (cause.Status is "counterevidence" or "mixed")
            {
                yield return (cause.Id, "against", name);
                continue;
            }
            // A manual follow-up cannot identify an additional independent pair.
            var support = cause.Evidence.Where(e => e.Relation == "supports" && e.State != "repeat").ToArray();
            foreach (var item in support)
                if (item.State != "manual" || support.Length == 1)
                    yield return (cause.Id, item.State, name);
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
