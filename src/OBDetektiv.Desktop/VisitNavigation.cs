using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private readonly VisitWorkspace _visits = new();
    private bool _refreshingVisits;
    public IReadOnlyList<VisitSession> VisitChoices => _visits.Choices;
    // Drop the picker's old selection before replacing its list. The active visit stays valid throughout.
    public VisitSession? SelectedVisit
    {
        get => _refreshingVisits ? null : ActiveVisit;
        set { if (!_refreshingVisits && value != null) ActiveVisit = value; }
    }

    public VisitSession ActiveVisit
    {
        get => _visits.Current;
        set
        {
            if (value is null || value == ActiveVisit || value.ProfileId != HistoryVehicle?.Id ||
                HardwareBusy || !VisitChoices.Contains(value)) return;
            OpenVisit(value);
        }
    }

    public string VisitHeading => (HistoryVehicle?.Label ?? "Nicht zugeordnet") + " · " + ActiveVisit.Context.Summary;
    public ICommand NewVisitCommand { get; private set; } = null!;
    public ICommand ClearProfileCommand { get; private set; } = null!;

    private void InitializeVisitCommands()
    {
        InitializeVisitStorage();
        NewVisitCommand = new ActionCommand(_ => { if (!HardwareBusy) OpenVisit(create: true); });
        ClearProfileCommand = new ActionCommand(_ => { if (!HardwareBusy) HistoryVehicle = null; });
    }

    private void PrepareVisit(VisitOrigin origin)
    {
        if (ActiveVisit.Origin == origin && origin != VisitOrigin.Import) return;
        if (ActiveVisit.Origin != VisitOrigin.Empty) OpenVisit(create: true);
        ActiveVisit.Origin = origin;
        NotifyVisitSelection();
    }

    private void NotifyVisitSelection()
    {
        _refreshingVisits = true;
        try
        {
            Notify(nameof(SelectedVisit));
            Notify(nameof(VisitChoices));
        }
        finally { _refreshingVisits = false; }
        Notify(nameof(SelectedVisit));
        Notify(nameof(ActiveVisit));
        Notify(nameof(VisitHeading));
        Notify(nameof(VisitStorageStatus));
    }

    private void OpenVisit(VisitSession? choice = null, bool create = false)
    {
        VersionHistory = null;
        _timer.Stop();
        _captureClock.Stop();
        _replayClock.Stop();
        _replaying = false;
        _visits.Open(HistoryVehicle, choice, create);
        TrackActiveVisit();
        ClearMonitor();
        ResetElmSelection();
        if (!HardwareBusy) InvalidateHardware();
        ConfirmHardware = false;
        ConfirmCycle = false;
        LogConfirmed = false;
        LocalDataDeleteArmed = false;
        _elmLiveResult = null;
        Notify(nameof(ElmLiveSupport));
        VehicleHistoryProfileChanged();
        FaultHistoryProfileChanged();
        ReloadBattery();
        VehicleDataComparison = [];
        ShowThermostatCompareError("");
        VisitStorageMessage = VisitStatus = WorkshopCopyStatus = VehicleFileStatus = LocalDataStatus = "";
        BatteryStatus = Battery?.Message ?? "Kein Starttest in diesem Termin.";
        VehicleDataStatus = VehicleData?.Source ?? "Keine Fahrzeugdaten in diesem Termin.";
        ElmLiveStatus = TelemetryStatus = TelemetrySource;
        NotifyVisitSelection();
        foreach (var name in new[] { nameof(ReferenceConditionsText), nameof(ReferenceReasonText), nameof(ReferenceStatus), nameof(VisitNotes), nameof(VisitVehicle), nameof(VisitVinHint), nameof(ThermostatAmbient),
            nameof(BatteryFindings), nameof(BatteryCurve), nameof(BatterySummary), nameof(LocalDataText) }) Notify(name);
        NotifyVehicleData();
        UpdateTelemetry();
    }

    private void EditVisit()
    {
        VersionHistory = null;
        ActiveVisit.MarkEdited();
        if (!HardwareBusy) _visitSaves.Request(ActiveVisit);
        Notify(nameof(VisitStorageStatus));
        VisitStatus = "";
        Notify(nameof(StepReportState));
    }
}
