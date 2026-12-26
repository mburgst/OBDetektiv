using Avalonia.Platform.Storage;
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

    // A built-in thermostat scenario carries its own codes. Independent examples and imports stay separate.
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
        if (_recording is { } recording && ElmFaultSnapshot is { Report: not null } fault)
        {
            var codes = RecordingImported ? null : VisitReport.CodesForRecording(recording, FaultSections, ElmFaultSimulated);
            if (codes is null)
            {
                info = "Fehlerspeicher nicht einbezogen. Die Zuordnung fehlt oder die Lesung ist unvollständig.";
                return null;
            }
            string when = fault.CapturedUtc is { } t ? $" vom {t.ToLocalTime():dd.MM.yyyy HH:mm}" : "";
            info = $"Fehlerspeicher{when} einbezogen: " + (codes.Count > 0 ? string.Join(", ", codes) : "keine Codes") + ".";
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
        ApplyDtcCheckCommand = new ActionCommand(p => ApplyDtcCheck(p as string));
        ThermostatCompareExampleCommand = new ActionCommand(_ =>
        {
            var before = ElmLiveLab.Run("thermostat-open").Result.Recording!;
            var after = ElmLiveLab.Run("thermostat-ok").Result.Recording!;
            // Both synthetic fixtures use the same fixed clock. The second sample visit is the next day.
            ShowThermostatComparison(before, after with
            {
                Frames = after.Frames.Select(f => f with { CapturedAt = f.CapturedAt.AddDays(1) }).ToArray()
            });
        });
    }

    public ICommand ApplyDtcCheckCommand { get; private set; } = null!;

    // Sets up the check that fits a fault code and opens its page. Nothing is started: the person
    // still selects the adapter, confirms the conditions and starts the measurement.
    internal void ApplyDtcCheck(string? id)
    {
        if (!HardwareIdle || id is null) return;
        switch (id)
        {
            case "thermostat-stand": ThermostatPresetCommand.Execute(null); Page = 6; break;
            case "drive-full-load":
                ElmLiveDrive = true; ElmLiveExtended = true; ElmLiveSamples = 60; ElmLiveInterval = 2;
                ElmLiveStatus = "Volllastfahrt eingestellt: 60 Messungen alle 2 s mit erweiterten Werten, Aufzeichnung während der Fahrt. Motor warm. Im Stand Adapter wählen, bestätigen und starten, dann losfahren und einmal zügig im 3. oder 4. Gang beschleunigen, wo das sicher und erlaubt ist. Unterwegs nichts bedienen.";
                Page = 6; break;
            case "idle-extended":
                ElmLiveDrive = false; ElmLiveExtended = true; ElmLiveSamples = 30; ElmLiveInterval = 2;
                ElmLiveStatus = "Leerlauf mit erweiterten Werten eingestellt: 30 Messungen alle 2 s. Motor warm, Leerlauf, Verbraucher aus.";
                Page = 6; break;
            case "battery": Page = 6; break;
            case "cruise": Page = 2; break;
            case "vehicle-data": Page = 3; break;
        }
    }

    // Before/after comparison of two thermostat tests (e.g. around a thermostat replacement).
    public ICommand ThermostatCompareExampleCommand { get; private set; } = null!;
    private ThermostatComparisonResult? _thermostatCompare;
    private string _thermostatCompareStatus = "";
    public string ThermostatCompareHeadline => _thermostatCompare is { } c ? c.ChangeText + " · " + c.Headline : _thermostatCompareStatus;
    public string ThermostatCompareExplanation => _thermostatCompare?.Explanation ?? "";
    public IReadOnlyList<ThermostatCompareRow> ThermostatCompareRows => _thermostatCompare?.Rows ?? [];
    public string ThermostatCompareCaveats => _thermostatCompare is { Caveats.Count: > 0 } c ? string.Join("\n", c.Caveats) : "";
    public bool ThermostatCompareVisible => _thermostatCompare is not null;

    internal void ShowThermostatComparison(TelemetryRecording before, TelemetryRecording after)
    {
        try { _thermostatCompare = ThermostatComparison.Compare(before, after); _thermostatCompareStatus = ""; }
        catch (InvalidDataException ex) { _thermostatCompare = null; _thermostatCompareStatus = "Vergleich nicht möglich: " + ex.Message; }
        NotifyThermostatCompare();
    }

    internal void ShowThermostatCompareError(string message) { _thermostatCompare = null; _thermostatCompareStatus = message; NotifyThermostatCompare(); }

    internal TelemetryRecording? CurrentRecording => _recording;

    private void NotifyThermostatCompare()
    {
        foreach (var n in new[] { nameof(ThermostatCompareHeadline), nameof(ThermostatCompareExplanation), nameof(ThermostatCompareRows), nameof(ThermostatCompareCaveats), nameof(ThermostatCompareVisible) })
            Notify(n);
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

public partial class MainWindow
{
    private async void CompareThermostat_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        if (vm.CurrentRecording is not { } current) { vm.ShowThermostatCompareError("Erst die neue Messung aufzeichnen oder laden, dann mit der früheren vergleichen."); return; }
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "Frühere Messung (JSON) wählen", AllowMultiple = false,
                FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Messung (JSON)") { Patterns = ["*.json"] }] });
            if (files.Count == 0) return;
            var path = files[0].TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich.");
            var before = await Task.Run(() => Telemetry.Load(path));
            vm.ShowThermostatComparison(before, current);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { vm.ShowThermostatCompareError("Vergleich nicht möglich: " + ex.Message); }
    }
}
