using OBDetektiv.History;
using OBDetektiv.J2534;

namespace OBDetektiv.Desktop;

public sealed partial class StandSeriesViewModel
{
    private string? _profile;
    private CruiseGuideInfo? _saved;
    private bool _resumeOnEntry;
    public IReadOnlyList<CruiseGuideInfo> SavedGuides { get; private set; } = [];
    public bool HasSavedGuides => SavedGuides.Count > 0;
    public string StorageHint => _saved != null
        ? $"Im Profil gespeichert · {_saved.UpdatedAt.ToLocalTime():dd.MM.yyyy HH:mm:ss} · Stand {_saved.Revision}"
        : Result?.VehicleProfileId == null || !HasGuide ? ""
        : _profile == null ? "Ohne Profilauswahl nur vorübergehend. Wähle das passende Fahrzeug zum Speichern."
        : "Ab der ersten Antwort werden Verlauf und Standprotokolle lokal im Fahrzeugprofil gespeichert.";

    internal void SelectProfile(string? profile, bool visible)
    {
        var imported = _profile == null && profile != null && Result?.VehicleProfileId == profile ? Result : null;
        _profile = profile;
        _resumeOnEntry = false;
        SavedGuides = [];
        if (profile == null)
        {
            Clear();
            return;
        }
        try
        {
            SavedGuides = history.CruiseGuides(profile);
            if (imported != null) _ = OpenComparisonAsync(imported);
            else
            {
                _resumeOnEntry = HasSavedGuides;
                Clear();
                if (visible) Enter();
            }
        }
        catch (Exception ex) { Clear("Prüfverläufe nicht verfügbar · " + ex.Message); }
    }

    internal void Enter()
    {
        if (_resumeOnEntry && Result == null && HasSavedGuides) _ = ResumeAsync(SavedGuides[0]);
    }

    internal async Task ResumeAsync(CruiseGuideInfo selected)
    {
        if (selected.ProfileId != _profile || !SavedGuides.Contains(selected)) return;
        _resumeOnEntry = false;
        Clear("Gespeicherte Gegenprobe wird geprüft …");
        int request = _revision;
        try
        {
            var (info, result) = await Task.Run(() =>
            {
                var stored = history.LoadCruiseGuide(selected.ProfileId, selected.Basis);
                var series = StandSeries.ResumeGuide(selected.ProfileId, selected.Basis, stored.Snapshot, stored.Answers);
                return (stored.Info, series.CompareHistory(history));
            });
            if (request == _revision) Show(result, "Prüfverlauf wieder geöffnet.", info);
        }
        catch (Exception ex)
        {
            if (request == _revision) Clear("Prüfverlauf nicht geöffnet · " + ex.Message);
        }
    }

    private async Task OpenComparisonAsync(StandSeries result)
    {
        _resumeOnEntry = false;
        var basis = result.GuideBasis;
        if (basis != null && SavedGuides.FirstOrDefault(item => item.Basis == basis) is { } saved)
        {
            await ResumeAsync(saved);
            return;
        }
        if (basis != null && HasSavedGuides && result.VehicleProfileId == _profile)
        {
            Clear("Frühere Prüfungen werden verglichen …");
            int request = _revision;
            try
            {
                result = await Task.Run(() => result.CompareHistory(history));
                if (request != _revision) return;
            }
            catch (Exception ex)
            {
                if (request == _revision) Show(result, "Verlauf nicht verglichen · " + ex.Message);
                return;
            }
        }
        if (result.Guide is { Answers.Length: > 0 }) Commit(result);
        else Show(result);
    }

    private void Commit(StandSeries updated)
    {
        if (_profile == null || updated.VehicleProfileId != _profile || updated.GuideBasis is not { } basis)
        {
            Show(updated);
            return;
        }
        try
        {
            var pair = updated.Pair!;
            var saved = history.SaveCruiseGuide(_profile, basis, $"{pair.A.CycleId} / {pair.B!.CycleId}",
                updated.AnswerLog(), _saved?.Revision ?? 0, _saved == null ? updated.GuideSnapshot() : null);
            SavedGuides = [saved, .. SavedGuides.Where(g => g.Basis != basis)];
            Show(updated, saved: saved);
        }
        catch (Exception ex)
        {
            // Do not advance to the next question unless the write committed.
            Show(Result, "Änderung nicht gespeichert · " + ex.Message, _saved);
        }
    }
}
