namespace OBDetektiv.Core;

public sealed record GraGuideSource(string Basis, byte[] Snapshot, string Answers);

public interface ICruiseGuideHistory
{
    IEnumerable<GraGuideSource> EarlierCruiseGuides(string profileId, string basis);
}

public sealed record GraPattern(string Cause, string Step, string[] Pairs)
{
    public bool Against => Step == "against";
    public string Finding => Step switch
    {
        "against" => "Gegenbefund oder Widerspruch",
        "manual" => "Manueller Abgleich",
        _ => GraFollowUp.Control(Step)
    };

    public string Detail => $"Früher · {Finding} ({Pairs.Length}) · " + string.Join(", ", Pairs);
}

public sealed record GraHistory(int Compared, int Skipped, bool Limited, GraPattern[] Patterns)
{
    public string Summary => $"Frühere Prüfungen · {Compared} verglichen, {Skipped} ausgelassen" +
        (Limited ? " · Auswahl begrenzt" : "");

    // Historical context can break a tie, never change the assessment of today's pair.
    internal int Priority(EvidenceHypothesis cause)
    {
        var matches = Patterns.Where(p => p.Cause == cause.Id).ToArray();
        if (matches.Any(p => p.Against) || cause.Status is "mixed" or "counterevidence") return 0;
        // A prior SET anomaly and a present RES anomaly do not form a recurrence.
        return matches.Where(p => cause.Status == "open" ? p.Pairs.Length >= 2 :
                cause.Evidence.Any(e => e.State == p.Step && e.Relation == "supports"))
            .Select(p => p.Pairs.Length).DefaultIfEmpty().Max();
    }
}
