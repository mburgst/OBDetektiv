namespace OBDetektiv.Core;

// Ordered by evidence, not by an estimated failure probability.
public enum CauseSupport { Corroborated, Compatible, Open, Weakened }

public enum CheckOutcome { Supports, Contradicts, Inconclusive }

public sealed record ManeuverCheckResult(CheckOutcome Outcome, string Note, DateTimeOffset SavedUtc)
{
    public const int MaxNoteLength = 400;
    public string Source => "manual-unverified";

    public void Validate()
    {
        if (!Enum.IsDefined(Outcome) || Note == null || Note.Length > MaxNoteLength || Note.Any(char.IsControl) ||
            SavedUtc == default || SavedUtc.Offset != TimeSpan.Zero)
            throw new InvalidDataException("Ungültiges Prüfergebnis. Die Notiz darf höchstens 400 Zeichen in einer Zeile enthalten.");
    }
}

public sealed record ManeuverHypothesis(string Id, CauseSupport Support, string Title, string Reason,
    string NextCheck, string Interpretation)
{
    public int Rank { get; init; }
    public CauseSupport MeasurementSupport { get; } = Support;
    public ManeuverCheckResult? Result { get; private init; }

    // Always start from the measurements. Editing a check must never accumulate weight.
    public ManeuverHypothesis WithResult(ManeuverCheckResult? result)
    {
        var support = result?.Outcome switch
        {
            CheckOutcome.Contradicts => CauseSupport.Weakened,
            CheckOutcome.Supports when MeasurementSupport != CauseSupport.Corroborated => MeasurementSupport - 1,
            _ => MeasurementSupport
        };
        return this with { Result = result, Support = support };
    }

    public static ManeuverHypothesis[] RankBySupport(IEnumerable<ManeuverHypothesis> candidates) =>
        candidates.OrderBy(h => h.Support).GroupBy(h => h.Support)
            .SelectMany((group, i) => group.Select(h => h with { Rank = i + 1 })).ToArray();
}

internal static class ManeuverCauses
{
    internal static (ManeuverHypothesis[] Hypotheses, string Counterevidence) Explain(
        ManeuverSection section, string id, bool higher, ManeuverHit[] hits, int opposite, int belowThreshold)
    {
        int changed = hits.Count(h => h.ContextChanged);
        int direction = higher ? 1 : -1;
        int? Companion(ManeuverHit h) => h.AirflowDirection ?? h.PressureDirection;
        int joint = hits.Count(h => Companion(h) == direction && !h.ContextChanged);
        int contrary = hits.Count(h => Companion(h) == -direction);
        string companion = id == "map" ? "Luftmasse" : "Saugrohrdruck";
        var repeated = hits.SelectMany(h => h.ContextSignals).GroupBy(key => key)
            .Where(g => g.Count() >= 2).Select(g => ObdMode01.Find(g.Key)!.Label).ToArray();
        bool mixed = opposite > 0 || belowThreshold >= hits.Length;
        var limits = new List<string>();
        if (opposite > 0) limits.Add($"In {Comparisons(opposite)} kehrt sich die Richtung um.");
        if (belowThreshold > 0) limits.Add($"In {Comparisons(belowThreshold)} bleibt die Abweichung unter der Schwelle.");
        if (changed > 0) limits.Add($"Hinweise auf andere Bedingungen bei {changed} von {hits.Length} Treffern.");
        if (contrary > 0) limits.Add($"{companion} ist bei {contrary} von {hits.Length} Treffern gegenläufig auffällig.");
        if (joint >= 2) limits.Add($"{companion} ist bei {joint} Treffern in gleicher Richtung auffällig.");
        if (limits.Count == 0) limits.Add("Die Wiederholung allein trennt die möglichen Ursachen nicht.");

        var conditions = new ManeuverHypothesis("conditions",
            repeated.Length > 0 ? CauseSupport.Corroborated : changed > 0 ? CauseSupport.Compatible : CauseSupport.Open,
            "Andere Betriebs- oder Umgebungsbedingungen",
            repeated.Length > 0 ? $"Wiederholt abweichende Vergleichsgrößen · {string.Join(", ", repeated)}."
                : changed > 0 ? "Die Bedingungen unterscheiden sich möglicherweise. Kein einzelner Einfluss ist wiederholt belegt."
                : "Für einen wiederholten Wechsel der Bedingungen liegt kein Hinweis vor. Unbekannte Einflüsse bleiben offen.",
            ManeuverChecks.Conditions(id),
            "Verschwindet die Abweichung bei ähnlicheren Bedingungen, spricht das für deren Einfluss. Bleibt sie bestehen, die Messung selbst gegenprüfen.");

        var mechanism = ManeuverChecks.Mechanism(section, id, higher, joint >= 2 || contrary > 0);
        var support = CauseSupport.Compatible;
        string reason = $"Mittelwert und Median weichen in {hits.Length} Aufnahmen gemeinsam nach {(higher ? "oben" : "unten")} ab.";
        if (contrary > 0)
        {
            support = CauseSupport.Weakened;
            reason = $"{companion} ändert sich gegenläufig. Eine einfache gemeinsame Erklärung passt schlechter.";
        }
        else if (repeated.Length > 0 || changed == hits.Length)
        {
            support = CauseSupport.Open;
            reason = "Unterschiedliche Bedingungen erschweren die Zuordnung. Zuerst deren Einfluss eingrenzen.";
        }
        else if (joint >= 2)
        {
            support = mixed ? CauseSupport.Compatible : CauseSupport.Corroborated;
            reason = $"{companion} weicht bei {joint} Treffern ohne weiteren Kontexthinweis gleichgerichtet ab." +
                (mixed ? " Gegenbefunde begrenzen die Aussage." : "");
        }
        else if (mixed || hits.Length - changed < 2)
        {
            support = CauseSupport.Open;
            reason = "Der Verlauf ist uneinheitlich oder nur eingeschränkt vergleichbar. Die Ursache bleibt offen.";
        }
        else if (id is "map" or "maf" && section.Motion != DrivingMotion.Stationary)
            reason += $" Eine gleichgerichtete Änderung bei {companion} ist nicht wiederholt belegt.";

        var primary = new ManeuverHypothesis(mechanism.Id, support, mechanism.Title, reason,
            mechanism.Check, mechanism.Interpretation);
        var measurement = new ManeuverHypothesis("measurement",
            contrary > 0 ? CauseSupport.Compatible : joint >= 2 ? CauseSupport.Weakened : CauseSupport.Open,
            "Versatz eines einzelnen Messkanals",
            contrary > 0 ? $"Die gegenläufige Änderung bei {companion} ist Anlass, die Messkanäle getrennt zu prüfen."
                : joint >= 2 ? "Ein einzelner Messversatz erklärt die gemeinsame Änderung zweier Kanäle nur teilweise."
                : "Eine unabhängige Bestätigung der Messwerte fehlt im Vergleich.",
            ManeuverChecks.Measurement(id),
            "Ein wiederholter Versatz zur Vergleichsmessung stützt diese Erklärung. Stimmen die Werte überein, den Betriebszustand näher prüfen.");

        var reference = new ManeuverHypothesis("reference",
            opposite == 0 && belowThreshold == 0 && changed == 0 ? CauseSupport.Compatible : CauseSupport.Open,
            "Ungewöhnliche Referenzmessung",
            opposite == 0 && belowThreshold == 0
                ? "Alle Treffer beziehen sich auf dieselbe erste Aufnahme. Sie könnte den gemeinsamen Unterschied erklären."
                : "Andere Vergleiche zeigen ein abweichendes Muster. Die Referenz allein erklärt es nur teilweise.",
            "Zwei Treffer im selben Betriebszustand untereinander und mit einer unabhängigen Vergleichsaufnahme abgleichen.",
            "Stimmen die Treffer mit der weiteren Aufnahme überein, die erste Messreihe prüfen. Weichen beide erneut ab, gewinnt eine gemeinsame Ursache an Gewicht.");

        // Preserve the check order within ties without asserting a difference in plausibility.
        List<ManeuverHypothesis> candidates = [primary, conditions, measurement, reference];
        if (primary.Id == "air-path" && contrary == 0) candidates.Add(ManeuverChecks.BoostControl());
        return (ManeuverHypothesis.RankBySupport(candidates), string.Join(" ", limits));
    }

    private static string Comparisons(int count) => count == 1 ? "einem Vergleich" : $"{count} Vergleichen";
}
