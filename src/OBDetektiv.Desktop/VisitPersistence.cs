using System.Windows.Input;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    internal enum VisitOperation { Save, Open, Recover, Versions, RestoreVersion }

    internal static string VisitFailure(VisitOperation operation) => operation switch
    {
        VisitOperation.Save => "Termin nicht gespeichert",
        VisitOperation.Versions => "Versionshistorie nicht verfügbar",
        VisitOperation.RestoreVersion => "Stand nicht wiederhergestellt",
        _ => "Termin nicht geöffnet"
    };

    private VisitSaveQueue _visitSaves = null!;
    private VisitVersionsViewModel? _versionHistory;
    private bool _restoringVisitVersion;
    private Task _visitOperation = Task.CompletedTask;
    private Task _closingSettings = Task.CompletedTask;
    private Task SettingsSaved => VersionHistory?.Recurrences.SettingsSaved ?? _closingSettings;
    private VisitIndex? _selectedSavedVisit;
    private bool _visitStorageBusy;
    private string _visitStorageMessage = "";

    public ICommand SaveVisitCommand { get; private set; } = null!;
    public ICommand OpenSavedVisitCommand { get; private set; } = null!;
    public ICommand ShowVisitVersionsCommand { get; private set; } = null!;
    public ICommand RestoreVisitVersionCommand { get; private set; } = null!;
    public ICommand CloseVisitVersionsCommand { get; private set; } = null!;
    public VisitVersionsViewModel? VersionHistory
    {
        get => _versionHistory;
        private set
        {
            if (_versionHistory == value) return;
            if (_versionHistory?.Recurrences is { } review)
            {
                review.Close();
                _closingSettings = FinishSettingsAsync(review);
            }
            _versionHistory = value;
            Notify();
            Notify(nameof(ShowingVisitVersions));
        }
    }
    private async Task FinishSettingsAsync(VisitRecurrencesViewModel review)
    {
        await review.SettingsSaved;
        if (review.SettingsError.Length > 0) VisitStorageMessage = review.SettingsError;
    }

    public bool ShowingVisitVersions => VersionHistory != null;
    public bool RestoringVisitVersion
    {
        get => _restoringVisitVersion;
        private set { _restoringVisitVersion = value; Notify(); }
    }

    public IReadOnlyList<VisitIndex> SavedVisits { get; private set; } = [];
    public VisitIndex? SelectedSavedVisit
    {
        get => _selectedSavedVisit;
        set
        {
            _selectedSavedVisit = value;
            Notify();
            Notify(nameof(CanOpenSavedVisit));
        }
    }

    public bool VisitStorageBusy
    {
        get => _visitStorageBusy;
        private set
        {
            _visitStorageBusy = value;
            Notify();
            Notify(nameof(CanOpenSavedVisit));
        }
    }
    public string VisitSaveWarning => _visits.Unsaved.FirstOrDefault(v => v.SaveError != null) is { } failed
        ? $"Termin {failed.Id.ToString("N")[..8]} konnte nicht gespeichert werden. {failed.SaveError}"
        : VersionHistory?.Recurrences.SettingsError ?? "";

    public bool CanOpenSavedVisit => !VisitStorageBusy && SelectedSavedVisit != null;
    public string VisitStorageMessage
    {
        get => _visitStorageMessage;
        private set { _visitStorageMessage = value; Notify(); }
    }
    public string VisitStorageStatus
    {
        get
        {
            string status = ActiveVisit.Persisted is { } saved
                ? $"Stand {saved.Revision} · gespeichert am {saved.SavedUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss}"
                : "Noch nicht als Termin gespeichert";
            if (ActiveVisit.SaveError != null) return status + " · Speichern fehlgeschlagen";
            return ActiveVisit.IsDirty ? status + " · Änderungen werden gesichert …" : status;
        }
    }

    private void InitializeVisitStorage()
    {
        _visitSaves = new VisitSaveQueue(_history.SaveVisit, VisitSaveCompleted);
        SaveVisitCommand = new ActionCommand(_ => StartVisitOperation(VisitOperation.Save));
        OpenSavedVisitCommand = new ActionCommand(_ => StartVisitOperation(VisitOperation.Open));
        RestoreVisitCommand = new ActionCommand(_ => StartVisitOperation(VisitOperation.Recover));
        ShowVisitVersionsCommand = new ActionCommand(_ => StartVisitOperation(VisitOperation.Versions));
        RestoreVisitVersionCommand = new ActionCommand(_ => StartVisitOperation(VisitOperation.RestoreVersion));
        CloseVisitVersionsCommand = new ActionCommand(_ => VersionHistory = null);
        DismissVisitRecoveryCommand = new ActionCommand(_ => { if (!VisitStorageBusy) DismissVisitRecovery(); });
    }

    private void RefreshSavedVisits()
    {
        var selection = SelectedSavedVisit?.Id;
        try
        {
            SavedVisits = _history.Visits(HistoryVehicle?.Id);
            VisitStorageMessage = "";
        }
        catch (Exception ex)
        {
            SavedVisits = [];
            VisitStorageMessage = "Terminliste nicht verfügbar · " + ex.Message;
        }
        SelectSavedVisit(selection);
    }

    private void SelectSavedVisit(Guid? selection)
    {
        Notify(nameof(SavedVisits));
        SelectedSavedVisit = SavedVisits.FirstOrDefault(v => v.Id == selection) ?? SavedVisits.FirstOrDefault();
    }

    private void VisitSaveCompleted(VisitSession visit)
    {
        TrackActiveVisit(visit);
        Notify(nameof(VisitStorageStatus));
        Notify(nameof(VisitSaveWarning));
        if (visit.SaveError != null || visit.ProfileId != HistoryVehicle?.Id || visit.Persisted is not { } index) return;

        // Updating the list must not redirect an open command to a different visit.
        var selection = SelectedSavedVisit?.Id;
        SavedVisits = [index, .. SavedVisits.Where(v => v.Id != index.Id)];
        SelectSavedVisit(selection);
    }

    private void ScheduleUnsavedVisits()
    {
        foreach (var visit in _visits.Unsaved) _visitSaves.Request(visit);
    }

    internal bool HasPendingVisitChanges => VisitStorageBusy || !_visitSaves.Completion.IsCompleted || _visits.Unsaved.Any() ||
        !SettingsSaved.IsCompleted || VersionHistory?.Recurrences.SettingsError.Length > 0;

    internal async Task FlushVisitsForCloseAsync()
    {
        _timer.Stop();
        await _visitOperation;
        await SettingsSaved;
        ScheduleUnsavedVisits();
        await _visitSaves.Completion;
    }

    private void StartVisitOperation(VisitOperation operation)
    {
        if (VisitStorageBusy || !HardwareIdle) return;
        _visitOperation = StoreVisitAsync(operation);
    }

    private async Task StoreVisitAsync(VisitOperation operation)
    {
        VisitStorageBusy = true;
        VisitStorageMessage = operation switch
        {
            VisitOperation.Save => "Termin wird gespeichert …",
            VisitOperation.Versions => "Versionshistorie wird geladen …",
            VisitOperation.RestoreVersion => "Stand wird wiederhergestellt …",
            _ => "Termin wird geöffnet …"
        };
        try
        {
            if (operation == VisitOperation.Versions) await ShowVisitVersionsAsync();
            else if (operation == VisitOperation.RestoreVersion) await RestoreVisitVersionAsync();
            else if (operation == VisitOperation.Save)
            {
                var current = ActiveVisit;
                _visitSaves.Request(current);
                await _visitSaves.Completion;
                VisitStorageMessage = "";
                if (ActiveVisit == current && current.SaveError == null) SelectSavedVisit(current.Id);
            }
            else await ResumeVisitAsync(recovering: operation == VisitOperation.Recover);
        }
        catch (Exception ex)
        {
            VisitStorageMessage = VisitFailure(operation) + " · " + ex.Message;
            if (operation == VisitOperation.Recover) VisitRecoveryError = VisitStorageMessage;
        }
        finally { VisitStorageBusy = false; }
    }

    private async Task ShowVisitVersionsAsync()
    {
        VersionHistory = null;
        var current = ActiveVisit;
        await _closingSettings;
        await _visitSaves.Completion;
        if (current != ActiveVisit || current.Persisted is not { } index || current.IsDirty || current.SaveError != null)
            throw new InvalidOperationException("Bitte zuerst den geöffneten Termin speichern.");
        var versions = await Task.Run(() => _history.VisitVersions(current.Id, current.ProfileId));
        VisitStorageMessage = "";
        if (ActiveVisit == current && !current.IsDirty && current.Persisted == index)
            VersionHistory = new(_history, index, versions);
    }

    private async Task RestoreVisitVersionAsync()
    {
        if (VersionHistory is not { CanRestore: true, Selected: { } source } history ||
            ActiveVisit.Persisted != history.Current || ActiveVisit.IsDirty || ActiveVisit.SaveError != null)
            throw new InvalidOperationException("Bitte die Versionshistorie erneut öffnen und einen Stand auswählen.");
        if (_captureClock.IsRunning)
            throw new InvalidOperationException("Bitte zuerst die Demo-Aufzeichnung anhalten.");

        // Keep the editor stable while the transaction runs. A concurrent window must still match the revision.
        RestoringVisitVersion = true;
        try
        {
            var saved = await Task.Run(() => _history.RestoreVisitVersion(source.Id, source.ProfileId,
                source.Revision, history.Current.Revision));
            var visit = _visits.Resume(saved);
            OpenVisit(visit);
            VisitSaveCompleted(visit);
            SelectSavedVisit(visit.Id);
            VisitStorageMessage = $"Stand {source.Revision} als Stand {saved.Index.Revision} wiederhergestellt. Alle früheren Stände bleiben erhalten.";
        }
        finally { RestoringVisitVersion = false; }
    }

    private async Task ResumeVisitAsync(bool recovering)
    {
        var current = ActiveVisit;
        var selected = recovering ? _interruptedVisit : SelectedSavedVisit;
        if (selected == null || (!recovering && selected.ProfileId != current.ProfileId))
            throw new InvalidOperationException("Bitte einen Termin des aktuellen Profils auswählen.");
        var edits = current.Edits;
        await _visitSaves.Completion;
        var saved = await Task.Run(() => _history.LoadVisit(selected.Id, selected.ProfileId));
        if (!HardwareIdle || ActiveVisit != current || current.Edits != edits)
            throw new InvalidOperationException("Der aktive Termin oder die Verbindung hat sich geändert.");

        // Change profiles only after the actual saved payload has passed validation.
        if (recovering && selected.ProfileId != current.ProfileId)
        {
            HistoryVehicle = selected.ProfileId == null ? null :
                HistoryVehicles.FirstOrDefault(v => v.Id == selected.ProfileId)
                ?? throw new InvalidOperationException("Das zugehörige Fahrzeugprofil fehlt.");
        }

        var visit = _visits.Resume(saved);
        OpenVisit(visit);
        if (recovering)
        {
            SelectSavedVisit(visit.Id);
            Page = 5;
        }
        VisitStorageMessage = visit.IsDirty ? "Bereits geöffnet · ungespeicherte Änderungen bleiben erhalten." : "";
    }
}
