namespace OBDetektiv.Core;

public sealed record ManeuverAssessment(FindingLevel Level, double? Threshold, double? MedianDifference,
    string Interpretation, string NextCheck)
{
    // A notice can also mean that the mean and median disagree.
    internal bool ConfirmedContextShift { get; init; }
}

// Screening differences between two complete sections, never testing against an ECU target.
internal static class ManeuverDiagnostics
{
    private sealed record Rule(double Minimum, double Fraction, string Interpretation, string NextCheck,
        bool ContextOnly = false)
    {
        // Use the same symmetric scale for sections and independent pairs.
        internal double Threshold(double left, double right) =>
            Math.Max(Minimum, Fraction * (Math.Abs(left) + Math.Abs(right)) / 2);
    }

    internal static double? ComparisonThreshold(string id, ManeuverSection section, double left, double right) =>
        RuleFor(id, section)?.Threshold(left, right);

    // Keep original values visible even when outside the representation of the mapped Mode 01 channel.
    internal static bool InRange(string id, double value) => id switch
    {
        "speed" or "map" or "baro" => value is >= 0 and <= 255,
        "load" or "egr-cmd" => value is >= 0 and <= 100,
        "rpm" => value is >= 0 and <= 16383.75,
        "coolant" or "iat" or "ambient" or "oil" => value is >= -40 and <= 215,
        "voltage" => value is >= 0 and <= 65.535,
        "maf" => value is >= 0 and <= 655.35,
        "rail" => value is >= 0 and <= 6553.5,
        "fuel-rate" => value is >= 0 and <= 3276.75,
        "stft1" or "stft2" or "ltft1" or "ltft2" or "egr-error" => value is >= -100 and < 100,
        _ => false
    };

    internal static IReadOnlyList<ManeuverMetric> Assess(ManeuverSection section, IReadOnlyList<ManeuverMetric> metrics)
    {
        var result = metrics.Select(m => m with { Assessment = Evaluate(m, section) }).ToArray();
        int pressure = Array.FindIndex(result, m => m.Id == "map");
        var air = result.FirstOrDefault(m => m.Id == "maf");
        if (pressure >= 0)
            result[pressure] = WithAirContext(result[pressure], air);
        return result;
    }

    internal static ManeuverMetric WithAirContext(ManeuverMetric pressure, ManeuverMetric? air)
    {
        if (pressure.Assessment is not { Level: FindingLevel.Abnormal } finding ||
            air?.Level != FindingLevel.Abnormal) return pressure;

        // These are independent section summaries. No assumption of simultaneous PID responses.
        string context = (air.Difference > 0) == (pressure.Difference > 0)
            ? "Die Luftmasse ändert sich im Abschnitt in dieselbe Richtung."
            : "Die Luftmasse ändert sich gegenläufig. Das spricht gegen eine einfache gemeinsame Erklärung.";
        return pressure with
        {
            Assessment = finding with { Interpretation = finding.Interpretation + " " + context }
        };
    }

    internal static ManeuverAssessment Evaluate(ManeuverMetric metric, ManeuverSection section)
    {
        if (metric.Comparison is not { } pair)
            return new(FindingLevel.NotAssessable, null, null, "Kein vollständiger Zahlenvergleich.", "");
        var rule = RuleFor(metric.Id, section);
        if (rule == null)
            return new(FindingLevel.NotAssessable, null, null, "Für diesen Betriebszustand ist keine Regel hinterlegt.", "");
        double change = pair.Delta;
        if (pair.Before.Median is not double left || pair.After.Median is not double right)
            return new(FindingLevel.NotAssessable, null, null, "Wert außerhalb des Messbereichs.", "Einheit und Zuordnung prüfen.");

        double threshold = rule.Threshold(left, right);
        double medianChange = right - left;
        bool Reaches(double value) => Math.Abs(value) + 1e-9 >= threshold;
        if (!Reaches(change) && !Reaches(medianChange))
            return new(FindingLevel.Normal, threshold, medianChange, "Unter der Vergleichsschwelle.", "");
        if (!Reaches(change) || !Reaches(medianChange) || Math.Sign(change) != Math.Sign(medianChange))
            return new(FindingLevel.Notice, threshold, medianChange,
                "Mittelwert und Median bestätigen die Änderung nicht gemeinsam.",
                "In den Messdetails einzelne Spitzen, Lastwechsel und die Abtastrate vergleichen.");
        return new(rule.ContextOnly ? FindingLevel.Notice : FindingLevel.Abnormal, threshold, medianChange,
            rule.Interpretation, rule.NextCheck) { ConfirmedContextShift = rule.ContextOnly };
    }

    private static Rule? RuleFor(string id, ManeuverSection section) => id switch
    {
        "map" when section.Motion == DrivingMotion.Stationary => new(5, 0,
            "Bei stehender Maschine kann der Umgebungsdruck den Unterschied erklären.",
            "Zeitlich passende Werte für Saugrohr- und Umgebungsdruck je Aufnahme prüfen."),
        "map" when section.LoadBand == OperatingState.HighLoad && section.Motion is DrivingMotion.Accelerating or DrivingMotion.Steady
            => new(20, 0, "Der absolute Saugrohrdruck unterscheidet sich unter hoher Last.",
                "Umgebungsdruck und Lastverlauf vergleichen. Für den Ladedruck sind zeitlich passende Druckpaare nötig."),
        "map" => new(15, 0, "Der absolute Saugrohrdruck weicht ab.",
            "Umgebungsdruck, Drehzahl und Lastverlauf im selben Abschnitt vergleichen."),
        "voltage" => new(0.5, 0, "Die am Steuergerät gemessene Versorgungsspannung unterscheidet sich.",
            "Elektrische Verbraucher und Betriebsphase abgleichen. Eine zweite Spannungsreihe hinzuziehen."),
        "coolant" => new(8, 0, "Die Kühlmitteltemperatur weicht innerhalb derselben Temperaturklasse ab.",
            "Zeit seit Motorstart, Außentemperatur und Verlauf der Erwärmung vergleichen."),
        "iat" or "oil" => new(10, 0, "Die thermischen Bedingungen unterscheiden sich.",
            "Außentemperatur, Standzeit und bisherige Betriebsdauer abgleichen."),
        "ambient" => new(5, 0, "Die Außentemperatur kann den Vergleich beeinflussen.",
            "Abschnitte bei ähnlicher Außentemperatur heranziehen.", true),
        "baro" => new(5, 0, "Der Umgebungsdruck verändert den Bezug für den Saugrohrdruck.",
            "Höhenlage und vorhandene Druckpaare prüfen.", true),
        "speed" => new(8, 0, "Das mittlere Tempo unterscheidet sich trotz ähnlicher Eckwerte.",
            "Den Geschwindigkeitsverlauf innerhalb beider Abschnitte vergleichen.", true),
        "rpm" when section.Motion == DrivingMotion.Idle => new(100, 0, "Das Drehzahlniveau im Leerlauf hat sich verschoben.",
            "Warmlaufphase und zugeschaltete Verbraucher prüfen. Einen weiteren Leerlaufabschnitt vergleichen."),
        "rpm" when section.Motion != DrivingMotion.Stationary => new(200, 0, "Die Drehzahl ist unterschiedlich.",
            "Bei ähnlicherer Drehzahl vergleichen und eine mögliche Gangabweichung berücksichtigen.", true),
        "load" => new(8, 0, "Die Last unterscheidet sich innerhalb derselben Klasse.",
            "Druck, Luftmasse und Verbrauch bei ähnlicherer Last vergleichen.", true),
        _ when section.Motion == DrivingMotion.Stationary => null,
        "maf" => new(3, 0.20, "Der gemessene Frischluftstrom unterscheidet sich.",
            "Drehzahl, Last, Ansauglufttemperatur und verfügbare AGR-Werte abgleichen."),
        "fuel-rate" => new(0.3, 0.20, "Der Kraftstoffdurchfluss unterscheidet sich.",
            "Last, Warmlauf und Nebenverbraucher prüfen. Weitere vergleichbare Abschnitte heranziehen."),
        "rail" => new(50, 0.15, "Der gemessene Raildruck unterscheidet sich.",
            "Lastverlauf vergleichen. Ohne passenden Sollwert bleibt die Regelabweichung offen."),
        "egr-cmd" => new(15, 0, "Die angeforderte Abgasrückführung unterscheidet sich.",
            "Den Luftmassenverlauf bei ähnlicher AGR-Anforderung vergleichen.", true),
        "egr-error" => new(10, 0, "Die gemeldete AGR-Abweichung hat sich verschoben.",
            "AGR-Anforderung und Luftmasse bei gleicher Last gegenprüfen."),
        "stft1" or "stft2" or "ltft1" or "ltft2" => new(8, 0, "Die Gemischkorrektur hat sich verschoben.",
            "Regelbetrieb und Kurz- und Langzeitkorrektur derselben Bank vergleichen."),
        _ => null
    };
}
