namespace OBDetektiv.Core;

internal static class ManeuverCauses
{
    internal static (string Cause, string Counterevidence) Explain(ManeuverSection section, string id, bool higher,
        ManeuverHit[] hits, int opposite, int belowThreshold)
    {
        int sameAir = hits.Count(h => h.AirflowDirection == (higher ? 1 : -1));
        int otherAir = hits.Count(h => h.AirflowDirection == (higher ? -1 : 1));
        int changed = hits.Count(h => h.ContextChanged);
        int supportingAir = hits.Count(h => h.AirflowDirection == -1 && !h.ContextChanged);
        bool underLoad = section.LoadBand == OperatingState.HighLoad &&
            section.Motion is DrivingMotion.Accelerating or DrivingMotion.Steady;
        string cause = id switch
        {
            "map" when section.Motion == DrivingMotion.Stationary =>
                "Unterschiedliche Höhenlage oder ein Versatz der Druckmessung könnten den Unterschied erklären.",
            "map" or "maf" when changed == hits.Length =>
                "Bei jedem Treffer unterscheiden sich auch die Betriebs- oder Umgebungsbedingungen. " +
                "Sie könnten den Unterschied in der Luftversorgung erklären.",
            "map" when underLoad && !higher && supportingAir >= 2 && otherAir == 0 =>
                "Wiederholt weniger Druck und Frischluft unter hoher Last passen zu einem eingeschränkten Luftweg " +
                "oder bei aufgeladenen Motoren zu einer abweichenden Ladedruckregelung.",
            "map" when underLoad && higher =>
                "Eine andere Luftanforderung unter Last oder ein niedriger Druck in der Referenz kommen infrage.",
            "map" => "Ein anderer Umgebungsdruck, eine veränderte Luftregelung oder ein Messversatz kommen infrage.",
            "maf" => "Geänderte Abgasrückführung, unterschiedliche Ansaugluftdichte oder ein Messversatz könnten den Frischluftstrom erklären.",
            "voltage" when section.Motion == DrivingMotion.Stationary =>
                "Ladezustand und eingeschaltete Verbraucher können die Versorgung bei stehendem Motor verändern.",
            "voltage" => "Eine andere elektrische Last, die Laderegelung oder ein Spannungsabfall im Versorgungsweg kommen infrage.",
            "coolant" when !higher && section.Temperature == EngineTemperatureState.Warm =>
                "Kürzere Fahrtdauer oder stärkere Wärmeabgabe kommen infrage. Auch ein früh öffnender Thermostat wäre damit vereinbar.",
            "coolant" => "Ein anderer Startzustand, die Wärmeabfuhr oder die Temperaturerfassung könnten den Verlauf verändern.",
            "iat" or "oil" => "Umgebungstemperatur, Standzeit oder vorherige Motorlast können die thermischen Unterschiede erklären.",
            "rpm" => "Nebenverbraucher oder eine andere Warmlaufstrategie können die Leerlaufdrehzahl verändern.",
            "fuel-rate" => "Nebenlasten, Warmlauf oder ein anderer Betriebsmodus können den Kraftstoffdurchfluss verändern.",
            "rail" => "Geänderte Einspritzanforderung oder Druckregelung kommen infrage. Der zugehörige Sollwert fehlt im Vergleich.",
            "egr-error" => "Eine geänderte AGR-Anforderung, das Regelverhalten oder die Rückmeldung können den Unterschied erklären.",
            "stft1" or "stft2" or "ltft1" or "ltft2" => higher
                ? "Bei aktivem Regelbetrieb kommen zusätzliche ungemessene Luft oder geringere Kraftstoffzufuhr infrage."
                : "Bei aktivem Regelbetrieb kommen eine höhere Kraftstoffzufuhr oder eine abweichende Luftmessung infrage.",
            _ => "Eine abweichende Betriebsbedingung oder Messung bleibt als Erklärung offen."
        };
        var limits = new List<string>();
        if (opposite > 0) limits.Add($"In {Comparisons(opposite)} kehrt sich die Richtung um.");
        if (belowThreshold > 0) limits.Add($"In {Comparisons(belowThreshold)} bleibt die Abweichung unter der Schwelle.");
        if (changed > 0) limits.Add($"Abweichende Betriebs- oder Umgebungsbedingungen bei {changed} von {hits.Length} Treffern.");
        if (id == "map")
        {
            if (otherAir > 0) limits.Add($"Die Luftmasse ist bei {otherAir} von {hits.Length} Treffern gegenläufig auffällig.");
            else if (sameAir >= 2) limits.Add($"Die Luftmasse ist bei {sameAir} Treffern in gleicher Richtung auffällig.");
            else if (underLoad) limits.Add("Eine gleichgerichtete Änderung der Luftmasse ist nicht wiederholt belegt.");
        }
        if (limits.Count == 0) limits.Add("Eine gemeinsame Ursache lässt sich aus dieser Wiederholung allein nicht bestimmen.");
        return (cause, string.Join(" ", limits));
    }

    private static string Comparisons(int count) => count == 1 ? "einem Vergleich" : $"{count} Vergleichen";
}
