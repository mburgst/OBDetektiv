namespace OBDetektiv.Core;

// A check can still lead the ranking after it has been performed. Recommend only untested
// alternatives, using the results of this finding alone. A null cause requires new evidence.
public sealed record ManeuverRecommendation(string? CauseId, string Title, string Step, string Reason)
{
    internal static ManeuverRecommendation For(RecurringManeuverFinding finding)
    {
        var ranked = finding.Hypotheses;
        var pending = ranked.Where(h => h.Result == null).ToArray();
        if (pending.Length == ranked.Count)
            return Check(ranked[0], ranked.Count > 1 && ranked[0].Rank == ranked[1].Rank
                ? "Mehrere Ursachen teilen sich Rang 1. Beginne mit der ersten gleichrangigen Prüfung."
                : "Diese Ursache wird durch die bisherigen Messwerte am stärksten gestützt.");

        var supported = ranked.FirstOrDefault(h => h.Result?.Outcome == CheckOutcome.Supports);
        var unclear = ranked.FirstOrDefault(h => h.Result?.Outcome == CheckOutcome.Inconclusive);
        if (pending.Length == 0) return FollowUp(finding.Label, supported, unclear);

        // A tie-break changes the order of investigation, never the evidence ranking.
        var first = pending[0];
        ManeuverHypothesis? Tied(string id) => pending.FirstOrDefault(h => h.Rank == first.Rank && h.Id == id);
        if (finding.Hits.Any(h => h.ContextChanged) && Tied("conditions") is { } conditions)
            return Check(conditions, "Die Betriebsbedingungen weichen ab. Prüfe zuerst, ob der Unterschied bei ähnlichen Bedingungen bleibt.");
        if (supported != null && Tied("reference") is { } reference)
            return Check(reference, $"„{supported.Title}“ wurde manuell gestützt. Eine ungewöhnliche Referenz könnte den Unterschied ebenfalls erklären.");
        if (unclear != null && Tied("measurement") is { } measurement)
            return Check(measurement, $"„{unclear.Title}“ blieb unklar. Eine unabhängige Messung kann einen Messversatz aufdecken.");

        if (supported != null)
            return Check(first, $"„{supported.Title}“ wurde manuell gestützt. Prüfe die bestplatzierte offene Alternative als Gegenprobe.");
        if (unclear != null)
            return Check(first, $"„{unclear.Title}“ blieb unklar. Prüfe eine weitere Erklärung, bevor du den Versuch wiederholst.");

        return Check(first, "Die bisherigen Prüfergebnisse sprechen gegen die geprüften Ursachen. Diese offene Erklärung hat den besten verbleibenden Rang.");
    }

    private static ManeuverRecommendation Check(ManeuverHypothesis cause, string reason) =>
        new(cause.Id, cause.Title, cause.NextCheck, reason);

    private static ManeuverRecommendation FollowUp(string channel, ManeuverHypothesis? supported, ManeuverHypothesis? unclear)
    {
        if (unclear != null)
            return new(null, "Unklaren Befund eingrenzen",
                $"Für „{unclear.Title}“ den Kanal „{channel}“ in einem weiteren passenden Manöver mit einem unabhängigen Messwert abgleichen.",
                "Zu jeder Ursache liegt ein Ergebnis vor. Für die offene Frage wird ein zusätzlicher Vergleich benötigt.");
        if (supported != null)
            return new(null, "Befund unabhängig gegenprüfen",
                $"Prüfe an einer unabhängigen Aufnahme, ob sich die Abweichung bei „{channel}“ unter denselben Bedingungen wiederholt.",
                $"„{supported.Title}“ wurde manuell gestützt. Die bisherigen Ergebnisse belegen keine eindeutige Ursache.");

        return new(null, "Vergleichsgrundlage überprüfen",
            $"Für „{channel}“ Einheit, Zeitbezug und Betriebszustand abgleichen und eine unabhängige Referenz heranziehen.",
            "Alle bisherigen Prüfergebnisse sprechen gegen die vorgeschlagenen Ursachen. Die Abweichung bleibt ungeklärt.");
    }
}
