using Avalonia.Media;
using OBDetektiv.Core;
using System.Globalization;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// Thermostat check on top of the current recording: cold-start warm-up, sensor plausibility, regulation
// when warm, overheating and the fault codes of the last real ELM fault read. Evaluation only; the
// measurement itself is the normal live recording with the thermostat preset.
public sealed partial class MainViewModel
{
    public const int ThermostatSamples = 180, ThermostatInterval = 10;
    private string _thermostatAmbient = "";
    private TelemetryRecording? _thermostatSimFor;
    private IReadOnlyList<string>? _thermostatSimCodes;

    public ICommand ThermostatPresetCommand { get; private set; } = null!;
    public ICommand ThermostatDrivePresetCommand { get; private set; } = null!;
    public ICommand ThermostatSimulateOkCommand { get; private set; } = null!;
    public ICommand ThermostatSimulateOpenCommand { get; private set; } = null!;

    public string ThermostatAmbient
    {
        get => _thermostatAmbient;
        set { _thermostatAmbient = value ?? ""; Notify(); NotifyThermostat(); }
    }

    private double? AmbientValue(out string? error)
    {
        error = null;
        var text = _thermostatAmbient.Trim().Replace(',', '.');
        if (text.Length == 0) return null;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v is >= -40 and <= 50) return v;
        error = "Außentemperatur bitte als Zahl zwischen −40 und 50 eingeben.";
        return null;
    }

    // Codes only from a real fault read, and only for a real or imported recording; simulations carry their own.
    private IReadOnlyList<string>? ThermostatCodes(out string info)
    {
        if (_recording is { } r && ReferenceEquals(r, _thermostatSimFor))
        {
            info = "Fehlerspeicher: simulierte Codes " + (_thermostatSimCodes is { Count: > 0 } c ? string.Join(", ", c) : "(keine)") + ".";
            return _thermostatSimCodes;
        }
        if (_recording?.Source is "simulation" or ElmLive.SimulationSource)
        {
            info = "Fehlerspeicher: bei Demo-Daten nicht einbezogen.";
            return null;
        }
        if (ElmFaultSnapshot is { Report: { } report } fault)
        {
            var codes = report.Codes.Concat((fault.Additional ?? []).Where(m => m.Report != null).SelectMany(m => m.Report!.Codes))
                .Distinct(StringComparer.Ordinal).ToArray();
            string when = fault.CapturedUtc is { } t ? $" vom {t.ToLocalTime():dd.MM.yyyy HH:mm}" : "";
            info = $"Fehlerspeicher{when} einbezogen: " + (codes.Length > 0 ? string.Join(", ", codes) : "keine Codes") + ".";
            return codes;
        }
        info = "Fehlerspeicher noch nicht gelesen. Für eine vollständige Bewertung zuerst auf der Übersicht „Fehlerspeicher auslesen“.";
        return null;
    }

    private ThermostatResult? Thermostat
    {
        get
        {
            if (_recording is null) return null;
            try { return ThermostatAnalysis.Analyze(_recording, new(AmbientValue(out _), ThermostatCodes(out _))); }
            catch (InvalidDataException) { return null; }
        }
    }

    public string ThermostatHeadline => Thermostat?.Headline ?? "Noch keine Messung";
    public string ThermostatExplanation => Thermostat is { } t ? t.Explanation
        : "Thermostat-Test einstellen, kalt starten und im Leerlauf messen. Die Bewertung erscheint hier automatisch.";
    public string ThermostatMilestones => Thermostat is { Milestones.Count: > 0 } t ? "Warmlauf: " + t.MilestoneText : "";
    public IReadOnlyList<LiveFinding> ThermostatFindings => Thermostat?.Findings ?? [];
    public IReadOnlyList<string> ThermostatRemedies => Thermostat?.Remedies ?? ThermostatAnalysis.Remedies(ThermostatVerdict.NotAssessable);
    public string ThermostatLimits => Thermostat is { } t ? string.Join("\n", t.Limits) : "";
    public string ThermostatInputInfo
    {
        get
        {
            _ = ThermostatCodes(out var codes);
            _ = AmbientValue(out var error);
            return error is null ? codes : error + "\n" + codes;
        }
    }
    public IBrush ThermostatAccent => Thermostat?.Verdict switch
    {
        ThermostatVerdict.NoFinding => Brushes.SeaGreen,
        ThermostatVerdict.Borderline => Brushes.Goldenrod,
        ThermostatVerdict.StuckOpenSuspected or ThermostatVerdict.SensorSuspected => Brushes.DarkOrange,
        ThermostatVerdict.Overheating => Brushes.Firebrick,
        _ => Brushes.SlateGray
    };

    private void InitializeThermostat()
    {
        ThermostatPresetCommand = new ActionCommand(_ =>
        {
            if (!HardwareIdle) return;
            ElmLiveDrive = false;
            ElmLiveSamples = ThermostatSamples;
            ElmLiveInterval = ThermostatInterval;
            ElmLiveStatus = "Thermostat-Test eingestellt: 180 Messungen alle 10 s (30 min). Motor muss kalt sein (mindestens 6 h Standzeit). Heizung und Gebläse aus, dann Motor starten und Messung starten.";
        });
        ThermostatDrivePresetCommand = new ActionCommand(_ =>
        {
            if (!HardwareIdle) return;
            ElmLiveDrive = true;
            ElmLiveSamples = 300;
            ElmLiveInterval = 5;
            ElmLiveStatus = "Thermostat-Fahrtest eingestellt: 300 Messungen alle 5 s (25 min), Aufzeichnung während der Fahrt. Motor kalt. Im Stand Adapter wählen, bestätigen und starten, Laptop verstauen, dann kalt losfahren, möglichst Landstraße oder Autobahn. Nach der Fahrt im Stand auswerten und speichern.";
        });
        ThermostatSimulateOkCommand = new ActionCommand(_ => SimulateThermostat("thermostat-ok", [], "Thermostat in Ordnung"));
        ThermostatSimulateOpenCommand = new ActionCommand(_ => SimulateThermostat("thermostat-open-oil", ["P0128"], "Thermostat hängt offen (mit Öltemperatur)"));
    }

    private void SimulateThermostat(string scenario, IReadOnlyList<string> codes, string title)
    {
        if (!HardwareIdle) return;
        var trial = ElmLiveLab.Run(scenario);
        _thermostatSimFor = trial.Result.Recording;
        _thermostatSimCodes = codes;
        ShowElmLive(trial.Result, $"SIMULATION · Beispiel „{title}“ mit erfundenen Werten. Nur zum Ausprobieren der Thermostat-Auswertung.");
    }

    private void NotifyThermostat()
    {
        foreach (var n in new[] { nameof(ThermostatHeadline), nameof(ThermostatExplanation), nameof(ThermostatMilestones), nameof(ThermostatFindings),
                     nameof(ThermostatRemedies), nameof(ThermostatLimits), nameof(ThermostatInputInfo), nameof(ThermostatAccent) })
            Notify(n);
        NotifyVisit();
    }
}
