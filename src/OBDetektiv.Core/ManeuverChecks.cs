namespace OBDetektiv.Core;

// These checks refer to existing recordings and independent measurements. They never start a vehicle request.
internal static class ManeuverChecks
{
    internal sealed record CheckPlan(string Id, string Title, string Check, string Interpretation);

    internal static string Conditions(string id) => id switch
    {
        "map" or "maf" => "Abschnitte mit ähnlichem Umgebungsdruck, Drehzahl- und Lastverlauf vergleichen. Falls verfügbar auch die AGR-Anforderung abgleichen.",
        "coolant" or "oil" or "iat" => "Standzeit, Außentemperatur und Zeit seit dem Motorstart abgleichen. Nur ähnliche Zeitfenster vergleichen.",
        "voltage" or "rpm" => "Gleiche Betriebsphase und dokumentierte Verbraucher wählen. Drehzahl und Versorgung im Verlauf vergleichen.",
        "egr-error" => "Nur Abschnitte mit ähnlicher AGR-Anforderung, Drehzahl und Last gegenüberstellen.",
        "stft1" or "stft2" or "ltft1" or "ltft2" => "Regelbetrieb, Motorlast und Temperatur abgleichen. Nur dieselbe Zylinderbank vergleichen.",
        _ => "Aufnahmen nach Drehzahl, Last, Warmlauf und dokumentierten Nebenverbrauchern trennen."
    };

    internal static CheckPlan Mechanism(ManeuverSection section, string id, bool higher, bool pairedAir)
    {
        bool highLoad = section.LoadBand == OperatingState.HighLoad &&
            section.Motion is DrivingMotion.Accelerating or DrivingMotion.Steady;
        return id switch
        {
            "map" when section.Motion == DrivingMotion.Stationary => new("pressure-reference",
                "Anderer Umgebungsdruck bei stehendem Motor",
                "Je Aufnahme Saugrohrdruck und zeitlich passenden Umgebungsdruck bei 0 1/min vergleichen.",
                "Verschieben sich beide ähnlich, ist die Umgebung eine mögliche Erklärung. Sonst die Druckmessung unabhängig prüfen."),
            "map" or "maf" when highLoad && !higher && pairedAir => new("air-path",
                "Eingeschränkter Luftweg unter hoher Last",
                "Zuerst den Umgebungsdruck abgleichen. Saugrohrdruck und Luftmasse bei hoher und geringerer Last getrennt vergleichen.",
                "Sinken beide nur unter hoher Last, den Luftweg gezielt prüfen. Bleibt ein Druckversatz auch bei 0 1/min, die Druckmessung prüfen."),
            "map" or "maf" => new("air-control", "Geänderte Luftanforderung oder Abgasrückführung",
                "Bei ähnlichem Umgebungsdruck und gleicher Last Luftmasse und Saugrohrdruck mit der AGR-Anforderung vergleichen.",
                "Folgt der Unterschied der AGR-Anforderung, kann die Betriebsstrategie beitragen. Bei gleicher Anforderung die beiden Messkanäle getrennt prüfen."),
            "coolant" or "oil" or "iat" when section.Motion == DrivingMotion.Stationary => new("stand-time",
                "Unterschiedliche Standzeit oder Restwärme",
                "Die Zeit seit dem Abstellen, vorherige Motorlast und Außentemperatur der Aufnahmen vergleichen.",
                "Nähert sich die Temperatur nach ähnlicher Standzeit an, passt das zu Restwärme. Bei bleibendem Abstand die Temperaturmessung gegenprüfen."),
            "coolant" when !higher && section.Temperature == EngineTemperatureState.Warm => new("cooling",
                "Erhöhte Wärmeabgabe oder früh öffnender Thermostat",
                "Bei ähnlichem Kaltstart die Erwärmung bis zur warmen Fahrt und den Verlauf bei geringer Last vergleichen.",
                "Weichen die Kurven erst im Warmlauf auseinander, die Kühlmittelregelung prüfen. Bei einem Versatz ab Start zuerst die Temperaturangabe prüfen."),
            "coolant" or "oil" or "iat" => new("thermal", "Andere Wärmeaufnahme oder Wärmeabgabe",
                "Temperaturen nach längerer Standzeit und nach vergleichbarer Betriebsdauer gegenüberstellen.",
                "Entsteht die Differenz erst unter Last, die Wärmebilanz prüfen. Ein konstanter Abstand ab Start spricht eher für Startbedingungen oder Messversatz."),
            "voltage" when section.Motion == DrivingMotion.Stationary => new("charge", "Unterschiedlicher Ladezustand oder elektrische Last",
                "Vorhandene Spannungsverläufe nach vergleichbarer Ruhezeit und bei gleicher elektrischer Last prüfen.",
                "Bleibt der Abstand nach der Ruhezeit bestehen, den Ladezustand unabhängig prüfen. Entsteht er erst unter Last, die Versorgung vergleichen."),
            "voltage" => new("supply", "Andere Laderegelung oder Spannungsabfall im Versorgungsweg",
                "Bei vergleichbarer Drehzahl die Versorgung am Steuergerät mit einer zeitgleichen unabhängigen Batteriespannung abgleichen.",
                "Weicht nur der Steuergerätewert ab, den Versorgungsweg prüfen. Ändern sich beide, Verbraucher und Laderegelung einbeziehen."),
            "rpm" => new("idle", "Andere Leerlaufregelung bei Nebenlast",
                "Warme Leerlaufphasen mit gleicher elektrischer Last und dokumentiertem Klimabetrieb auswählen.",
                "Verschwindet der Unterschied ohne Nebenlast, spricht das für deren Einfluss. Sonst die Leerlaufanforderung gegenprüfen."),
            "fuel-rate" => new("fuel-demand", "Geänderter Kraftstoffbedarf durch Nebenlast oder Betriebsmodus",
                "Den Kraftstoffdurchfluss in warmen Leerlauf- und Lastabschnitten getrennt vergleichen.",
                "Ein Unterschied nur im Leerlauf lenkt den Blick auf Nebenlasten. Bei allen Laststufen die Messquelle unabhängig prüfen."),
            "rail" => new("rail-control", "Geänderte Einspritzanforderung oder Druckregelung",
                "Falls dokumentiert, zeitlich passende Raildruck-Sollwerte mit den Istwerten vergleichen.",
                "Folgt der Istwert einem geänderten Sollwert, zuerst die Anforderung prüfen. Ohne Sollwerte bleibt die Regelabweichung offen."),
            "egr-error" => new("egr-control", "Abweichende AGR-Regelung oder Rückmeldung",
                "Bei ähnlicher AGR-Anforderung die gemeldete Abweichung und die Luftmasse gegenüberstellen.",
                "Ein wiederholter gemeinsamer Verlauf stützt den Zusammenhang. Bei unveränderter Luftmasse die Rückmeldung gegenprüfen."),
            "stft1" or "stft2" or "ltft1" or "ltft2" => new("mixture", higher
                ? "Zusätzliche ungemessene Luft oder geringere Kraftstoffzufuhr"
                : "Höhere Kraftstoffzufuhr oder abweichende Luftmessung",
                "Bei bestätigtem Regelbetrieb Kurz- und Langzeitkorrektur derselben Bank im Leerlauf und unter Last vergleichen.",
                "Ein Unterschied nur im Leerlauf lenkt den Blick auf die Luftseite. Bei beiden Laststufen auch die Kraftstoffversorgung prüfen."),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
    }

    internal static ManeuverHypothesis BoostControl() => new("boost-control", CauseSupport.Open,
        "Abweichende Ladedruckregelung bei aufgeladenen Motoren",
        "Für die Regelung fehlt ein bestätigter Sollwert. Der absolute Saugrohrdruck allein reicht nicht aus.",
        "Nur bei bestätigter Aufladung zeitlich passende, dokumentierte Soll- und Istwerte mit gleichem Druckbezug vergleichen.",
        "Folgt der Druck dem niedrigeren Sollwert, zuerst die Anforderung prüfen. Ein wiederholter Rückstand lässt Luftweg und Regelung offen.");

    internal static string Measurement(string id) => id switch
    {
        "map" => "Saugrohrdruck bei 0 1/min mit zeitlich passendem Umgebungsdruck derselben Aufnahme abgleichen.",
        "maf" => "Die Luftmasse bei ähnlicher Drehzahl und AGR-Anforderung mit einer unabhängigen Luftmassenmessung vergleichen.",
        "coolant" or "iat" or "oil" => "Nach dokumentierter langer Standzeit die Starttemperatur mit einer unabhängigen Temperaturangabe vergleichen.",
        "voltage" => "Den Spannungswert mit einer zeitgleichen unabhängigen Messung am selben Messpunkt vergleichen.",
        _ => "Messquelle, Einheit und Zeitbezug prüfen. Den Kanal bei gleichem Betriebszustand mit einer unabhängigen Messung abgleichen."
    };
}
