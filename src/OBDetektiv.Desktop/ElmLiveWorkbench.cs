using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// Live values over the GD101 in ELM327 mode. Same rules as the fault read: one explicit consent per run,
// the selection is consumed, the supervisor decodes the raw answers again, a stop is never shown as zero.
public sealed partial class MainViewModel
{
    private bool _elmLiveConsent;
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
            var d = new ElmLivePlan(_elmLiveSamples, _elmLiveInterval).Duration;
            return d.TotalMinutes >= 1 ? $"Dauer etwa {Math.Ceiling(d.TotalMinutes)} min" : $"Dauer etwa {d.TotalSeconds:0} s";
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
        ? $"Unterstützt: {Names(r.Supported)}" + (r.Unsupported.Length > 0 ? $"\nNicht unterstützt: {Names(r.Unsupported)}" : "")
        : "";

    public ICommand ElmLiveDiscoverCommand { get; private set; } = null!;
    public ICommand ElmLiveCommand { get; private set; } = null!;
    public ICommand ElmLiveSimulateCommand { get; private set; } = null!;

    private static string Names(string[] keys) =>
        string.Join(", ", keys.Select(k => ObdMode01.Pids.Single(p => p.Key == k).Label));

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
        ElmLiveSimulateCommand = new ActionCommand(_ =>
        {
            if (!HardwareIdle) return;
            var trial = ElmLiveLab.Run("cold-start");
            ShowElmLive(trial.Result, "SIMULATION · erfundene Antworten eines Kaltstarts. Nur zum Ausprobieren der Anzeige.");
        });
        InitializeThermostat();
    }

    private void NotifyElmLive()
    {
        Notify(nameof(CanConfirmElmLive));
        ElmLiveConsent = false;
    }

    private async Task RunElmLive()
    {
        if (!CanReadElmLive) return;
        var selected = SelectedElmPort!;
        var plan = new ElmLivePlan(_elmLiveSamples, _elmLiveInterval);
        ResetElmSelection(); // Each live attempt consumes binding and consent.
        NotifyElmLive();
        BeginHardware();
        ElmLiveStatus = $"Messung läuft · {plan.Samples} Messungen alle {plan.IntervalSeconds} s ({ElmLiveDuration}). Fahrzeug nicht bewegen.";
        bool awaitingClose = false;
        try
        {
            var arch = ElmArchitecture(WorkerRoot);
            if (!OperatingSystem.IsWindows() || arch == null)
                throw new IOException("Windows-Worker fehlt. Bitte das vollständige Windows-Paket verwenden.");
            var path = Path.Combine(WorkerRoot, "probe-" + arch, "OBDetektiv.Cli.exe");
            await WorkerCompatibility.CheckAsync(path, arch, HardwareToken, requireElm: true, requireElmLive: true);
            string[] request = ["_elm-live-worker", selected.Port, "--internal-worker", selected.Binding,
                plan.Samples.ToString(System.Globalization.CultureInfo.InvariantCulture),
                plan.IntervalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--confirm-stationary-stable", "--confirm-mode01"];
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

    private void ShowElmLive(ElmLiveResult result, string? label)
    {
        _elmLiveResult = result;
        Notify(nameof(ElmLiveSupport));
        string volts = result.SecondVoltage is { } v ? $" Versorgung {SupplyReplay.Voltage(v)}." : "";
        if (result.Recording is { } recording)
        {
            _timer.Stop();
            _recording = recording;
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
