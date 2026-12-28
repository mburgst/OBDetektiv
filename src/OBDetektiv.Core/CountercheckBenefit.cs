namespace OBDetektiv.Core;

public enum CountercheckImpact { Lead, LeadingTie, LowerRanks, SameRank }

// Compare two possible replacements of the same decision. Neither scenario changes the stored evidence.
public sealed record CountercheckBenefit(CountercheckImpact Impact, int RankIfSupported,
    int RankIfContradicted, string Explanation, string? Limitation)
{
    internal static CountercheckBenefit Assess(RecurringManeuverFinding finding, ManeuverHypothesis cause,
        ManeuverCapturePlan? capture)
    {
        (int Rank, bool Tied) Scenario(CheckOutcome outcome)
        {
            var changed = cause.WithResult(cause.Result! with { Outcome = outcome });
            var ranked = ManeuverHypothesis.RankBySupport(finding.Hypotheses.Select(h => h.Id == cause.Id ? changed : h));
            int rank = ranked.Single(h => h.Id == cause.Id).Rank;
            return (rank, ranked.Any(h => h.Id != cause.Id && h.Rank == rank));
        }

        var yes = Scenario(CheckOutcome.Supports);
        var no = Scenario(CheckOutcome.Contradicts);
        var (impact, explanation) = (yes, no) switch
        {
            ((1, false), (> 1, _)) => (CountercheckImpact.Lead,
                $"Bei Bestätigung läge diese Ursache allein auf Rang 1. Bei einem Gegenbefund läge sie auf Rang {no.Rank} und eine andere Ursache rückte nach vorn."),
            ((1, true), (> 1, _)) => (CountercheckImpact.LeadingTie,
                $"Bei Bestätigung würde die Ursache Rang 1 teilen. Ein Gegenbefund setzt sie auf Rang {no.Rank}."),
            ((1, false), (1, true)) => (CountercheckImpact.LeadingTie,
                "Bei Bestätigung läge die Ursache allein auf Rang 1. Bei einem Gegenbefund wäre Rang 1 geteilt."),
            _ when yes.Rank != no.Rank => (CountercheckImpact.LowerRanks,
                $"Die Führung bleibt gleich. Die Gegenprobe unterscheidet zwischen Rang {yes.Rank} bei Bestätigung und Rang {no.Rank} bei einem Gegenbefund."),
            _ => (CountercheckImpact.SameRank,
                $"Beide Antworten lassen die Ursache auf Rang {yes.Rank}. Die Gegenprobe kann den Befund unabhängig prüfen.")
        };
        return new(impact, yes.Rank, no.Rank, explanation, LimitationFor(finding, capture));
    }

    private static string? LimitationFor(RecurringManeuverFinding finding, ManeuverCapturePlan? capture)
    {
        if (capture == null) return "Für diese Gegenprobe fehlen auswertbare Abschnittswerte.";
        if (finding.Conflicting) return "Eine einzelne Gegenprobe kann die uneinheitlichen Messreihen nicht auflösen.";
        if (capture.Kind == ManeuverCaptureKind.Context)
            return "Die Angaben zu den Messbedingungen müssen manuell beurteilt werden.";
        if (capture.Kind == ManeuverCaptureKind.Pair)
            return capture.CauseId == "pressure-reference" && capture.PairCheck?.ReferenceBaro == null
                ? "In der Referenz fehlt ein verlässliches Druckpaar bei stehendem Motor." : null;

        bool Complete(ManeuverMeasurements section) =>
            capture.Channels.All(c => section.Values.TryGetValue(c.Id, out var value) && value.Median != null);
        var baseline = finding.ReferenceSections;
        if (!baseline.Any(s => s.Section == finding.Reference && Complete(s)))
            return "In der Referenz fehlen gültige Vergleichswerte für die benötigten Kanäle.";
        if (capture.CauseId == "air-path" && !baseline.Any(s =>
            ManeuverSample.LowerDrive(s.Section) && s.Section.Motion == finding.Reference.Motion &&
            s.Section.Temperature == finding.Reference.Temperature && Complete(s)))
            return "In der Referenz fehlt ein auswertbarer Abschnitt mit geringerer Last.";
        if (capture.CauseId == "fuel-demand" &&
            (finding.Reference is not { Motion: DrivingMotion.Idle, Temperature: EngineTemperatureState.Warm } ||
             !baseline.Any(s => ManeuverSample.WarmLoadedDrive(s.Section) && Complete(s))))
            return "Für diesen Vergleich fehlen warmer Leerlauf oder eine passende Fahrt unter Last in der Referenz.";
        return null;
    }
}
