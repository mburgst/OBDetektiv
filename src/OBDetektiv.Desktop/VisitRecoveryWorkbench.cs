using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private VisitRecovery? _visitRecovery;
    private VisitIndex? _interruptedVisit;
    private string _visitRecoveryError = "";

    public ICommand RestoreVisitCommand { get; private set; } = null!;
    public ICommand DismissVisitRecoveryCommand { get; private set; } = null!;
    public bool HasInterruptedVisit => _interruptedVisit != null;
    public bool ShowVisitRecovery => HasInterruptedVisit || VisitRecoveryError.Length > 0;
    public string RestoreVisitLabel => L("Wiederherstellen", "Restore");
    public string DismissVisitLabel => L("Überspringen", "Skip");
    public string VisitRecoveryTitle => L("Letzten Diagnosetermin wiederherstellen?", "Restore your last diagnostic visit?");
    public string VisitRecoveryDetails
    {
        get
        {
            if (_interruptedVisit is not { } visit) return "";
            var profile = HistoryVehicles.FirstOrDefault(v => v.Id == visit.ProfileId);
            string label = visit.ProfileId == null ? L("Ohne Profil", "No profile")
                : profile != null ? VinMask.Apply(profile.Label) : L("Profil nicht verfügbar", "Profile unavailable");
            return L("OBDetektiv wurde unerwartet beendet.", "OBDetektiv closed unexpectedly.") +
                $" {label} · {visit.Id.ToString("N")[..8]} · " + L("gespeichert am ", "saved on ") +
                $"{visit.SavedUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss}";
        }
    }

    public string VisitRecoveryError
    {
        get => _visitRecoveryError;
        private set { _visitRecoveryError = value; Notify(); Notify(nameof(ShowVisitRecovery)); }
    }

    internal void StartVisitRecovery()
    {
        if (_visitRecovery != null) return;
        _visitRecovery = new VisitRecovery(AppPaths.Combine("visit-recovery"));
        try { _interruptedVisit = _visitRecovery.FindInterrupted(_history); }
        catch (Exception ex) { VisitRecoveryError = "Letzter Termin nicht verfügbar · " + ex.Message; }
        NotifyRecoveryOffer();
    }

    internal void EndVisitRecovery()
    {
        _visitRecovery?.Dispose();
        _visitRecovery = null;
    }

    private void TrackActiveVisit(VisitSession? completed = null)
    {
        // A late save from another profile must not displace the visit in front of the user.
        if (_visitRecovery == null || (ActiveVisit.Persisted ?? completed?.Persisted) is not { } index) return;
        try
        {
            _visitRecovery.Track(index);
            if (ActiveVisit.Id == _interruptedVisit?.Id) DismissVisitRecovery();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            VisitRecoveryError = "Wiederherstellungshinweis nicht verfügbar · " + ex.Message;
        }
    }

    private void DismissVisitRecovery()
    {
        _visitRecovery?.Dismiss();
        _interruptedVisit = null;
        VisitRecoveryError = "";
        NotifyRecoveryOffer();
    }

    private void NotifyRecoveryOffer()
    {
        Notify(nameof(HasInterruptedVisit));
        Notify(nameof(ShowVisitRecovery));
        Notify(nameof(VisitRecoveryDetails));
    }
}
