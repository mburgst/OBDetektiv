using System.Globalization;

namespace OBDetektiv.Core;

internal enum SignalShift { Unknown, Mixed, Stable, Lower, Higher }

// Evaluate all matched sections of a check, never a favorable subset. Read only the requested channels.
internal sealed class ManeuverSignals(IReadOnlyList<ManeuverMatch> sections)
{
    private readonly Dictionary<string, SignalShift> _shifts = [];
    private readonly List<string> _details = [];
    internal IEnumerable<string> Missing => _shifts.Where(s => s.Value == SignalShift.Unknown).Select(s => s.Key);
    internal IEnumerable<string> MissingContext => sections.SelectMany(p => p.Metrics)
        .Where(m => m.Id is ("ambient" or "baro") && m.Assessment?.Level == FindingLevel.NotAssessable)
        .Select(m => m.Id);
    internal bool Unsupported(string id) => sections.Any(p => p.Metrics.Any(m => m.Id == id &&
        (m.Before?.Qualities.Contains("unsupported") == true || m.After?.Qualities.Contains("unsupported") == true)));

    internal string Evidence => string.Join("\n", _details);

    internal SignalShift Read(string id)
    {
        if (_shifts.TryGetValue(id, out var shift)) return shift;
        var pid = ObdMode01.Find(id)!;
        var values = sections.Select(p => p.Metrics.FirstOrDefault(m => m.Id == id)).ToArray();
        var valid = values.OfType<ManeuverMetric>().Where(m => m.Assessment?.Threshold != null).ToArray();
        string label = id == "baro" ? "Umgebungsdruck" : pid.Label;
        string unit = pid.Unit == "%" ? "Prozentpunkte" : pid.Unit;

        string Range(Func<ManeuverMetric, double> select) => Span(valid.Min(select), valid.Max(select));
        string detail = "";
        if (valid.Length > 0)
        {
            string mean = Range(m => m.Difference!.Value);
            string median = Range(m => m.Assessment!.MedianDifference!.Value);
            string threshold = Range(m => m.Assessment!.Threshold!.Value);
            detail = mean == median ? $"Δ Mittelwert und Median {mean}" : $"Δ Mittelwert {mean}, Δ Median {median}";
            detail += $" {unit} · Schwelle {threshold} {unit}";
        }

        if (valid.Length != sections.Count || valid.Length == 0)
        {
            var gaps = values.Select(Gap).OfType<string>().Distinct();
            detail = $"{valid.Length}/{sections.Count} auswertbar · {string.Join(", ", gaps)}" +
                (valid.Length == 0 ? "" : $" · {detail}");
            shift = SignalShift.Unknown;
        }
        else
        {
            var directions = valid.Select(Direction).Distinct().ToArray();
            shift = directions.Length == 1 ? directions[0] : SignalShift.Mixed;
            if (shift == SignalShift.Mixed) detail += " · uneinheitlich";
        }
        _details.Add($"{label} · {detail}");
        return _shifts[id] = shift;
    }

    private static SignalShift Direction(ManeuverMetric metric) => metric.Assessment switch
    {
        { Level: FindingLevel.Normal } => SignalShift.Stable,
        { Level: FindingLevel.Abnormal } or { ConfirmedContextShift: true } =>
            metric.Difference > 0 ? SignalShift.Higher : SignalShift.Lower,
        _ => SignalShift.Mixed
    };

    private static string? Gap(ManeuverMetric? metric)
    {
        if (metric == null || metric.Before?.Present != true || metric.After?.Present != true) return "fehlt";
        if (metric.Assessment?.Threshold != null) return null;
        if (metric.Difference != null) return metric.Assessment?.Interpretation;
        var quality = metric.Before.Qualities.Concat(metric.After.Qualities)
            .Where(q => q is "no-response" or "unsupported" or "invalid-response" or "external-missing").Distinct();
        return string.Join(", ", quality.Prepend("unvollständig"));
    }

    internal static string Span(double min, double max)
    {
        static string Number(double n) => n.ToString("0.###", CultureInfo.GetCultureInfo("de-DE"));
        return Number(min) == Number(max) ? Number(min) : $"{Number(min)} bis {Number(max)}";
    }
}
