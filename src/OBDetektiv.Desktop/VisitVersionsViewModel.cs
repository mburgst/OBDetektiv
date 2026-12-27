using System.ComponentModel;
using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

// Browsing is read-only. Only the explicit restore action can change the active visit.
public sealed class VisitVersionsViewModel : INotifyPropertyChanged
{
    private readonly HistoryStore _history;
    private readonly IReadOnlyList<VisitIndex> _versions;
    private readonly SemaphoreSlim _reader = new(1, 1);
    private VisitIndex? _selected;
    private VisitIndex _later;
    private bool _comparing;
    private VisitTimeBasis _basis = VisitTimeBasis.Elapsed;
    private int _request;

    internal VisitVersionsViewModel(HistoryStore history, VisitIndex current, IReadOnlyList<VisitIndex> versions)
    {
        if (versions.FirstOrDefault()?.Revision != current.Revision)
            throw new InvalidOperationException("Der Termin hat sich geändert. Bitte Liste aktualisieren und Termin erneut öffnen.");
        _history = history;
        _versions = versions;
        Current = current;
        Recurrences = new(history, current);
        _later = current;
        Earlier = versions.Skip(1).ToArray();
        Selected = Earlier.FirstOrDefault();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));

    public VisitIndex Current { get; }
    public VisitRecurrencesViewModel Recurrences { get; }
    public IReadOnlyList<VisitIndex> Earlier { get; }
    public IReadOnlyList<VisitIndex> LaterChoices { get; private set; } = [];
    public bool HasEarlier => Earlier.Count > 0;
    public string Heading => HasEarlier
        ? $"Frühere Speicherstände · aktuell ist Stand {Current.Revision}"
        : "Für diesen Termin gibt es noch keinen früheren Speicherstand.";
    public string Preview { get; private set; } = "";
    public string Notes { get; private set; } = "";
    public bool CanRestore { get; private set; }
    public string RestoreLabel => $"Stand {Selected?.Revision} wiederherstellen";
    public VisitComparisonViewModel Table { get; private set; } = new(null);
    public VisitManeuversViewModel? Maneuvers { get; private set; }
    public bool HasManeuvers => Maneuvers != null;
    public IReadOnlyList<VisitChange> Changes => Table.Summary;
    public bool HasChanges => Changes.Count > 0;
    public string LeftHeading => Selected is { } selected ? HeadingFor(selected) : "";
    public string RightHeading => HeadingFor(Later);
    public IReadOnlyList<string> TimeBases { get; } = ["Seit Messbeginn", "Uhrzeit (UTC)", "Position"];
    public int TimeBasisIndex
    {
        get => (int)_basis;
        set
        {
            if (value < 0 || value >= TimeBases.Count || value == TimeBasisIndex) return;
            _basis = (VisitTimeBasis)value;
            Notify(nameof(TimeBasisIndex));
            if (Comparing) _ = RefreshAsync(Table.ShowDetails ? Table.Group : null);
        }
    }

    private static string HeadingFor(VisitIndex index) =>
        $"Stand {index.Revision} · {VisitSnapshot.OriginText(index.Origin)}";

    public bool Comparing
    {
        get => _comparing;
        set
        {
            if (_comparing == value) return;
            _comparing = value;
            Notify(nameof(Comparing));
            _ = RefreshAsync();
        }
    }

    public VisitIndex? Selected
    {
        get => _selected;
        set
        {
            if (value == null || _selected == value || !Earlier.Contains(value)) return;
            _selected = value;
            LaterChoices = _versions.TakeWhile(v => v.Revision > value.Revision).ToArray();
            if (_later.Revision <= value.Revision) _later = Current;
            Notify(nameof(Selected));
            Notify(nameof(RestoreLabel));
            Notify(nameof(LaterChoices));
            Notify(nameof(Later));
            _ = RefreshAsync();
        }
    }

    public VisitIndex Later
    {
        get => _later;
        set
        {
            if (_later == value || !LaterChoices.Contains(value)) return;
            _later = value;
            Notify(nameof(Later));
            if (Comparing) _ = RefreshAsync();
        }
    }

    private async Task RefreshAsync(string? detailGroup = null)
    {
        if (Selected is not { } selected) return;
        int request = ++_request;
        var later = Later;
        var basis = _basis;
        Show(Comparing ? "Stände werden verglichen …" : "Vorschau wird geladen …");
        // Decode at most one pair at a time. Skip superseded selections before opening SQLite.
        await _reader.WaitAsync();
        try
        {
            if (request != _request) return;
            if (Comparing)
            {
                var result = await Task.Run(() => _history.InspectVisitVersions(
                    Current.Id, Current.ProfileId, selected.Revision, later.Revision, basis));
                if (request != _request) return;
                Show(result.Summary.Count switch
                {
                    0 => "Beide Stände haben denselben Inhalt.",
                    1 => "1 geänderter Bereich",
                    _ => $"{result.Summary.Count} geänderte Bereiche"
                }, comparison: result);
                if (detailGroup != null)
                {
                    Table.ShowDetails = true;
                    Table.Group = detailGroup;
                }
            }
            else
            {
                var saved = await Task.Run(() => _history.LoadVisit(Current.Id, Current.ProfileId, selected.Revision));
                if (request != _request) return;
                var visit = saved.Snapshot;
                Show(Describe(visit), string.IsNullOrWhiteSpace(visit.Notes) ? "Keine Notizen" : VinMask.Apply(visit.Notes));
            }
        }
        catch (Exception ex)
        {
            if (request == _request)
                Show((Comparing ? "Vergleich nicht verfügbar · " : "Vorschau nicht verfügbar · ") + ex.Message);
        }
        finally { _reader.Release(); }
    }

    private static string Describe(VisitSnapshot visit)
    {
        var parts = new List<string> { VisitSnapshot.OriginText(visit.Origin) };
        if (visit.Vehicle.Length > 0) parts.Add(VinMask.Apply(visit.Vehicle));
        if (visit.Faults != null) parts.Add(visit.Faults.Value.Complete ? "Fehlerspeicher" : "Teillesung");
        if (visit.Recording != null) parts.Add($"{visit.Recording.Value.Frames.Count} Messrahmen");
        if (visit.Data != null) parts.Add("Fahrzeugdaten");
        if (visit.Battery != null) parts.Add("Starttest");
        return string.Join(" · ", parts);
    }

    private void Show(string summary, string? notes = null, VisitComparison? comparison = null)
    {
        Preview = summary;
        Notes = notes ?? "";
        CanRestore = notes != null && !Comparing;
        Table = new(comparison);
        Maneuvers = comparison?.Maneuvers is { } maneuvers ? new(maneuvers, LeftHeading, RightHeading) : null;
        Notify(nameof(Table));
        Notify(nameof(Maneuvers));
        Notify(nameof(HasManeuvers));
        Notify(nameof(Preview));
        Notify(nameof(Notes));
        Notify(nameof(CanRestore));
        Notify(nameof(Changes));
        Notify(nameof(HasChanges));
        Notify(nameof(LeftHeading));
        Notify(nameof(RightHeading));
    }
}
