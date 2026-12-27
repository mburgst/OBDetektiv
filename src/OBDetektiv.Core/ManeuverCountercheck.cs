namespace OBDetektiv.Core;

public enum CountercheckTrigger { Conflict, MixedEvidence, Inconclusive, Alternatives, Unexplained }

// Optional investigations stay attached to their original cause. They never cast another vote.
public sealed record ManeuverCountercheck(string CauseId, CountercheckTrigger Trigger, string Title,
    string Reason, string Step, string Interpretation, ManeuverCapturePlan? Capture)
{
    internal static IReadOnlyList<ManeuverCountercheck> For(RecurringManeuverFinding finding)
    {
        var ranked = finding.Hypotheses;
        var supported = ranked.Where(h => h.Result?.Outcome == CheckOutcome.Supports).ToArray();
        var firstResult = ranked.FirstOrDefault(h => h.Result != null);
        bool rejected = ranked.All(h => h.Result?.Outcome == CheckOutcome.Contradicts);
        var checks = new List<ManeuverCountercheck>();
        foreach (var cause in ranked)
        {
            if (cause.Result is not { } result) continue;
            var (suggestion, capture) = ManeuverCheckEvaluation.For(finding, cause.Id, countercheck: true);
            var (trigger, reason) = Explain(cause, result.Outcome, suggestion.Outcome);
            if (trigger == null) continue;
            checks.Add(new(cause.Id, trigger.Value, cause.Title, reason, StepFor(cause.Id, finding.Label),
                cause.Interpretation, capture));
        }
        // Explicit conflicts first. Keep the existing cause ranking within each group.
        return checks.OrderBy(c => c.Trigger).ToArray();

        (CountercheckTrigger?, string) Explain(ManeuverHypothesis cause, CheckOutcome decision, CheckOutcome measured)
        {
            if (decision != CheckOutcome.Inconclusive && measured != CheckOutcome.Inconclusive && decision != measured)
                return (CountercheckTrigger.Conflict, decision == CheckOutcome.Supports
                    ? "Das gespeicherte Ergebnis stützt diese Ursache. Die Messreihen sprechen dagegen."
                    : "Das gespeicherte Ergebnis spricht dagegen. Die Messreihen stützen diese Ursache.");
            if (decision == CheckOutcome.Contradicts && cause.MeasurementSupport == CauseSupport.Corroborated &&
                measured == CheckOutcome.Inconclusive)
                return (CountercheckTrigger.Conflict, "Das Ergebnis spricht gegen eine durch mehrere Messhinweise gestützte Ursache. Die Messhinweise allein reichen zur Entscheidung nicht aus.");
            if (decision == CheckOutcome.Supports && cause.MeasurementSupport == CauseSupport.Weakened &&
                measured == CheckOutcome.Inconclusive)
                return (CountercheckTrigger.Conflict, "Das Ergebnis stützt eine Ursache, zu der die Messreihen Gegenhinweise liefern.");
            if (finding.Conflicting && cause == firstResult)
                return (CountercheckTrigger.MixedEvidence, finding.Opposite > 0
                    ? $"Bei „{finding.Label}“ kehrt sich die Abweichung in anderen Abschnitten um. Die Verläufe getrennt prüfen."
                    : $"Bei „{finding.Label}“ bestätigen die Abschnitte die Abweichung nicht einheitlich.");
            if (decision == CheckOutcome.Inconclusive)
                return (CountercheckTrigger.Inconclusive, $"Die Prüfung für „{finding.Label}“ blieb unklar. Eine unabhängige Gegenprobe kann die Ursache eingrenzen.");
            if (supported.Length > 1 && decision == CheckOutcome.Supports)
            {
                var other = supported.First(h => h.Id != cause.Id);
                return (CountercheckTrigger.Alternatives, $"Auch „{other.Title}“ wurde gestützt. Beide Einflüsse können zusammen auftreten. Prüfe sie getrennt.");
            }
            if (rejected && cause.Id == "reference")
                return (CountercheckTrigger.Unexplained, "Alle geprüften Ursachen wurden abgeschwächt. Die Vergleichsgrundlage bleibt offen.");
            return (null, "");
        }
    }

    public static string StepFor(string cause, string label) => cause switch
    {
        "air-path" => "Vergleiche bei ähnlichem Umgebungsdruck dieselbe Bewegung wie in der Referenz bei hoher und geringerer Last. Gleiche Druck und Luftmasse je Laststufe getrennt ab.",
        "air-control" => "Vergleiche zwei getrennte Abschnitte mit ähnlicher Drehzahl, Last und gleichem Umgebungsdruck. Prüfe, ob die Luftmasse auch bei gleicher AGR-Anforderung abweicht.",
        "egr-control" => "Halte Last und AGR-Anforderung im Vergleich möglichst gleich. Stelle AGR-Abweichung und Luftmasse in einem unabhängigen Abschnitt gegenüber.",
        "fuel-demand" => "Vergleiche warmen Leerlauf und warme Fahrt unter Last aus derselben weiteren Aufnahme. Dokumentiere die Nebenverbraucher für beide Phasen.",
        "pressure-reference" => "Prüfe ein weiteres zeitgleiches Absolutdruckpaar bei 0 1/min. Vergleiche den Umgebungsdruck getrennt mit der ersten Aufnahme.",
        "boost-control" => "Vergleiche bei bestätigter Aufladung ein weiteres zeitgleiches Soll-Ist-Paar mit gleichem Druckbezug. Prüfe, ob der Rückstand bei ähnlicher Last erneut auftritt.",
        "rail-control" => "Vergleiche ein zweites dokumentiertes Raildruckpaar bei ähnlicher Last und Drehzahl. Trenne eine geänderte Anforderung von einem Abstand zum Sollwert.",
        "supply" => "Prüfe mit einer zweiten unabhängigen Messung, ob der Spannungsunterschied zwischen Batterie und Steuergerät bei gleicher Drehzahl und elektrischer Last bleibt.",
        "charge" => "Vergleiche zwei dokumentierte Spannungsverläufe nach ähnlicher Ruhezeit zuerst ohne zusätzliche Verbraucher und dann bei derselben elektrischen Last.",
        "idle" => "Vergleiche zwei warme Leerlaufphasen mit gleicher elektrischer Last. Stelle Drehzahl und Klimabetrieb für beide Phasen gegenüber.",
        "cooling" => "Vergleiche zwei belegte Kaltstarts bei ähnlicher Außentemperatur. Gleiche die Kühlmitteltemperatur bei gleicher Laufzeit und Last ab.",
        "stand-time" or "thermal" => $"Vergleiche „{label}“ nach ähnlich langer Standzeit bei gleicher Außentemperatur und erneut nach gleicher Motorlaufzeit.",
        "mixture" => $"Vergleiche „{label}“ bei bestätigtem Regelbetrieb in Leerlauf und Last. Stelle Kurz- und Langzeitkorrektur derselben Bank gegenüber.",
        "reference" => $"Vergleiche „{label}“ in einer weiteren zeitlich getrennten Aufnahme mit der ersten Aufnahme und den bisherigen Treffern. Welcher Gruppe ähnelt der neue Wert?",
        "conditions" => $"Wähle für „{label}“ zwei Vergleichsabschnitte, die sich nur in einer Einflussgröße unterscheiden. Prüfe, ob der Unterschied bei angeglichenen Bedingungen verschwindet.",
        _ => $"Gleiche „{label}“ an einem zweiten Messzeitpunkt mit einer unabhängigen Quelle ab. Prüfe, ob die Differenz bei gleichem Betriebszustand in dieselbe Richtung zeigt."
    };
}
