using System.Windows.Input;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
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
            return ActiveVisit.IsDirty ? status + " · ungespeicherte Änderungen" : status;
        }
    }

    private void InitializeVisitStorage()
    {
        SaveVisitCommand = new ActionCommand(async _ => await StoreVisitAsync(save: true));
        OpenSavedVisitCommand = new ActionCommand(async _ => await StoreVisitAsync(save: false));
    }

    private void RefreshSavedVisits(Guid? preferred = null)
    {
        var selection = preferred ?? SelectedSavedVisit?.Id;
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
        Notify(nameof(SavedVisits));
        SelectedSavedVisit = SavedVisits.FirstOrDefault(v => v.Id == selection) ?? SavedVisits.FirstOrDefault();
    }

    private async Task StoreVisitAsync(bool save)
    {
        if (VisitStorageBusy || !HardwareIdle) return;
        VisitStorageBusy = true;
        VisitStorageMessage = save ? "Termin wird gespeichert …" : "Termin wird geöffnet …";
        try
        {
            if (save) await SaveCurrentVisitAsync();
            else await ResumeVisitAsync();
        }
        catch (Exception ex)
        {
            VisitStorageMessage = (save ? "Termin nicht gespeichert · " : "Termin nicht geöffnet · ") + ex.Message;
        }
        finally { VisitStorageBusy = false; }
    }

    private async Task SaveCurrentVisitAsync()
    {
        var current = ActiveVisit;
        var snapshot = current.Snapshot();
        var revision = current.Persisted?.Revision ?? 0;
        var edits = current.Edits;
        var index = await Task.Run(() => _history.SaveVisit(snapshot, revision));
        current.MarkStored(index, edits);
        Notify(nameof(VisitStorageStatus));
        RefreshSavedVisits(current.Id);
    }

    private async Task ResumeVisitAsync()
    {
        var current = ActiveVisit;
        if (SelectedSavedVisit is not { } selected || selected.ProfileId != current.ProfileId)
            throw new InvalidOperationException("Bitte einen Termin des aktuellen Profils auswählen.");
        var edits = current.Edits;
        var saved = await Task.Run(() => _history.LoadVisit(selected.Id, selected.ProfileId));
        if (!HardwareIdle || ActiveVisit != current || current.Edits != edits)
            throw new InvalidOperationException("Der aktive Termin oder die Verbindung hat sich geändert.");

        var visit = _visits.Resume(saved);
        OpenVisit(visit);
        VisitStorageMessage = visit.IsDirty ? "Bereits geöffnet · ungespeicherte Änderungen bleiben erhalten." : "";
    }
}
