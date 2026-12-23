using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;
using System.Globalization;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// "My vehicle": the selected profile at a glance (last readings, open codes, battery, maintenance),
// local maintenance reminders and one chronological list of everything stored for the vehicle.
public sealed partial class MainViewModel
{
    private static readonly CultureInfo GarageDe = CultureInfo.GetCultureInfo("de-DE");
    private IReadOnlyList<ServiceRow> _serviceRows = [];
    private string _serviceStatus = "", _serviceKm = "";
    private int? _odometerFromReading;
    private IReadOnlyList<TimelineRow> _timeline = [];
    private IReadOnlyList<string> _garageLines = [];
    internal Func<string?, string> ServicePlanPath { get; set; } = ServicePlan.PathFor;
    private string? _serviceProfile;
    internal bool ServiceDirty { get; set; }

    public IReadOnlyList<ServiceRow> ServiceRows { get => _serviceRows; private set { _serviceRows = value; Notify(); } }
    public string ServiceStatus { get => _serviceStatus; set { _serviceStatus = value; Notify(); } }
    public string ServiceKm { get => _serviceKm; set { _serviceKm = value ?? ""; Notify(); RefreshServiceStates(); } }
    public string ServiceKmHint => _odometerFromReading is { } km
        ? $"Aus der letzten Fahrzeugdaten-Lesung: {km.ToString("#,0", GarageDe)} km. Du kannst den Wert überschreiben."
        : "Das Steuergerät hat keinen Kilometerstand geliefert (PID A6 bieten viele Fahrzeuge nicht an). Bitte vom Tacho eintragen.";
    public IReadOnlyList<TimelineRow> TimelineRows { get => _timeline; private set { _timeline = value; Notify(); Notify(nameof(HasTimeline)); } }
    public bool HasTimeline => _timeline.Count > 0;
    public string GarageTitle => HistoryVehicle is { } p ? p.Display : "Noch kein Fahrzeugprofil gewählt";
    public string GarageSubtitle => HistoryVehicle is { } p ? $"{p.Engine} · {p.Transmission}".Trim(' ', '·') : "Unter Fahrzeughistorie ein Profil anlegen oder wählen. Dann werden Lesungen, Verlauf und Wartung je Fahrzeug getrennt.";
    public IReadOnlyList<string> GarageLines { get => _garageLines; private set { _garageLines = value; Notify(); } }
    public ICommand ServiceSaveCommand { get; private set; } = null!;
    public ICommand ServiceDoneCommand { get; private set; } = null!;
    public ICommand ServiceAddCommand { get; private set; } = null!;
    public ICommand ServiceRemoveCommand { get; private set; } = null!;
    public ICommand TimelineRefreshCommand { get; private set; } = null!;

    private void InitializeGarage()
    {
        ServiceSaveCommand = new ActionCommand(_ => SaveServicePlan());
        ServiceDoneCommand = new ActionCommand(p => { if (p is ServiceRow r) MarkServiceDone(r); });
        ServiceAddCommand = new ActionCommand(_ => { ServiceDirty = true; ServiceRows = [.. ServiceRows, new ServiceRow(this) { Name = "Neuer Eintrag" }]; RefreshServiceStates(); });
        ServiceRemoveCommand = new ActionCommand(p => { if (p is ServiceRow r) { ServiceDirty = true; ServiceRows = ServiceRows.Where(x => x != r).ToArray(); RefreshServiceStates(); ServiceStatus = "Entfernt. Zum Übernehmen speichern."; } });
        TimelineRefreshCommand = new ActionCommand(_ => RefreshGarage());
        RefreshGarage();
    }

    // Reloads everything for the selected profile: mileage, maintenance plan, timeline and the overview card.
    internal void RefreshGarage()
    {
        IReadOnlyList<VehicleDataSnapshot> readings = []; IReadOnlyList<FaultReading> faults = []; IReadOnlyList<BatteryRecord> battery = [];
        try { readings = VehicleHistoryStoreFactory().LoadAll().Readings; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        try { faults = FaultHistoryStoreFactory().LoadAll().Readings; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        try { battery = BatteryHistory.Load(BatteryHistoryPath()); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
        _odometerFromReading = readings.Select(r => VehicleHistory.Row(r).Odometer).LastOrDefault(o => o is not null) is { } od ? (int)Math.Round(od) : null;
        _serviceKm = _odometerFromReading?.ToString(CultureInfo.InvariantCulture) ?? "";
        Notify(nameof(ServiceKm)); Notify(nameof(ServiceKmHint));
        // Unsaved edits of the same profile survive a refresh; only a profile change reloads the plan.
        if (ServiceDirty && _serviceProfile == HistoryVehicle?.Id) { RefreshServiceStates(); ServiceStatus = "Nicht gespeicherte Änderungen. Bitte „Wartungsplan speichern“."; }
        else try
        {
            if (ServiceDirty) ServiceStatus = "";
            ServiceDirty = false; _serviceProfile = HistoryVehicle?.Id;
            ServiceRows = ServicePlan.Load(ServicePlanPath(HistoryVehicle?.Id)).Select(i => ServiceRow.From(this, i)).ToArray();
            ServiceStatus = File.Exists(ServicePlanPath(HistoryVehicle?.Id)) ? "" : "Beispielwerte. Intervalle bitte aus dem Serviceheft übernehmen und speichern.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { ServiceRows = []; ServiceStatus = "Wartungsplan nicht lesbar · " + ex.Message; }
        if (!ServiceDirty) RefreshServiceStates();

        var own = new List<TimelineEvent>();
        try
        {
            if (HistoryVehicle is { } p)
                foreach (var e in _history.Entries(p.Id, 200))
                    own.Add(new(e.CapturedAt, e.Kind == "maintenance" ? "Wartung" : "Archiv", e.Title, e.MileageKm is { } km ? $"{km.ToString("#,0", GarageDe)} km" : e.Kind, FindingLevel.NotAssessable));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or System.Data.Common.DbException) { }
        _timelineEvents = VehicleTimeline.Build(readings, faults, battery, own);
        TimelineRows = _timelineEvents.Select(e => new TimelineRow(VehicleTimeline.DateText(e.When), e.Kind, e.Title, e.Detail, GarageBrush(e.Level))).ToArray();

        var lines = new List<string>();
        if (readings.LastOrDefault() is { CapturedUtc: { } t } last)
            lines.Add($"Letzte Fahrzeugdaten: {VehicleTimeline.DateText(t)}" + (VehicleHistory.Row(last).Odometer is { } km ? $", {km.ToString("#,0", GarageDe)} km" : ""));
        else lines.Add("Noch keine Fahrzeugdaten-Lesung gespeichert.");
        if (faults.LastOrDefault() is { } lf)
        {
            var codes = lf.Sets.Where(s => s.Read).SelectMany(s => s.Codes).Distinct().ToArray();
            lines.Add($"Fehlerspeicher {VehicleTimeline.DateText(lf.CapturedUtc)}: " + (codes.Length == 0 ? "keine Codes" : string.Join(", ", codes)));
        }
        else lines.Add("Fehlerspeicher noch nicht gelesen.");
        if (battery.LastOrDefault() is { } lb) lines.Add($"Batterie {VehicleTimeline.DateText(lb.CapturedUtc)}: Ruhespannung {lb.Rest.ToString("0.00", GarageDe)} V");
        GarageLines = lines;
        Notify(nameof(GarageTitle)); Notify(nameof(GarageSubtitle)); Notify(nameof(GarageServiceLines));
    }

    private int? CurrentKm() => int.TryParse(_serviceKm.Replace(".", "").Replace(" ", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var km) ? km : null;

    internal void RefreshServiceStates()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        foreach (var r in _serviceRows) r.Update(r.TryItem(out _) is { } item ? ServicePlan.Due(item, CurrentKm(), today) : null);
        Notify(nameof(GarageServiceLines));
    }

    private IReadOnlyList<TimelineEvent> _timelineEvents = [];
    internal IReadOnlyList<ServiceDue> ServiceDues() => _serviceRows.Select(r => r.Due).OfType<ServiceDue>().ToArray();
    private static string Clip(string s) => s.Length > VisitReport.MaxVehicle ? s[..VisitReport.MaxVehicle] : s;
    private string _fileStatus = "";
    public string VehicleDossierStatus { get => _fileStatus; set { _fileStatus = value; Notify(); } }
    // The vehicle file of the selected profile as one HTML page.
    public string VehicleFileHtml(DateTimeOffset createdLocal) => VehicleFileReport.Render(Clip(HistoryVehicle?.Display ?? ""), createdLocal,
        ServiceDues(), _timelineEvents, VehicleHistoryData, FaultHistoryData);

    public IReadOnlyList<string> GarageServiceLines
    {
        get
        {
            var due = _serviceRows.Select(r => r.Due).OfType<ServiceDue>().Where(d => d.State is ServiceState.Overdue or ServiceState.Soon).ToArray();
            if (due.Length > 0) return due.Select(d => $"{d.Item.Name}: {ServicePlan.Label(d.State)}, {d.Text}").ToArray();
            int known = _serviceRows.Count(r => r.Due is { State: ServiceState.Ok });
            return known == 0 ? ["Noch nichts eingetragen. Im Wartungsplan erfassen, wann Ölwechsel, HU und Co. zuletzt gemacht wurden."]
                : [$"Nichts überfällig oder bald fällig ({known} von {_serviceRows.Count} Einträgen mit Datum oder Kilometerstand)."];
        }
    }

    private void SaveServicePlan()
    {
        try
        {
            var items = new List<ServiceItem>();
            foreach (var r in _serviceRows) { if (r.TryItem(out var error) is not { } item) { ServiceStatus = $"Nicht gespeichert · {r.Name}: {error}"; return; } items.Add(item); }
            ServicePlan.Save(ServicePlanPath(HistoryVehicle?.Id), ServicePlan.Validate(items));
            ServiceDirty = false; _serviceProfile = HistoryVehicle?.Id;
            ServiceStatus = "Wartungsplan gespeichert (lokal" + (HistoryVehicle is { } p ? $", Profil {p.Label}" : "") + ").";
            RefreshServiceStates();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { ServiceStatus = "Nicht gespeichert · " + ex.Message; }
    }

    private void MarkServiceDone(ServiceRow r)
    {
        r.LastDate = DateTime.Today.ToString("dd.MM.yyyy", GarageDe);
        if (CurrentKm() is { } km) r.LastKm = km.ToString(CultureInfo.InvariantCulture);
        RefreshServiceStates();
        SaveServicePlan();
    }

    private static Avalonia.Media.IBrush GarageBrush(FindingLevel level) => level switch
    {
        FindingLevel.Abnormal => Avalonia.Media.Brushes.DarkOrange, FindingLevel.Notice => Avalonia.Media.Brushes.Goldenrod,
        FindingLevel.Normal => Avalonia.Media.Brushes.SeaGreen, _ => Avalonia.Media.Brushes.SlateGray
    };
}

public sealed record TimelineRow(string When, string Kind, string Title, string Detail, Avalonia.Media.IBrush Accent);

// One editable line of the maintenance plan.
public sealed class ServiceRow(MainViewModel owner) : System.ComponentModel.INotifyPropertyChanged
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    private string _name = "", _intervalKm = "", _intervalMonths = "", _lastDate = "", _lastKm = "", _state = "", _text = "";
    private Avalonia.Media.IBrush _accent = Avalonia.Media.Brushes.SlateGray;
    public ServiceDue? Due { get; private set; }
    private void Set(ref string field, string value, string name, bool refresh = true)
    {
        if (field == value) return; field = value ?? ""; PropertyChanged?.Invoke(this, new(name));
        if (refresh) { owner.ServiceDirty = true; owner.RefreshServiceStates(); }
    }
    public string Name { get => _name; set => Set(ref _name, value, nameof(Name)); }
    public string IntervalKm { get => _intervalKm; set => Set(ref _intervalKm, value, nameof(IntervalKm)); }
    public string IntervalMonths { get => _intervalMonths; set => Set(ref _intervalMonths, value, nameof(IntervalMonths)); }
    public string LastDate { get => _lastDate; set => Set(ref _lastDate, value, nameof(LastDate)); }
    public string LastKm { get => _lastKm; set => Set(ref _lastKm, value, nameof(LastKm)); }
    public string State { get => _state; private set => Set(ref _state, value, nameof(State), false); }
    public string Text { get => _text; private set => Set(ref _text, value, nameof(Text), false); }
    public Avalonia.Media.IBrush Accent { get => _accent; private set { _accent = value; PropertyChanged?.Invoke(this, new(nameof(Accent))); } }

    public static ServiceRow From(MainViewModel owner, ServiceItem i) => new(owner)
    {
        _name = i.Name, _intervalKm = i.IntervalKm?.ToString(CultureInfo.InvariantCulture) ?? "", _intervalMonths = i.IntervalMonths?.ToString(CultureInfo.InvariantCulture) ?? "",
        _lastDate = i.LastDate?.ToString("dd.MM.yyyy", De) ?? "", _lastKm = i.LastKm?.ToString(CultureInfo.InvariantCulture) ?? ""
    };

    public ServiceItem? TryItem(out string error)
    {
        error = "";
        static bool Int(string s, out int? v) { v = null; s = s.Replace(".", "").Replace(" ", "").Trim(); if (s.Length == 0) return true; if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) { v = n; return true; } return false; }
        if (_name.Trim().Length == 0) { error = "Name fehlt."; return null; }
        if (!Int(_intervalKm, out var ik)) { error = "Intervall km ist keine Zahl."; return null; }
        if (!Int(_intervalMonths, out var im)) { error = "Intervall Monate ist keine Zahl."; return null; }
        if (!Int(_lastKm, out var lk)) { error = "Kilometerstand ist keine Zahl."; return null; }
        DateOnly? ld = null;
        if (_lastDate.Trim().Length > 0)
        {
            if (!DateOnly.TryParseExact(_lastDate.Trim(), ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"], De, DateTimeStyles.None, out var d)) { error = "Datum bitte als TT.MM.JJJJ."; return null; }
            ld = d;
        }
        try { return ServicePlan.Validate([new ServiceItem(_name.Trim(), ik, im, ld, lk)])[0]; }
        catch (InvalidDataException ex) { error = ex.Message; return null; }
    }

    internal void Update(ServiceDue? due)
    {
        Due = due;
        if (due is null) { State = "Eingabe prüfen"; Text = TryItem(out var e) is null ? e : ""; Accent = Avalonia.Media.Brushes.SlateGray; return; }
        State = ServicePlan.Label(due.State); Text = due.Text;
        Accent = due.State switch { ServiceState.Overdue => Avalonia.Media.Brushes.Crimson, ServiceState.Soon => Avalonia.Media.Brushes.DarkOrange, ServiceState.Ok => Avalonia.Media.Brushes.SeaGreen, _ => Avalonia.Media.Brushes.SlateGray };
    }
}

public partial class MainWindow
{
    // From the overview card to the maintenance plan on the history page.
    private void OpenService_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.Page = 10;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Jump_Click(sender, e), Avalonia.Threading.DispatcherPriority.Loaded);
    }
}

public sealed partial class MainViewModel
{
    public string ServicePlanPathForSmoke() => ServicePlanPath(HistoryVehicle?.Id);
}

// Done-state of the four overview steps for this visit.
public partial class MainWindow
{
    private async void SaveVehicleFile_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        try
        {
            var html = vm.VehicleFileHtml(DateTimeOffset.Now);
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Fahrzeugakte speichern", SuggestedFileName = $"OBDetektiv-Fahrzeugakte-{DateTime.Now:yyyy-MM-dd}.html",
                DefaultExtension = "html", FileTypeChoices = [new FilePickerFileType("HTML-Akte") { Patterns = ["*.html"] }], ShowOverwritePrompt = true
            });
            if (file == null) return;
            var path = file.TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich.");
            await File.WriteAllTextAsync(path, html, new System.Text.UTF8Encoding(false));
            vm.VehicleDossierStatus = "Gespeichert: " + path + ". Enthält keine Fahrgestellnummer; vor dem Weitergeben trotzdem prüfen.";
        }
        catch (Exception ex) { vm.VehicleDossierStatus = "Nicht gespeichert · " + ex.Message; }
    }
}

public sealed partial class MainViewModel
{
    private DateTimeOffset? _visitSaved;
    private static string Clock(DateTimeOffset? t) => t is { } x ? " um " + x.ToLocalTime().ToString("HH:mm", GarageDe) : "";
    public string StepAdapterState => ElmSnapshot is { } r
        ? (r.Source == ElmLive.SimulationSource || r.Source.Contains("simulation", StringComparison.OrdinalIgnoreCase) ? "◐ nur Beispiel" : r.Opened ? "✓ geprüft" : "✗ nicht erreicht")
        : "○ noch offen";
    public string StepFaultsState
    {
        get
        {
            var parts = new List<string>();
            if (ElmFaultSnapshot is { Report: not null } f) parts.Add(ElmFaultSimulated ? "Fehlerspeicher (Beispiel)" : "Fehlerspeicher" + Clock(f.CapturedUtc));
            if (VehicleData is { } d) parts.Add(d.Source == ElmVehicleData.SimulationSource ? "Fahrzeugdaten (Beispiel)" : "Fahrzeugdaten" + Clock(d.CapturedUtc));
            return parts.Count == 0 ? "○ noch offen" : "✓ " + string.Join(", ", parts);
        }
    }
    public string StepLiveState
    {
        get
        {
            var parts = new List<string>();
            if (_recording is { } rec) parts.Add(rec.Source is "simulation" or ElmLive.SimulationSource ? "Messung (Beispiel)" : $"Messung, {rec.Frames.Count} Werte");
            if (Battery is { } b) parts.Add(b.Source == ElmBatteryTest.SimulationSource ? "Batterietest (Beispiel)" : "Batterietest");
            return parts.Count == 0 ? "○ noch offen" : "✓ " + string.Join(", ", parts);
        }
    }
    public string StepReportState => _visitSaved is { } t ? "✓ gespeichert" + Clock(t) : "○ noch offen";
    public void MarkVisitSaved() { _visitSaved = DateTimeOffset.Now; Notify(nameof(StepReportState)); }
    internal void NotifySteps() { foreach (var n in new[] { nameof(StepAdapterState), nameof(StepFaultsState), nameof(StepLiveState), nameof(StepReportState) }) Notify(n); }
}
