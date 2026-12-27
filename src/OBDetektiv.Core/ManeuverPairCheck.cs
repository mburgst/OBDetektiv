using static OBDetektiv.Core.CheckOutcome;

namespace OBDetektiv.Core;

// A pair has a defined direction and unit. Never extract measurements from the operator's notes.
internal sealed record ManeuverPairCheck(string Metric, ManeuverSection Section, bool Higher,
    bool Conflicting, double? ReferenceBaro)
{
    internal ManeuverCheckSuggestion Evaluate(ManeuverCapturePlan plan, double first, double second)
    {
        double delta = first - second;
        string unit = plan.Unit == "%" ? "Prozentpunkte" : plan.Unit;
        string evidence = $"{plan.FirstLabel} minus {plan.SecondLabel} · Δ {Number(delta)} {unit}";
        ManeuverCheckSuggestion Result(CheckOutcome outcome, string reason) =>
            new(plan.CauseId, outcome, reason, evidence) { Source = "manual-unverified" };

        if (!ManeuverDiagnostics.InRange(Metric, first) || !ManeuverDiagnostics.InRange(Metric, second))
            return Result(Inconclusive, "Wert außerhalb des Vergleichsbereichs. Einheit und Messbezug prüfen.");
        if (Conflicting)
            return Result(Inconclusive, "Die bisherigen Aufnahmen widersprechen einander. Das einzelne Wertepaar löst den Widerspruch nicht auf.");

        if (Metric == "map" && plan.CauseId != "boost-control")
        {
            evidence += $" · Betrag bis {LiveAnalysis.KeyOnPressureNoticeKpa} kPa ähnlich, über {LiveAnalysis.KeyOnPressureAbnormalKpa} kPa auffällig";
            var range = new PressureRange(delta, delta);
            if (plan.CauseId == "pressure-reference")
            {
                if (ReferenceBaro is not double baro)
                    return Result(Inconclusive, "In der ersten Aufnahme fehlt ein verlässlicher Druckvergleich bei 0 1/min.");
                double change = second - baro;
                double threshold = ManeuverDiagnostics.ComparisonThreshold("baro", Section, baro, second)!.Value;
                evidence += $"\nUmgebungsdruck gegenüber der ersten Aufnahme · Δ {Number(change)} kPa · Schwelle {Number(threshold)} kPa";
                if (range.Close && (Higher ? change : -change) >= threshold)
                    return Result(Supports, "Die Drücke liegen nahe beieinander. Der Umgebungsdruck hat sich in Richtung der Auffälligkeit verschoben.");
                if ((Higher ? range.Higher : range.Lower) && Math.Abs(change) < threshold)
                    return Result(Contradicts, "Der Umgebungsdruck bleibt ähnlich. Nur der Saugrohrdruck weicht deutlich ab.");
            }
            else
            {
                if (range.Close) return Result(Contradicts, "Bei 0 1/min liegen beide Drücke nahe beieinander. Das spricht gegen einen bleibenden Versatz.");
                if (Higher ? range.Higher : range.Lower)
                    return Result(Supports, "Der Druckversatz bei 0 1/min passt zur Richtung der Auffälligkeit. Beide Kanäle unabhängig prüfen.");
            }
            return Result(Inconclusive, "Das Druckpaar zeigt kein eindeutiges Muster zur bisherigen Auffälligkeit.");
        }

        if (ManeuverDiagnostics.ComparisonThreshold(Metric, Section, first, second) is not double limit)
            return Result(Inconclusive, "Für diesen Betriebszustand fehlt eine Vergleichsschwelle.");
        evidence += $" · Vergleichsschwelle {Number(limit)} {unit} (kein Herstellergrenzwert)";
        var (outcome, reason) = Assess(plan.CauseId, delta, limit);
        return Result(outcome, reason);
    }

    private (CheckOutcome, string) Assess(string cause, double delta, double limit)
    {
        if (Math.Abs(delta) + 1e-9 < limit)
            return cause switch
            {
                "rail-control" => (Inconclusive, "Der Istwert folgt dem Sollwert. Ob sich die Anforderung geändert hat, bleibt offen."),
                "boost-control" => (Contradicts, "Der Istwert liegt nahe am Sollwert. Das spricht hier gegen einen deutlichen Druckrückstand."),
                "supply" => (Inconclusive, "Beide Spannungen liegen nahe beieinander. Laderegelung und Verbraucher bleiben offen."),
                _ => (Contradicts, "Die unabhängige Messung liegt nahe am Kanalwert. Das spricht gegen einen bleibenden Versatz.")
            };
        if ((delta > 0) != Higher)
            return (Inconclusive, "Die Differenz zeigt in die Gegenrichtung zur bisherigen Auffälligkeit. Messbezug prüfen.");
        return cause switch
        {
            "boost-control" => (Supports, "Der Istwert bleibt unter dem Sollwert. Luftweg und Regelung getrennt prüfen."),
            "rail-control" => (Supports, "Die Differenz zum Sollwert passt zur bisherigen Druckabweichung. Den Verlauf gegenprüfen."),
            "supply" when delta < 0 => (Supports, "Die Spannung am Steuergerät ist niedriger als an der Batterie. Den Versorgungsweg gegenprüfen."),
            "supply" => (Inconclusive, "Ein Spannungsabfall zur Steuergeräteversorgung ist nicht erkennbar. Messpunkte prüfen."),
            _ => (Supports, "Die Abweichung zur unabhängigen Messung passt zum vermuteten Kanalversatz. Erneut unabhängig bestätigen.")
        };
    }

    private static string Number(double value) => ManeuverSignals.Span(value, value);
}
