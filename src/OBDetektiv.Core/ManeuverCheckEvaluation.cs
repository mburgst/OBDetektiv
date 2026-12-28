using static OBDetektiv.Core.CheckOutcome;
using static OBDetektiv.Core.SignalShift;

namespace OBDetektiv.Core;

public sealed record ManeuverCheckSuggestion(string CauseId, CheckOutcome Outcome, string Reason, string Evidence)
{
    public string Source { get; init; } = "recording-comparison";
}

// The recommendation chooses the question. Its rank and any manual results must never answer it.
internal sealed class ManeuverCheckEvaluation
{
    private readonly RecurringManeuverFinding _finding;
    private readonly ManeuverSample[] _samples;
    private readonly ManeuverSignals _signals;
    private string _control = "";
    private ManeuverSignals? _controlSignals;
    private bool _missingSection;

    private ManeuverCheckEvaluation(RecurringManeuverFinding finding, ManeuverSample[]? samples = null)
    {
        _finding = finding;
        _samples = samples ?? finding.Hits.Select(h => h.Sample).OfType<ManeuverSample>().ToArray();
        _signals = new(_samples.Select(s => s.Match).ToArray());
    }

    internal static (ManeuverCheckSuggestion Suggestion, ManeuverCapturePlan? Capture) For(
        RecurringManeuverFinding finding, string cause, bool countercheck = false)
    {
        var test = new ManeuverCheckEvaluation(finding);
        if (test._samples.Length != finding.Hits.Count || test._samples.Length < 2)
            return (new(cause, Inconclusive, "Vergleichbare Abschnittswerte fehlen.", finding.Label), null);

        test._signals.Read(finding.MetricId);
        var (outcome, reason) = test.Assess(cause);
        if (outcome != Inconclusive && finding.Conflicting)
            (outcome, reason) = (Inconclusive, "Weitere Vergleiche zeigen kein einheitliches Muster. Gegenbefunde prüfen.");
        string evidence = $"{finding.Hits.Count} Treffer gegenüber der ersten Aufnahme\n" +
            test._signals.Evidence + test._control;
        var capture = countercheck || outcome == Inconclusive ? test.Capture(cause, countercheck) : null;
        // A complete comparison can still use a fresh control. Keep its original suggestion intact.
        bool optional = capture == null;
        if (optional && !countercheck && finding.Measurements != null)
            capture = test.Capture(cause, countercheck: true);
        return (new(cause, outcome, reason, evidence), capture?.ForProfile(finding, optional));
    }

    // Judge this countercheck on its own. Only the reference check asks whether it agrees with earlier hits.
    internal static ManeuverCheckSuggestion FromRecording(RecurringManeuverFinding finding, string cause,
        string source, ManeuverMatch primary, ManeuverMatch? control)
    {
        var sample = new ManeuverSample(source, primary,
            cause == "air-path" && control != null ? [control] : [],
            cause == "fuel-demand" && control != null ? [control] : [], []);
        var test = new ManeuverCheckEvaluation(finding, [sample]);
        var shift = test._signals.Read(finding.MetricId);
        var (outcome, reason) = test.AssessCapture(cause, shift);
        string evidence = $"Gegenprobe · {source} gegenüber der ersten Aufnahme\n" + test._signals.Evidence + test._control;
        return new(cause, outcome, reason, evidence) { Source = "recording-capture" };
    }

    private (CheckOutcome, string) AssessCapture(string cause, SignalShift shift)
    {
        if (_finding.Conflicting)
            return (Inconclusive, "Die bisherigen Aufnahmen widersprechen einander. Eine einzelne Gegenprobe reicht nicht zur Klärung.");
        if (shift is Unknown or Mixed)
            return (Inconclusive, "Mittelwert und Median erlauben keinen eindeutigen Vergleich mit der ersten Aufnahme.");
        if (cause == "reference" && shift == Stable && !ChangedContext)
            return (Contradicts, "Die Gegenprobe ähnelt der ersten Aufnahme. Das spricht gegen eine ungewöhnliche Referenz.");
        if (shift != (_finding.Higher ? Higher : Lower))
            return (Inconclusive, "Die Gegenprobe bestätigt die ursprüngliche Abweichung nicht in derselben Richtung.");
        if (cause == "reference")
        {
            var peers = _finding.Hits.Select(h => h.Sample!).Append(_samples.Single()).ToArray();
            return new ManeuverCheckEvaluation(_finding, peers).Reference();
        }

        var result = Assess(cause);
        if (_missingSection)
            return (Inconclusive, cause == "air-path"
                ? "In der ersten Aufnahme fehlt ein passender Vergleichsabschnitt mit geringerer Last."
                : "Für den warmen Leerlauf und die Fahrt unter Last fehlen passende Vergleichsabschnitte in der ersten Aufnahme.");
        if (_signals.Missing.Any() || _controlSignals?.Missing.Any() == true)
            return (Inconclusive, "Ein benötigter Kanal ist im Vergleich mit der ersten Aufnahme nicht auswertbar. Siehe Messwerte.");
        return result;
    }

    private ManeuverCapturePlan? Capture(string cause, bool countercheck)
    {
        var missing = _signals.Missing.Concat(_controlSignals?.Missing ?? []).ToHashSet();
        if (cause is "air-path" or "air-control" or "fuel-demand" or "egr-control" or "reference")
        {
            missing.UnionWith(_signals.MissingContext);
            if (_controlSignals != null) missing.UnionWith(_controlSignals.MissingContext);
        }
        var plan = ManeuverCapturePlan.For(_finding, cause, missing, _missingSection || countercheck);
        if (plan == null) return null;
        plan = plan with { FurtherCheck = ManeuverCountercheck.StepFor(cause, _finding.Label) };
        if (plan is not { Kind: ManeuverCaptureKind.Recording }) return plan;
        if (plan.Extended && !Telemetry.SupportsExtended(_samples[0].Source))
            return plan.Independent("Die bisherige Quelle ist auf Basiswerte begrenzt.");
        if (missing.Any(id => _signals.Unsupported(id) || _controlSignals?.Unsupported(id) == true))
            return plan.Independent("Ein benötigter Kanal wurde als nicht unterstützt gemeldet.");
        return plan;
    }

    private (CheckOutcome, string) MissingSection(string reason)
    {
        _missingSection = true;
        return (Inconclusive, reason);
    }

    private (CheckOutcome, string) Assess(string cause)
    {
        switch (cause)
        {
            case "conditions": return Conditions();
            case "reference": return Reference();
            case "pressure-reference": return Pressure(environment: true);
            case "measurement" when _finding.MetricId == "map": return Pressure(environment: false);
            case "measurement":
                if (_finding.MetricId == "maf") Read("rpm", "egr-cmd");
                return (Inconclusive, $"Für „{_finding.Label}“ fehlt eine unabhängige Vergleichsmessung.");
            case "air-path": return AirPath();
            case "air-control": return AirControl();
            case "egr-control": return Egr();
            case "fuel-demand": return Fuel();
            case "boost-control":
                Read("map", "baro");
                return (Inconclusive, "Für die Regelprüfung fehlen bestätigte Angaben zur Aufladung und zeitlich passende Sollwerte mit gleichem Druckbezug.");
            case "rail-control":
                return (Inconclusive, "Zum gemessenen Raildruck fehlt der zeitlich passende Sollwert.");
            case "mixture":
                Read($"stft{_finding.MetricId[^1]}", $"ltft{_finding.MetricId[^1]}");
                return (Inconclusive, "Der Regelbetrieb ist für diese Bank nicht bestätigt.");
            case "charge":
                return (Inconclusive, "Ruhezeit und elektrische Last sind nicht dokumentiert.");
            case "supply":
                Read("rpm");
                return (Inconclusive, "Eine zeitgleiche unabhängige Batteriespannung fehlt.");
            case "idle":
                Read("load", "voltage");
                return (Inconclusive, "Elektrische Last und Klimabetrieb sind nicht dokumentiert.");
            case "cooling":
                Read("ambient", "load");
                return (Inconclusive, "Für den Warmlaufvergleich fehlen bestätigte Kaltstarts und die Zeit seit Motorstart.");
            case "stand-time" or "thermal":
                Read("ambient");
                return (Inconclusive, "Standzeit und vorherige Betriebsdauer sind nicht dokumentiert.");
            default: return (Inconclusive, "Für diesen Schritt fehlt eine automatische Auswertung.");
        }
    }

    private SignalShift[] Read(params string[] ids) => ids.Select(_signals.Read).ToArray();
    private bool ChangedContext => _samples.Any(s => ContextDiffers(s.Match));

    private (CheckOutcome, string) Conditions()
    {
        string id = _finding.MetricId;
        if (id is "coolant" or "oil" or "iat")
        {
            if (_signals.Read("ambient") is Higher or Lower)
                return (Supports, "Die Außentemperatur weicht von der ersten Aufnahme ab. Die Standzeit bleibt offen.");
            return (Inconclusive, "Standzeit und Zeit seit Motorstart fehlen für den Temperaturvergleich.");
        }

        var channels = new List<string> { "speed", "load" };
        if (id != "rpm" && _finding.Reference.Motion != DrivingMotion.Stationary) channels.Add("rpm");
        if (id is "map" or "maf") channels.Add("baro");
        if (id == "egr-error" || id is "map" or "maf" && Has("egr-cmd")) channels.Add("egr-cmd");
        if (id != "voltage" && Has("ambient")) channels.Add("ambient");
        if (id is not ("map" or "maf" or "egr-error")) channels.Add("coolant");

        var shifts = Read([.. channels]);
        if (shifts.Contains(Mixed)) return (Inconclusive, "Die Betriebsbedingungen ändern sich uneinheitlich.");
        if (shifts.Any(s => s is Higher or Lower))
            return (Supports, "Mindestens eine Vergleichsgröße weicht von der ersten Aufnahme ab. Ihren Einfluss getrennt prüfen.");
        if (shifts.Contains(Unknown) || ChangedContext)
            return (Inconclusive, "Die Vergleichsbedingungen lassen sich nicht vollständig abgleichen.");
        if (id is not ("map" or "maf" or "egr-error"))
            return (Inconclusive, "Die erfassten Bedingungen sind ähnlich. Betriebsmodus oder Nebenverbraucher bleiben offen.");
        return (Contradicts, "Der Unterschied bleibt bei ähnlichen gemessenen Bedingungen bestehen. Weitere Einflüsse bleiben offen.");
    }

    private bool Has(string id) => _samples.Any(s => s.Match.Metrics.Any(m => m.Id == id));

    private (CheckOutcome, string) AirPath()
    {
        var pressure = _signals.Read("map");
        var air = _signals.Read("maf");
        var ambient = _signals.Read("baro");
        if (_samples.Any(s => !s.LowerLoad.Any()))
            return MissingSection("Für die Gegenprobe fehlt bei mindestens einem Treffer dasselbe Manöver mit geringerer Last und gleicher Temperaturklasse.");

        var lower = _samples.SelectMany(s => s.LowerLoad).ToArray();
        var control = _controlSignals = new ManeuverSignals(lower);
        var map = control.Read("map");
        var maf = control.Read("maf");
        var baro = control.Read("baro");
        _control = $"\nGeringere Last · Vergleiche {lower.Length}\n{control.Evidence}";
        if (ChangedContext || ambient != Stable || baro != Stable || lower.Any(ContextDiffers))
            return (Inconclusive, "Umgebungsdruck oder Betriebsbedingungen sind nicht durchgehend vergleichbar.");
        if (pressure != Lower || air != Lower)
            return (Inconclusive, "Druck und Luftmasse sinken bei hoher Last nicht durchgehend gemeinsam.");
        if (map == Stable && maf == Stable)
            return (Supports, "Nur bei hoher Last sinken Druck und Luftmasse gemeinsam. Das passt zu einer Einschränkung des Luftwegs.");
        if (map == Lower && maf == Lower)
            return (Contradicts, "Beide Werte sinken auch bei geringerer Last. Das spricht gegen eine auf hohe Last begrenzte Abweichung.");
        return (Inconclusive, "Die Gegenprobe bei geringerer Last ist unvollständig oder uneinheitlich.");
    }

    private (CheckOutcome, string) AirControl()
    {
        var pressure = _signals.Read("map");
        var air = _signals.Read("maf");
        var ambient = _signals.Read("baro");
        var command = _signals.Read("egr-cmd");
        if (ChangedContext || ambient != Stable || pressure is Mixed or Unknown ||
            air is Mixed or Unknown || command is Mixed or Unknown)
            return (Inconclusive, "Druck, Luftmasse und AGR-Anforderung sind bei ähnlichen Bedingungen nicht durchgehend vergleichbar.");
        if (command == Stable)
            return (Contradicts, "Die AGR-Anforderung bleibt unter der Vergleichsschwelle. Andere Einflüsse auf die Luftmenge bleiben offen.");
        return air is Higher or Lower
            ? (Supports, "Luftmasse und AGR-Anforderung weichen gemeinsam von der ersten Aufnahme ab.")
            : (Inconclusive, "Die veränderte AGR-Anforderung geht nicht mit einer deutlichen Änderung der Luftmasse einher.");
    }

    private (CheckOutcome, string) Egr()
    {
        var command = _signals.Read("egr-cmd");
        var air = _signals.Read("maf");
        if (ChangedContext || command != Stable)
            return (Inconclusive, "Eine durchgehend ähnliche AGR-Anforderung bei vergleichbaren Bedingungen ist nicht belegt.");
        return air switch
        {
            Higher or Lower => (Supports, "Bei ähnlicher AGR-Anforderung ändern sich AGR-Abweichung und Luftmasse gemeinsam."),
            Stable => (Contradicts, "Die Luftmasse bestätigt die gemeldete AGR-Abweichung nicht. Rückmeldung getrennt prüfen."),
            _ => (Inconclusive, "Die Luftmasse fehlt oder zeigt kein einheitliches Muster.")
        };
    }

    private (CheckOutcome, string) Fuel()
    {
        if (_finding.Reference is not { Motion: DrivingMotion.Idle, Temperature: EngineTemperatureState.Warm } ||
            _samples.Any(s => s.WarmDrive.Count == 0))
            return MissingSection("Für die Gegenprobe werden warmer Leerlauf und Fahrt unter Last in denselben Aufnahmen benötigt.");
        var driving = _samples.SelectMany(s => s.WarmDrive).ToArray();
        var control = _controlSignals = new ManeuverSignals(driving);
        var shift = control.Read("fuel-rate");
        _control = $"\nWarme Fahrt unter Last · Vergleiche {driving.Length}\n{control.Evidence}";
        if (ChangedContext || driving.Any(ContextDiffers) || shift != Stable)
            return (Inconclusive, "Ein auf den Leerlauf begrenzter Mehr- oder Minderverbrauch ist nicht eindeutig belegt.");
        return (Supports, "Nur im warmen Leerlauf weicht der Durchfluss ab. Das passt zu einem Einfluss durch Nebenlasten.");
    }

    private bool ContextDiffers(ManeuverMatch pair) => pair.Metrics.Any(m =>
        m.Id != _finding.MetricId && m.Id is ("rpm" or "speed" or "load" or "ambient" or "baro") &&
        !(m.Id == "rpm" && pair.Before!.Motion == DrivingMotion.Stationary) &&
        m.Assessment?.Level != FindingLevel.Normal);

    private (CheckOutcome, string) Pressure(bool environment)
    {
        var baro = environment ? _signals.Read("baro") : Unknown;
        if (_samples.Any(s => s.EngineOff.Count == 0))
            return MissingSection("Es fehlen passende Abschnitte mit 0 1/min für den Druckabgleich.");
        var checks = _samples.SelectMany(s => s.EngineOff).ToArray();
        if (checks.Any(c => c.Reference == null || c.Candidate == null))
            return MissingSection("Bei 0 1/min fehlen gültige Saugrohr- und Umgebungsdruckpaare mit bestätigter gleicher Antwortzeit.");

        var reference = checks.Select(c => c.Reference!).ToArray();
        var other = checks.Select(c => c.Candidate!).ToArray();
        static string Range(PressureRange[] values) => ManeuverSignals.Span(values.Min(v => v.Min), values.Max(v => v.Max));
        _control = $"\nSaugrohrdruck minus Umgebungsdruck bei 0 1/min · Referenz {Range(reference)} kPa, Treffer {Range(other)} kPa";
        if (!reference.All(p => p.Close))
            return (Inconclusive, "Bereits in der ersten Aufnahme ist der Druckabgleich nicht eindeutig.");
        bool close = other.All(p => p.Close);
        bool offset = _finding.Higher ? other.All(p => p.Higher) : other.All(p => p.Lower);
        if (environment)
        {
            if (close && baro == (_finding.Higher ? Higher : Lower))
                return (Supports, "Beide Drücke verschieben sich gleichgerichtet und liegen im Stillstand nahe beieinander.");
            if (offset && baro == Stable)
                return (Contradicts, "Der Umgebungsdruck bleibt ähnlich, der Saugrohrdruck weicht im Stillstand ab.");
        }
        else
        {
            if (close) return (Contradicts, "Die Druckpaare stimmen im Stillstand überein. Das spricht gegen einen bleibenden Versatz.");
            if (offset) return (Supports, "Der gleichgerichtete Druckversatz bleibt bei 0 1/min bestehen. Beide Kanäle unabhängig prüfen.");
        }
        return (Inconclusive, "Die Druckpaare zeigen kein eindeutiges Muster.");
    }

    private (CheckOutcome, string) Reference()
    {
        if (ChangedContext) return (Inconclusive, "Abweichende Betriebsbedingungen erschweren die Beurteilung der ersten Aufnahme.");
        var peers = _samples.Select(s => s.Match).ToArray();
        var values = peers.Select(p => p.Metrics.Single(m => m.Id == _finding.MetricId)).ToArray();
        // Reapply the same matching windows and symmetric thresholds to the peers themselves.
        for (int i = 0; i < peers.Length; i++)
        for (int j = i + 1; j < peers.Length; j++)
        {
            var section = peers[i].After!;
            var metric = values[j] with { Before = values[i].After };
            if (!ManeuverComparison.Comparable(section, peers[j].After!) ||
                ManeuverDiagnostics.Evaluate(metric, section).Level != FindingLevel.Normal)
                return (Inconclusive, "Die Treffer sind untereinander nicht ausreichend ähnlich.");
        }
        if (_finding.Unassessed > 0)
            return MissingSection("Mindestens ein passender Abschnitt enthält keine auswertbare Vergleichsmessung.");
        if (_finding.BelowThreshold > 0)
            return (Inconclusive, "Weitere Aufnahmen ähneln der ersten. Diese hebt sich nicht eindeutig vom Rest ab.");
        if (_samples.Length < 3)
            return MissingSection("Die beiden Treffer ähneln sich. Eine weitere vergleichbare Aufnahme zur Gegenprobe fehlt.");
        return (Supports, "Mindestens drei Treffer stimmen untereinander überein und weichen von der ersten Aufnahme ab. Referenz unabhängig gegenprüfen.");
    }
}
