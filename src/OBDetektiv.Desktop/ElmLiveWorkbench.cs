using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// Live values over the GD101 in ELM327 mode. Same rules as the fault read: one explicit consent per run,
// the selection is consumed, the supervisor decodes the raw answers again, a stop is never shown as zero.
public sealed partial class MainViewModel
{
    private bool _elmLiveConsent, _elmLiveDrive, _elmLiveExtended = true;
    public bool ElmLiveExtended
    {
        get => _elmLiveExtended;
        set { if (!HardwareIdle) return; _elmLiveExtended = value; ElmLiveConsent = false; Notify(); Notify(nameof(ElmLiveDuration)); }
    }
    // The extended set needs at least 2 s between samples; at 1 s only the basic values are read.
    private ElmLivePlan CurrentElmLivePlan => new(_elmLiveSamples, _elmLiveInterval, _elmLiveExtended && _elmLiveInterval >= 2);
    public bool ElmLiveDrive
    {
        get => _elmLiveDrive;
        set { if (!HardwareIdle) return; _elmLiveDrive = value; ElmLiveConsent = false; Notify(); Notify(nameof(ElmLiveConsentText)); }
    }
    public string ElmLiveConsentText => _elmLiveDrive
        ? "Aufzeichnung während der Fahrt: Ich starte sie jetzt im Stand. Der Laptop liegt sicher verstaut, der Fahrer bedient ihn während der Fahrt nicht. Gespeichert oder abgebrochen wird erst wieder im Stand. Kein anderes Diagnoseprogramm geöffnet. Ich erlaube die Adapterprüfung, einmal PID 00 und die gewählte Zahl lesender Standard-OBD-Abfragen an 7E0."
        : "Fahrzeug steht gesichert (Handbremse, P bzw. Leerlauf). Zündung an oder Motor im Leerlauf. Kein anderes Diagnoseprogramm geöffnet. Ich erlaube die Adapterprüfung, einmal PID 00 und die gewählte Zahl lesender Standard-OBD-Abfragen an 7E0.";
    private int _elmLiveSamples = 60, _elmLiveInterval = 2;
    private string _elmLiveStatus = "Noch keine Live-Messung. Zuerst den GD101 suchen und auswählen.";
    private ElmLiveResult? _elmLiveResult;

    public IReadOnlyList<int> ElmLiveSampleOptions { get; } = [10, 30, 60, 120, 180, 300];
    public IReadOnlyList<int> ElmLiveIntervalOptions { get; } = [1, 2, 5, 10];
    public int ElmLiveSamples
    {
        get => _elmLiveSamples;
        set { if (!HardwareIdle || !ElmLiveSampleOptions.Contains(value)) return; _elmLiveSamples = value; ElmLiveConsent = false; Notify(); Notify(nameof(ElmLiveDuration)); }
    }
    public int ElmLiveInterval
    {
        get => _elmLiveInterval;
        set { if (!HardwareIdle || !ElmLiveIntervalOptions.Contains(value)) return; _elmLiveInterval = value; ElmLiveConsent = false; Notify(); Notify(nameof(ElmLiveDuration)); }
    }
    public string ElmLiveDuration
    {
        get
        {
            var plan = CurrentElmLivePlan;
            var d = plan.Duration;
            string text = d.TotalMinutes >= 1 ? $"Dauer etwa {Math.Ceiling(d.TotalMinutes)} min" : $"Dauer etwa {d.TotalSeconds:0} s";
            return _elmLiveExtended && !plan.Extended ? text + " · bei 1 s nur Grundwerte" : text;
        }
    }
    public bool CanConfirmElmLive => HardwareIdle && !SupplyStopped && !_elmFaultStopped && _elmPort != null && ElmPorts.Contains(_elmPort);
    public bool ElmLiveConsent
    {
        get => _elmLiveConsent;
        set { _elmLiveConsent = value && CanConfirmElmLive; Notify(); Notify(nameof(CanReadElmLive)); }
    }
    public bool CanReadElmLive => CanConfirmElmLive && ElmLiveConsent;
    public string ElmLiveStatus { get => _elmLiveStatus; private set { _elmLiveStatus = value; Notify(); } }
    public string ElmLiveSupport => _elmLiveResult is { } r && (r.Supported.Length + r.Unsupported.Length) > 0
        ? $"Unterstützt: {LiveNames(r.Supported)}" + (r.Unsupported.Length > 0 ? $"\nNicht unterstützt: {LiveNames(r.Unsupported)}" : "")
        : "";

    public ICommand ElmLiveDiscoverCommand { get; private set; } = null!;
    public ICommand ElmLiveCommand { get; private set; } = null!;
    public ICommand ElmLiveSimulateCommand { get; private set; } = null!;

    internal static string LiveNames(string[] keys) =>
        string.Join(", ", keys.Select(k => ObdMode01.Find(k)?.Label ?? k));

    private void InitializeElmLive()
    {
        ElmLiveDiscoverCommand = new ActionCommand(async _ =>
        {
            if (!HardwareIdle) return;
            if (ConnectionIndex != 1) ConnectionIndex = 1;
            await RunElm(false);
            NotifyElmLive();
            ElmLiveStatus = ElmPorts.Count == 0 ? ElmStatus : "GD101 gefunden. Anschluss auswählen, Bedingungen bestätigen und Messung starten.";
        });
        ElmLiveCommand = new ActionCommand(async _ => await RunElmLive());
        ElmLiveSimulateCommand = new ActionCommand(p =>
        {
            if (!HardwareIdle) return;
            string scenario = p as string is { Length: > 0 } chosen && ElmLiveLab.Names.Contains(chosen) ? chosen : "cold-start";
            var trial = ElmLiveLab.Run(scenario);
            string what = ElmLiveLab.Scenarios.Single(c => c.Id == scenario).Description;
            ShowElmLive(trial.Result, $"SIMULATION · {what}. Erfundene Antworten eines {ElmLiveLab.EngineText}, nur zum Ausprobieren der Anzeige.");
        });
        InitializeThermostat();
        InitializeVehicleData();
        InitializeVehicleHistory();
        InitializeFaultHistory();
        InitializeGarage();
        InitializeLocalData();
        InitializeBattery();
    }

    private void NotifyElmLive()
    {
        Notify(nameof(CanConfirmElmLive));
        VehicleDataConsent = false;
        BatteryConsent = false;
        ElmLiveConsent = false;
    }

    private async Task RunElmLive()
    {
        if (!CanReadElmLive) return;
        var selected = SelectedElmPort!;
        var plan = CurrentElmLivePlan;
        bool drive = _elmLiveDrive;
        PrepareVisit(VisitOrigin.Experimental);
        ResetElmSelection(); // Each live attempt consumes binding and consent.
        NotifyElmLive();
        BeginHardware();
        ElmLiveStatus = drive
            ? $"Fahrtaufzeichnung läuft · {plan.Samples} Messungen alle {plan.IntervalSeconds} s ({ElmLiveDuration}). Während der Fahrt nichts bedienen. Ergebnis erst im Stand ansehen und speichern."
            : $"Messung läuft · {plan.Samples} Messungen alle {plan.IntervalSeconds} s ({ElmLiveDuration}). Fahrzeug nicht bewegen.";
        bool awaitingClose = false;
        try
        {
            var arch = ElmArchitecture(WorkerRoot);
            if (!OperatingSystem.IsWindows() || arch == null)
                throw new IOException("Windows-Worker fehlt. Bitte das vollständige Windows-Paket verwenden.");
            var path = Path.Combine(WorkerRoot, "probe-" + arch, "OBDetektiv.Cli.exe");
            await _worker.CheckAsync(path, arch, HardwareToken, requireElm: true, requireElmLive: true, requireElmLiveExtended: plan.Extended);
            string[] request = ["_elm-live-worker", selected.Port, "--internal-worker", selected.Binding,
                plan.Samples.ToString(System.Globalization.CultureInfo.InvariantCulture),
                plan.IntervalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                drive ? ElmLive.DriveConsent : "--confirm-stationary-stable", "--confirm-mode01", .. (plan.Extended ? new[] { "--extended-values" } : [])];
            awaitingClose = true;
            var response = await RunHardwareWorker(path, request, TimeSpan.FromSeconds(ElmLive.WorkerSeconds(plan)));
            HardwareToken.ThrowIfCancellationRequested();
            if (response.ExitCode != 0) throw new IOException(response.Error.Trim());
            var result = ElmLive.ParseWorker(response.Output, selected, plan);
            awaitingClose = false;
            if (result.Trace.Adapter is { Opened: true, Closed: false }) LockHardware();
            ShowElmLive(result, null);
        }
        catch (Exception ex)
        {
            if (awaitingClose) LockHardware();
            HandleHardwareFailure(ex);
            ElmLiveStatus = "Abgebrochen · " + HardwareOperationInfo + " Keine Messwerte übernommen.";
        }
        finally { EndHardware(); NotifyElmLive(); }
    }

    private void ShowElmLive(ElmLiveResult result, string? label, IReadOnlyList<string>? scenarioCodes = null)
    {
        if (label != null) PrepareVisit(VisitOrigin.Example);
        _elmLiveResult = result;
        Notify(nameof(ElmLiveSupport));
        string volts = result.SecondVoltage is { } v ? $" Versorgung {SupplyReplay.Voltage(v)}." : "";
        if (result.Recording is { } recording)
        {
            _timer.Stop();
            _recording = recording;
            ActiveVisit.ScenarioCodes = scenarioCodes;
            _replaying = false;
            UpdateTelemetry();
            TelemetryStatus = label ?? $"Live-Messung über ELM327 · {recording.Frames.Count} Messungen · Fahrzeugidentität nicht geprüft.";
        }
        string head = result.State == "ok" ? result.Message
            : result.CompleteSamples > 0 ? $"{result.Message} Die {result.CompleteSamples} vollständigen Messungen sind übernommen."
            : $"{result.Message} Keine Messwerte übernommen.";
        ElmLiveStatus = (label != null ? label + "\n" : "") + head + volts;
    }
}
