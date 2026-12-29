namespace OBDetektiv.Core;

public enum ManeuverCaptureKind { Recording, Pair, Context }

public sealed record ManeuverCaptureChannel(string Id, string Label, string Unit, bool Missing);

public sealed record ManeuverCapturePlan(string CauseId, ManeuverCaptureKind Kind, string Title, string Instructions,
    IReadOnlyList<ManeuverCaptureChannel> Channels, string FirstLabel = "", string SecondLabel = "", string Unit = "")
{
    internal static readonly IReadOnlyList<string> RecordingContext = ["speed", "rpm", "load", "coolant"];
    internal MeasurementObservation? Observation { get; init; }
    public MeasurementControl? Control { get; init; }
    internal bool PressureControl => Control != null && Observation?.Source == CountercheckSource.Pressure;
    public bool AcceptsRecording => Kind == ManeuverCaptureKind.Recording || PressureControl;
    internal string? FurtherCheck { get; init; }
    internal ManeuverPairCheck? PairCheck { get; init; }
    public bool Extended => Kind == ManeuverCaptureKind.Recording &&
        Channels.Any(c => ObdMode01.Extra.Any(p => p.Key == c.Id));

    internal ManeuverCapturePlan? ForProfile(RecurringManeuverFinding finding, bool optional)
    {
        var observation = finding.Measurements?.Find(this);
        var control = observation != null && finding.Resources.Defer(CountercheckEffort.Estimate(this)) == null
            ? MeasurementControl.For(this, observation) : null;
        if (optional && control == null) return null;
        return observation == null ? this : this with { Observation = observation, Control = control };
    }

    internal ManeuverCapturePlan Independent(string reason) => this with
    {
        Kind = ManeuverCaptureKind.Context,
        Instructions = $"{reason} Keine erneute Abfrage starten. Dokumentierte Werte aus einer unabhängigen Quelle für beide Abschnitte angeben.",
        FirstLabel = "Referenz mit Einheit",
        SecondLabel = "Gegenprobe mit Einheit"
    };

    internal static ManeuverCapturePlan? For(RecurringManeuverFinding finding, string cause,
        IReadOnlySet<string> missing, bool missingSection)
    {
        string metric = finding.MetricId;
        bool gap = missing.Count > 0 || missingSection;
        ManeuverCapturePlan Recording(string title, string instructions, params string[] ids)
        {
            var channels = ids.Concat(missing).Concat(RecordingContext).Distinct().Select(id =>
            {
                var pid = ObdMode01.Find(id)!;
                return new ManeuverCaptureChannel(id, id == "baro" ? "Umgebungsdruck" : pid.Label, pid.Unit, missing.Contains(id));
            }).ToArray();
            return new(cause, ManeuverCaptureKind.Recording, title, instructions, channels);
        }

        ManeuverCapturePlan Pair(string title, string instructions, string first, string second, string id)
        {
            var pid = ObdMode01.Find(id)!;
            var sample = finding.Hits[0].Sample!;
            double? baro = cause == "pressure-reference" && sample.EngineOff.Count == 1 &&
                sample.EngineOff[0].Reference?.Close == true
                ? sample.Match.Metrics.FirstOrDefault(m => m.Id == "baro")?.Before?.Median : null;
            return new(cause, ManeuverCaptureKind.Pair, title, instructions, [], first, second, pid.Unit)
            {
                PairCheck = new(id, finding.Reference, finding.Higher, finding.Conflicting, baro)
            };
        }

        ManeuverCapturePlan Context(string instructions) => new(cause, ManeuverCaptureKind.Context,
            "Bedingungen der Aufnahmen ergänzen", instructions, [], "Erste Aufnahme", "Vergleichsaufnahme");

        return cause switch
        {
            "air-path" when gap => Recording("Luftweg bei zwei Laststufen prüfen",
                "Im selben Protokoll das Referenzmanöver und bei gleicher Temperaturklasse dieselbe Bewegung mit geringerer Last erfassen.",
                "map", "maf", "baro"),
            "air-control" when gap => Recording("Luftmenge und AGR-Anforderung abgleichen",
                "Im Referenzmanöver beide Luftkanäle zusammen mit Umgebungsdruck und AGR-Anforderung aufzeichnen.",
                "map", "maf", "baro", "egr-cmd"),
            "egr-control" when gap => Recording("AGR-Rückmeldung gegenprüfen",
                "Im Referenzmanöver AGR-Anforderung, gemeldete Abweichung und Luftmasse zusammen aufzeichnen.",
                "egr-error", "egr-cmd", "maf"),
            "fuel-demand" when gap => Recording("Durchfluss in zwei Betriebszuständen prüfen",
                "Warmen Leerlauf und warme Fahrt mit mittlerer oder hoher Last in derselben Aufnahme dokumentieren.", "fuel-rate"),
            "reference" when gap => Recording("Weitere Vergleichsaufnahme erfassen",
                "Eine zeitlich getrennte Aufnahme mit einem zum Referenzabschnitt passenden Manöver wählen.", metric),
            "conditions" when missingSection && metric is "map" or "maf" or "egr-error" =>
                Recording("Betriebsbedingungen unabhängig abgleichen",
                    "Ein weiteres Referenzmanöver mit ähnlicher Drehzahl und Last und den zugehörigen Begleitwerten wählen.",
                    metric, metric == "egr-error" ? "egr-cmd" : "baro"),
            "conditions" when missing.Count > 0 => Recording("Vergleichsbedingungen nachmessen",
                "Die fehlenden Begleitwerte im selben Manöver wie die Auffälligkeit vollständig aufzeichnen.", metric),
            "conditions" when metric is "coolant" or "iat" or "oil" => Context("Standzeit, Außentemperatur und Zeit seit Motorstart je Aufnahme angeben."),
            "conditions" when metric is not ("map" or "maf" or "egr-error") =>
                Context("Betriebsmodus und eingeschaltete Nebenverbraucher für beide Abschnitte angeben."),
            "pressure-reference" when gap => Pressure(),
            "measurement" when metric == "map" => gap ? Pressure() : null,
            "measurement" => Pair($"„{finding.Label}“ unabhängig gegenprüfen",
                "Zeitlich passende Werte im gleichen Betriebszustand und mit gleichem Messbezug wählen.",
                finding.Label, "Unabhängige Messung", metric),
            "boost-control" => Pair("Ladedruck mit dokumentiertem Sollwert abgleichen",
                "Nur bei bestätigter Aufladung zeitgleiche Soll- und Istwerte mit identischem Druckbezug verwenden. Druckbezug angeben.",
                "Ladedruck Ist", "Ladedruck Soll", "map"),
            "rail-control" => Pair("Raildruck mit dokumentiertem Sollwert abgleichen",
                "Zeitgleiche Werte aus einer dokumentierten Quelle im gleichen Betriebszustand verwenden.",
                "Raildruck Ist", "Raildruck Soll", "rail"),
            "supply" => Pair("Versorgungsspannung gegenprüfen",
                "Zeitgleiche unabhängige Batteriespannung bei vergleichbarer Drehzahl zur Steuergerätespannung erfassen.",
                "Steuergerät", "Batterie", "voltage"),
            "mixture" => Context($"Regelbetrieb und Kurz- und Langzeitkorrektur von Bank {metric[^1]} in Leerlauf und Last dokumentieren."),
            "charge" => Context("Ruhezeit, elektrische Last und Spannungsverlauf angeben."),
            "idle" => Context("Elektrische Last, Klimabetrieb und Drehzahl im warmen Leerlauf angeben."),
            "cooling" => Context("Kaltstart belegen und Kühlmitteltemperatur mit Zeit seit Motorstart und Lastverlauf dokumentieren."),
            "stand-time" or "thermal" => Context("Standzeit, Außentemperatur, vorherige Betriebsdauer und Last angeben."),
            _ => null
        };

        ManeuverCapturePlan Pressure() => Pair("Druckpaar bei 0 1/min erfassen",
            "Bei stehendem Motor nur ein nachweislich zeitgleiches Druckpaar mit absolutem Druckbezug verwenden.",
            "Saugrohrdruck absolut", "Umgebungsdruck", "map");
    }
}
