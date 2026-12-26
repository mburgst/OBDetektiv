using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Globalization;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// Standard vehicle data over the GD101 in ELM327 mode: readiness, all offered values, freeze frame,
// on-board test results and control unit ids. Stationary, one consent per run, supervisor re-decodes.
public sealed partial class MainViewModel
{
    private bool _vehicleDataConsent;
    private string _vehicleDataStatus = "Noch nicht gelesen. Zuerst den GD101 suchen und auswählen.";
    internal VehicleDataSnapshot? VehicleData => ActiveVisit.Data;

    private IReadOnlyList<LiveFinding> _vehicleCompare = [];
    private string _vehicleFileStatus = "";
    public IReadOnlyList<LiveFinding> VehicleDataComparison { get => _vehicleCompare; set { _vehicleCompare = value; Notify(); } }
    public string VehicleFileStatus { get => _vehicleFileStatus; set { _vehicleFileStatus = value; Notify(); } }
    public bool HasVehicleData => VehicleData != null;
    public string ReadinessGuideText => VehicleData is { } g ? ReadinessGuide.Build(g).Text + "\n\n" + string.Join("\n", ReadinessGuide.Limits) : "";
    public string VehicleDataVerdict => VehicleData is { } d ? VehicleDataAnalysis.UsedCarVerdict(d).Text : "";
    public Avalonia.Media.IBrush VehicleDataAccent => VehicleData is { } d ? VehicleDataAnalysis.UsedCarVerdict(d).Level switch
    {
        FindingLevel.Abnormal => Avalonia.Media.Brushes.DarkOrange, FindingLevel.Notice => Avalonia.Media.Brushes.Goldenrod, _ => Avalonia.Media.Brushes.SeaGreen
    } : Avalonia.Media.Brushes.SlateGray;
    public ICommand VehicleDataCommand { get; private set; } = null!;
    public ICommand VehicleDataSimulateCommand { get; private set; } = null!;
    public bool VehicleDataConsent
    {
        get => _vehicleDataConsent;
        set { _vehicleDataConsent = value && CanConfirmElmLive; Notify(); Notify(nameof(CanReadVehicleData)); }
    }
    public bool CanReadVehicleData => CanConfirmElmLive && _vehicleDataConsent;
    public string VehicleDataStatus { get => _vehicleDataStatus; private set { _vehicleDataStatus = value; Notify(); } }
    public IReadOnlyList<LiveFinding> VehicleDataFindings => VehicleData is { } d
        ? (HistoryVehicle is { } p && VehicleProfileHints.ProfileMatch(p.Label, p.Engine + " " + p.Model, d) is { } match ? [match, .. VehicleDataAnalysis.Analyze(d)] : VehicleDataAnalysis.Analyze(d))
        : [];
    public IReadOnlyList<string> VehicleDataValues => VehicleData is { } d
        ? d.Values.Where(v => v.Key is not ("readiness" or "ff-dtc")).Select(Line).ToArray() : [];
    public string VehicleDataExtra
    {
        get
        {
            if (VehicleData is not { } d) return "";
            var parts = new List<string>();
            if (d.Tests.Count > 0)
                parts.Add("Bordprüfungen:\n" + string.Join("\n", d.Tests.Select(t =>
                    $"  {t.Name} · Test {t.Tid}: {t.Value.ToString(CultureInfo.InvariantCulture)} (Grenzen {t.Min.ToString(CultureInfo.InvariantCulture)}–{t.Max.ToString(CultureInfo.InvariantCulture)}) · " +
                    (t.Passed switch { true => "in Ordnung", false => "AUSSERHALB", null => "Zählerwert" }))));
            if (d.NotAnswered.Count > 0) parts.Add("Nicht gelesen:\n  " + string.Join("\n  ", d.NotAnswered));
            return string.Join("\n\n", parts);
        }
    }

    private static string Line(DataValue v) =>
        v.Text is { } t && v.Value is null ? $"{v.Label}: {t}"
        : v.Text is { } t2 ? $"{v.Label}: {t2}"
        : $"{v.Label}: {v.Value!.Value.ToString("0.##", CultureInfo.GetCultureInfo("de-DE"))} {v.Unit}".TrimEnd();

    private void InitializeVehicleData()
    {
        VehicleDataCommand = new ActionCommand(async _ => await RunVehicleData());
        VehicleDataSimulateCommand = new ActionCommand(_ =>
        {
            if (!HardwareIdle) return;
            ShowVehicleData(ElmDataLab.Run("mil-on").Result, "SIMULATION · erfundene Antworten (Motorkontrollleuchte an, P0128). Nur zum Ausprobieren der Anzeige.");
        });
    }

    private async Task RunVehicleData()
    {
        if (!CanReadVehicleData) return;
        var selected = SelectedElmPort!;
        PrepareVisit(VisitOrigin.Experimental);
        ResetElmSelection();
        VehicleDataConsent = false;
        NotifyElmLive();
        BeginHardware();
        VehicleDataStatus = "Lese Fahrzeugdaten · etwa 1–2 Minuten. Fahrzeug nicht bewegen.";
        bool awaitingClose = false;
        try
        {
            var arch = ElmArchitecture(WorkerRoot);
            if (!OperatingSystem.IsWindows() || arch == null)
                throw new IOException("Windows-Worker fehlt. Bitte das vollständige Windows-Paket verwenden.");
            var path = Path.Combine(WorkerRoot, "probe-" + arch, "OBDetektiv.Cli.exe");
            await WorkerCompatibility.CheckAsync(path, arch, HardwareToken, requireElm: true, requireElmData: true);
            string[] request = ["_elm-data-worker", selected.Port, "--internal-worker", selected.Binding, "--confirm-stationary-stable", "--confirm-standard-read"];
            awaitingClose = true;
            var response = await RunHardwareWorker(path, request, TimeSpan.FromSeconds(ElmVehicleData.WorkerSeconds));
            HardwareToken.ThrowIfCancellationRequested();
            if (response.ExitCode != 0) throw new IOException(response.Error.Trim());
            var result = ElmVehicleData.ParseWorker(response.Output, selected);
            awaitingClose = false;
            if (result.Trace.Adapter is { Opened: true, Closed: false }) LockHardware();
            ShowVehicleData(result, null);
        }
        catch (Exception ex)
        {
            if (awaitingClose) LockHardware();
            HandleHardwareFailure(ex);
            VehicleDataStatus = "Abgebrochen · " + HardwareOperationInfo + " Keine Daten übernommen.";
        }
        finally { EndHardware(); NotifyElmLive(); Notify(nameof(CanReadVehicleData)); }
    }

    private void ShowVehicleData(ElmDataResult result, string? label)
    {
        if (label != null) PrepareVisit(VisitOrigin.Example);
        if (result.Data != null)
        {
            ActiveVisit.Data = result.Data;
            EditVisit();
        }
        string head = result.State == "ok" ? result.Message : result.Data != null ? result.Message : result.Message + " Keine Daten übernommen.";
        VehicleDataStatus = (label != null ? label + "\n" : "") + head;
        VehicleDataComparison = [];
        VehicleFileStatus = "";
        if (label == null) RememberInHistory(result.Data);
        NotifyVehicleData();
        NotifyVisit();
    }

    private void NotifyVehicleData()
    {
        foreach (var n in new[] { nameof(VehicleDataFindings), nameof(VehicleDataValues), nameof(VehicleDataExtra), nameof(HasVehicleData), nameof(VehicleDataVerdict), nameof(VehicleDataAccent), nameof(ReadinessGuideText) }) Notify(n);
    }
}

public partial class MainWindow
{
    private static readonly FilePickerFileType VehicleJson = new("Fahrzeugdaten JSON") { Patterns = ["*.json"] };

    private async void SaveVehicleData_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.VehicleData is not { } data) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new() { Title = "Fahrzeugdaten privat speichern", SuggestedFileName = $"OBDetektiv-Fahrzeugdaten-{DateTime.Now:yyyy-MM-dd}.json", DefaultExtension = "json", FileTypeChoices = [VehicleJson], ShowOverwritePrompt = true });
            if (file == null) return;
            VehicleDataFile.SaveNew(file.TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich."), data);
            vm.VehicleFileStatus = "Gespeichert. Nach einer Reparatur erneut lesen und mit dieser Datei vergleichen.";
        }
        catch (Exception ex) { vm.VehicleFileStatus = "Nicht gespeichert · " + ex.Message; }
    }

    private async void CompareVehicleData_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.VehicleData is not { } now) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "Frühere Fahrzeugdaten öffnen", AllowMultiple = false, FileTypeFilter = [VehicleJson] });
            if (files.Count == 0) return;
            var before = VehicleDataFile.Load(files[0].TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich."));
            vm.VehicleDataComparison = VehicleDataFile.Compare(before, now);
            vm.VehicleFileStatus = "Vergleich: frühere Datei (vorher) mit der aktuellen Lesung (nachher).";
        }
        catch (Exception ex) { vm.VehicleFileStatus = "Kein Vergleich · " + ex.Message; }
    }
}
