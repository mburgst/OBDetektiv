using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// Battery and start test: adapter voltage only, sampled fast while the user starts the engine.
public sealed partial class MainViewModel
{
    private bool _batteryConsent;
    private string _batteryStatus = "Noch kein Test. Ablauf: Zündung aus, Häkchen setzen, Test starten, dann innerhalb von 10 Sekunden den Motor anlassen.";
    internal VisitBattery? Battery => ActiveVisit.Battery;
    public const int BatterySeconds = 30;

    public ICommand BatteryCommand { get; private set; } = null!;
    public ICommand BatterySimulateCommand { get; private set; } = null!;
    public bool BatteryConsent
    {
        get => _batteryConsent;
        set { _batteryConsent = value && CanConfirmElmLive; Notify(); Notify(nameof(CanRunBattery)); }
    }
    public bool CanRunBattery => CanConfirmElmLive && _batteryConsent;
    public string BatteryStatus { get => _batteryStatus; private set { _batteryStatus = value; Notify(); } }
    private IReadOnlyList<LiveFinding> _batteryHistory = [];
    private string _batteryHistoryStatus = "";
    internal string BatteryHistoryPath() => BatteryHistory.PathFor(HistoryVehicle?.Id);
    public IReadOnlyList<LiveFinding> BatteryHistoryFindings => _batteryHistory;
    public string BatteryHistoryStatus { get => _batteryHistoryStatus; private set { _batteryHistoryStatus = value; Notify(); } }

    private void RememberBattery(ElmBatteryResult result)
    {
        try
        {
            var record = VehicleHistoryAutoSave && result.Trace.Samples.FirstOrDefault()?.Exchange.ReceivedUtc is { } captured
                ? BatteryHistory.FromResult(result, captured, AmbientValue(out _)) : null;
            var path = BatteryHistoryPath();
            var list = record is null ? BatteryHistory.Load(path) : BatteryHistory.Append(path, record);
            _batteryHistory = BatteryHistory.Analyze(list);
            BatteryHistoryStatus = (record is null ? (VehicleHistoryAutoSave ? "Test nicht im Verlauf abgelegt (Messzeit oder Werte fehlen). " : "Automatisches Speichern ist aus. ") : "Test im lokalen Batterie-Verlauf abgelegt. ") + $"{list.Count} Test(s) gespeichert.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { BatteryHistoryStatus = "Batterie-Verlauf nicht verfügbar · " + ex.Message; }
        Notify(nameof(BatteryHistoryFindings));
    }

    public IReadOnlyList<LiveFinding> BatteryFindings => Battery?.Findings ?? [];
    public IReadOnlyList<double> BatteryCurve => Battery?.Points.Select(p => p.Volts).ToArray() ?? [];
    public string BatterySummary => Battery is { } b && b.Points.Count > 0
        ? $"{b.Points.Count} Werte · min {b.Points.Min(p => p.Volts).ToString("0.00", German)} V · max {b.Points.Max(p => p.Volts).ToString("0.00", German)} V" : "";

    private IReadOnlyList<BatteryRecord> ReloadBattery()
    {
        _batteryHistory = [];
        IReadOnlyList<BatteryRecord> saved = [];
        try
        {
            saved = BatteryHistory.Load(BatteryHistoryPath());
            _batteryHistory = saved.Count > 0 ? BatteryHistory.Analyze(saved) : [];
            _batteryHistoryStatus = saved.Count == 0 ? "Noch kein Starttest gespeichert." : $"{saved.Count} Starttest(s) im lokalen Verlauf.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { _batteryHistoryStatus = "Batterie-Verlauf nicht lesbar · " + ex.Message; }
        Notify(nameof(BatteryHistoryFindings));
        Notify(nameof(BatteryHistoryStatus));
        return saved;
    }

    private void InitializeBattery()
    {
        BatteryCommand = new ActionCommand(async _ => await RunBattery());
        BatterySimulateCommand = new ActionCommand(_ =>
        {
            if (!HardwareIdle) return;
            ShowBattery(ElmBatteryLab.Run("weak").Result, "SIMULATION · erfundene Werte einer schwachen Batterie.");
        });
    }

    private async Task RunBattery()
    {
        if (!CanRunBattery) return;
        var selected = SelectedElmPort!;
        PrepareVisit(VisitOrigin.Experimental);
        ResetElmSelection();
        BatteryConsent = false;
        NotifyElmLive();
        BeginHardware();
        BatteryStatus = "Test läuft 30 Sekunden · JETZT den Motor anlassen (innerhalb von 10 s) und laufen lassen.";
        bool awaitingClose = false;
        try
        {
            var arch = ElmArchitecture(WorkerRoot);
            if (!OperatingSystem.IsWindows() || arch == null)
                throw new IOException("Windows-Worker fehlt. Bitte das vollständige Windows-Paket verwenden.");
            var path = Path.Combine(WorkerRoot, "probe-" + arch, "OBDetektiv.Cli.exe");
            await _worker.CheckAsync(path, arch, HardwareToken, requireElm: true, requireElmData: true);
            string[] request = ["_elm-battery-worker", selected.Port, "--internal-worker", selected.Binding,
                BatterySeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), "--confirm-stationary", "--confirm-start-test"];
            awaitingClose = true;
            var response = await RunHardwareWorker(path, request, TimeSpan.FromSeconds(ElmBatteryTest.WorkerSeconds(BatterySeconds)));
            HardwareToken.ThrowIfCancellationRequested();
            if (response.ExitCode != 0) throw new IOException(response.Error.Trim());
            var result = ElmBatteryTest.ParseWorker(response.Output, selected, BatterySeconds);
            awaitingClose = false;
            if (result.Trace.Adapter is { Opened: true, Closed: false }) LockHardware();
            ShowBattery(result, null);
        }
        catch (Exception ex)
        {
            if (awaitingClose) LockHardware();
            HandleHardwareFailure(ex);
            BatteryStatus = "Abgebrochen · " + HardwareOperationInfo;
        }
        finally { EndHardware(); NotifyElmLive(); Notify(nameof(CanRunBattery)); }
    }

    private void ShowBattery(ElmBatteryResult result, string? label)
    {
        if (label != null) PrepareVisit(VisitOrigin.Example);
        if (result.Points.Count > 0) { ActiveVisit.Battery = VisitBattery.From(result); EditVisit(); }
        BatteryStatus = (label != null ? label + "\n" : "") + result.Message;
        if (label == null) RememberBattery(result);
        else { _batteryHistory = BatteryHistory.Analyze(BatteryHistory.Example()); BatteryHistoryStatus = "SIMULATION · erfundener Verlauf über fünf Tests (Batterie wird schwächer). Wird nicht gespeichert."; Notify(nameof(BatteryHistoryFindings)); }
        foreach (var n in new[] { nameof(BatteryFindings), nameof(BatteryCurve), nameof(BatterySummary) }) Notify(n);
        NotifyVisit();
    }
}
