using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;
using System.Globalization;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// Vehicle history: real standard-data readings are kept locally (no VIN) and the series is checked
// for clearing between visits, odometer drops, recurring codes and on-board tests drifting to their limit.
public sealed partial class MainViewModel
{
    private string _historyStatus = "";
    private VehicleHistoryResult? _vehicleHistory;
    internal EngineKind ProfileEngine => VehicleProfileHints.FromText(HistoryVehicle?.Engine + " " + HistoryVehicle?.Model);
    // Engine for the live analysis: simulated recordings belong to the simulated engine, never to the profile.
    internal (EngineKind Kind, double? Litres, bool? Turbo) LiveEngine(TelemetryRecording? recording)
    {
        string text = recording?.Source == ElmLive.SimulationSource ? ElmLiveLab.EngineText : HistoryVehicle?.Engine + " " + HistoryVehicle?.Model;
        var kind = VehicleProfileHints.FromText(text);
        return (kind, VehicleProfileHints.DisplacementLiters(text), VehicleProfileHints.TurboExpected(text, kind));
    }
    internal Func<string> VehicleHistoryRoot { get; set; } = () => VehicleHistoryStore.Root;
    internal VehicleHistoryStore VehicleHistoryStoreFactory() => VehicleHistoryStore.ForProfile(VehicleHistoryRoot(), HistoryVehicle?.Id);
    public string VehicleHistoryProfileText => HistoryVehicle is { } p
        ? $"Fahrzeugprofil: {p.Display}. Neue Lesungen werden diesem Profil zugeordnet."
        : "Kein Fahrzeugprofil gewählt: Lesungen landen im allgemeinen Verlauf. Unten „Profile / Historie laden“ und ein Profil wählen, um Verläufe je Fahrzeug zu trennen.";

    // Called when the vehicle profile changes: the evaluated history belongs to the previous profile.
    internal void VehicleHistoryProfileChanged()
    {
        _vehicleHistory = null;
        foreach (var n in new[] { nameof(HasVehicleHistory), nameof(VehicleHistoryFindings), nameof(VehicleHistoryVerdict), nameof(VehicleHistoryAccent), nameof(VehicleHistoryRows), nameof(VehicleHistoryTrends), nameof(VehicleHistoryProfileText) }) Notify(n);
        VehicleHistoryStatus = VehicleHistoryCountText();
        NotifyVisit();
    }

    public bool VehicleHistoryAutoSave { get => Preferences.AutoSaveHistory; set { if (value == Preferences.AutoSaveHistory) return; ChangePreferences(Preferences with { AutoSaveHistory = value }); Notify(); } }
    public string VehicleHistoryStatus { get => _historyStatus; set { _historyStatus = value; Notify(); } }
    internal VehicleHistoryResult? VehicleHistoryData => _vehicleHistory;
    public bool HasVehicleHistory => _vehicleHistory != null;
    public ICommand VehicleHistoryEvaluateCommand { get; private set; } = null!;
    public ICommand VehicleHistorySimulateCommand { get; private set; } = null!;
    public IReadOnlyList<LiveFinding> VehicleHistoryFindings => _vehicleHistory?.Findings ?? [];
    public string VehicleHistoryVerdict => _vehicleHistory is { } h ? VehicleHistory.Summary(h).Text : "";
    public Avalonia.Media.IBrush VehicleHistoryAccent => _vehicleHistory is { } h ? VehicleHistory.Summary(h).Level switch
    {
        FindingLevel.Abnormal => Avalonia.Media.Brushes.DarkOrange, FindingLevel.Notice => Avalonia.Media.Brushes.Goldenrod,
        FindingLevel.Normal => Avalonia.Media.Brushes.SeaGreen, _ => Avalonia.Media.Brushes.SlateGray
    } : Avalonia.Media.Brushes.SlateGray;
    public IReadOnlyList<string> VehicleHistoryRows => _vehicleHistory is { } h ? h.Rows.Select(RowText).ToArray() : [];
    public IReadOnlyList<string> VehicleHistoryTrends => _vehicleHistory is { } h ? h.Trends.Select(t =>
        $"{t.Name} · Test {t.Tid}: " + string.Join(" → ", t.MarginPercent.Select(m => m is { } x ? x.ToString("0.#", De) + " %" : "—")) + " · " + t.Text).ToArray() : [];

    private string _dtcLookup = "";
    public string DtcLookup { get => _dtcLookup; set { _dtcLookup = value ?? ""; Notify(); Notify(nameof(DtcLookupResult)); } }
    public string DtcLookupResult => _dtcLookup.Trim().Length == 0 ? $"{DtcCatalog.Count} allgemeine Codes mit eigenem Text. Herstellercodes werden nur eingeordnet, nicht geraten."
        : !DtcCatalog.LooksLikeCode(_dtcLookup) ? SearchText(_dtcLookup)
        : DescribeCode(_dtcLookup);

    private static string DescribeCode(string code)
    {
        var d = DtcCatalog.Lookup(code);
        var guide = DtcGuide.CheckText(d.Code);
        return $"{d.Code} · {d.Title}\n{d.Hint}" + (guide.Length > 0 ? "\n" + guide : "");
    }

    private static string SearchText(string text)
    {
        var hits = DtcCatalog.Search(text);
        return hits.Count == 0 ? "Kein Code mit diesen Wörtern im Katalog. Anderes Wort versuchen oder den Code eingeben."
            : $"{hits.Count}{(hits.Count == 15 ? " oder mehr" : "")} Treffer:\n" + string.Join("\n", hits.Select(h => $"{h.Code} · {h.Title}"));
    }

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private static string RowText(VehicleHistoryRow r)
    {
        string O(double? v, string u) => v is { } x ? x.ToString("#,0.#", De) + u : "—";
        return $"{(r.CapturedUtc is { } t ? t.ToLocalTime().ToString("dd.MM.yyyy", De) : "ohne Datum")}{(r.Simulated ? " (Simulation)" : "")}: " +
            $"{O(r.Odometer, " km")} · {O(r.ClearDistance, " km")} seit Löschen · Leuchte {(r.Mil switch { true => "an", false => "aus", _ => "—" })} · " +
            $"Selbsttests {(r.ReadySupported > 0 ? $"{r.ReadyDone}/{r.ReadySupported}" : "—")} · Mode 06 außerhalb {r.Mode06Fails}" + (r.FreezeDtc is { } ff ? $" · Freeze Frame {ff}" : "");
    }

    private void InitializeVehicleHistory()
    {
        VehicleHistoryEvaluateCommand = new ActionCommand(_ =>
        {
            if (HardwareBusy) return;
            PrepareVisit(VisitOrigin.Experimental);
            EvaluateVehicleHistory();
        });
        VehicleHistorySimulateCommand = new ActionCommand(_ =>
        {
            if (HardwareBusy) return;
            PrepareVisit(VisitOrigin.Example);
            SetVehicleHistory(VehicleHistory.Analyze(VehicleHistoryLab.Series("cleared")));
            VehicleHistoryStatus = "SIMULATION · erfundener Verlauf (P0401 gelöscht und wiedergekommen). Wird nicht gespeichert.";
        });
        VehicleHistoryStatus = VehicleHistoryCountText();
    }

    private string VehicleHistoryCountText()
    {
        try
        {
            var store = VehicleHistoryStoreFactory();
            int n = store.Count;
            return n == 0 ? "Noch keine Lesung im Verlauf. Jede echte Fahrzeugdaten-Lesung wird lokal abgelegt."
                : $"{n} Lesung(en) im Verlauf gespeichert (lokal: {store.Directory}).";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "Verlaufsordner nicht lesbar · " + ex.Message; }
    }

    internal void EvaluateVehicleHistory()
    {
        try
        {
            var (readings, skipped) = VehicleHistoryStoreFactory().LoadAll();
            SetVehicleHistory(VehicleHistory.Analyze(readings));
            VehicleHistoryStatus = $"{readings.Count} Lesung(en) ausgewertet" + (skipped > 0 ? $", {skipped} ungeeignete Datei(en) übersprungen" : "") + ".";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { VehicleHistoryStatus = "Verlauf nicht auswertbar · " + ex.Message; }
    }

    // Called after every successful reading; simulations never enter the store.
    internal void RememberInHistory(VehicleDataSnapshot? data)
    {
        if (data is null || data.Source != ElmVehicleData.Source || !VehicleHistoryAutoSave) { VehicleHistoryStatus = VehicleHistoryCountText(); return; }
        try
        {
            VehicleHistoryStoreFactory().Add(data);
            EvaluateVehicleHistory();
            VehicleHistoryStatus = "Lesung im Verlauf abgelegt. " + VehicleHistoryStatus;
            RefreshGarage();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { VehicleHistoryStatus = "Nicht im Verlauf abgelegt · " + ex.Message; }
    }

    private void SetVehicleHistory(VehicleHistoryResult r)
    {
        _vehicleHistory = r;
        foreach (var n in new[] { nameof(HasVehicleHistory), nameof(VehicleHistoryFindings), nameof(VehicleHistoryVerdict), nameof(VehicleHistoryAccent), nameof(VehicleHistoryRows), nameof(VehicleHistoryTrends) }) Notify(n);
        NotifyVisit();
    }
}

public partial class MainWindow
{
    private async void SaveHistoryReport_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.VehicleHistoryData is not { } h) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Fahrzeugverlauf speichern", SuggestedFileName = $"OBDetektiv-Verlauf-{DateTime.Now:yyyy-MM-dd}.html",
                DefaultExtension = "html", FileTypeChoices = [new FilePickerFileType("HTML-Bericht") { Patterns = ["*.html"] }], ShowOverwritePrompt = false
            });
            if (file == null) return;
            var path = file.TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich.");
            OfflineEvidenceFiles.SaveHtml(path, VehicleHistory.RenderHtml(h, vm.VisitVehicle.Trim(), DateTimeOffset.Now));
            vm.VehicleHistoryStatus = "Gespeichert: " + path;
        }
        catch (Exception ex) { vm.VehicleHistoryStatus = "Nicht gespeichert · " + ex.Message; }
    }
}
