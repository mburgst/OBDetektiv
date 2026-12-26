using System.Windows.Input;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private VisitSaveQueue _visitSaves = null!;
    private Task _visitOperation = Task.CompletedTask;
    private VisitIndex? _selectedSavedVisit;
    private bool _visitStorageBusy;
    private string _visitStorageMessage = "";

    public ICommand SaveVisitCommand { get; private set; } = null!;
    public ICommand OpenSavedVisitCommand { get; private set; } = null!;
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
        : "";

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
        SaveVisitCommand = new ActionCommand(_ => StartVisitOperation(save: true));
        OpenSavedVisitCommand = new ActionCommand(_ => StartVisitOperation(save: false));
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

    internal bool HasPendingVisitChanges => VisitStorageBusy || !_visitSaves.Completion.IsCompleted || _visits.Unsaved.Any();

    internal async Task FlushVisitsForCloseAsync()
    {
        _timer.Stop();
        await _visitOperation;
        ScheduleUnsavedVisits();
        await _visitSaves.Completion;
    }

    private void StartVisitOperation(bool save)
    {
        if (VisitStorageBusy || !HardwareIdle) return;
        _visitOperation = StoreVisitAsync(save);
    }

    private async Task StoreVisitAsync(bool save)
    {
        VisitStorageBusy = true;
        VisitStorageMessage = save ? "Termin wird gespeichert …" : "Termin wird geöffnet …";
        try
        {
            if (save)
            {
                var current = ActiveVisit;
                _visitSaves.Request(current);
                await _visitSaves.Completion;
                VisitStorageMessage = "";
                if (ActiveVisit == current && current.SaveError == null) SelectSavedVisit(current.Id);
            }
            else await ResumeVisitAsync();
        }
        catch (Exception ex)
        {
            VisitStorageMessage = (save ? "Termin nicht gespeichert · " : "Termin nicht geöffnet · ") + ex.Message;
        }
        finally { VisitStorageBusy = false; }
    }

    private async Task ResumeVisitAsync()
    {
        var current = ActiveVisit;
        if (SelectedSavedVisit is not { } selected || selected.ProfileId != current.ProfileId)
            throw new InvalidOperationException("Bitte einen Termin des aktuellen Profils auswählen.");
        var edits = current.Edits;
        await _visitSaves.Completion;
        var saved = await Task.Run(() => _history.LoadVisit(selected.Id, selected.ProfileId));
        if (!HardwareIdle || ActiveVisit != current || current.Edits != edits)
            throw new InvalidOperationException("Der aktive Termin oder die Verbindung hat sich geändert.");

        var visit = _visits.Resume(saved);
        OpenVisit(visit);
        VisitStorageMessage = visit.IsDirty ? "Bereits geöffnet · ungespeicherte Änderungen bleiben erhalten." : "";
    }
}
