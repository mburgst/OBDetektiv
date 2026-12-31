namespace OBDetektiv.Core;

public sealed record GraGuideSource(string Basis, byte[] Snapshot, string Answers);

public interface ICruiseGuideHistory
{
    IEnumerable<GraGuideSource> EarlierCruiseGuides(string profileId, string basis);
}

public sealed record GraPattern(string Cause, string Step, GraPastResult[] Results)
{
    public string[] Pairs => Results.Select(r => r.Pair).ToArray();
    public bool Against => Step == "against";
    public string Finding => Step switch
    {
        "against" => "Gegenbefund oder Widerspruch",
        "manual" => "Manueller Abgleich",
        _ => GraFollowUp.Control(Step)
    };

    public string Detail => $"Früher · {Finding} ({Results.Length})\n" + string.Join("\n", Results.Select(r => r.Detail));

    internal GraPriority Priority(int required)
    {
        var ranked = Results.Where(r => r.Eligible)
            .OrderByDescending(r => r.Recency).ThenByDescending(r => r.Reliability).ToArray();
        // Two pairs are only as persuasive as the weaker of the two.
        return ranked.Length < required ? default : new(ranked[required - 1], ranked.Length);
    }
}

internal readonly record struct GraPriority(GraPastResult? Basis, int Count)
{
    internal (GraRecency, GraReliability, int) Rank => Basis == null ? default :
        (Basis.Recency, Basis.Reliability, Count);
}

public sealed record GraHistory(int Compared, int Skipped, bool Limited, GraPattern[] Patterns)
{
    public DateTimeOffset EvaluatedUtc { get; init; }
    public string Summary => $"Frühere Prüfungen · {Compared} verglichen, {Skipped} ausgelassen" +
        (Limited ? " · Auswahl begrenzt" : "");

    // Historical context can break a tie, never change the assessment of today's pair.
    internal GraPriority Priority(EvidenceHypothesis cause)
    {
        var matches = Patterns.Where(p => p.Cause == cause.Id).ToArray();
        if (matches.Any(p => p.Against && p.Results.Any(r => r.Eligible)) ||
            cause.Status is "mixed" or "counterevidence") return default;
        // A prior SET anomaly and a present RES anomaly do not form a recurrence.
        return matches.Where(p => !p.Against && (cause.Status == "open" ||
                cause.Evidence.Any(e => e.State == p.Step && e.Relation == "supports")))
            .Select(p => p.Priority(cause.Status == "open" ? 2 : 1))
            .OrderByDescending(p => p.Rank).FirstOrDefault();
    }
}
