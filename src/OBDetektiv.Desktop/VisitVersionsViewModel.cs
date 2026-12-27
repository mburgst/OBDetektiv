using System.ComponentModel;
using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

// Browsing is read-only. Only the explicit restore action can change the active visit.
public sealed class VisitVersionsViewModel : INotifyPropertyChanged
{
    private readonly HistoryStore _history;
    private VisitIndex? _selected;
    private bool _ready;

    internal VisitVersionsViewModel(HistoryStore history, VisitIndex current, IReadOnlyList<VisitIndex> versions)
    {
        if (versions.FirstOrDefault()?.Revision != current.Revision)
            throw new InvalidOperationException("Der Termin hat sich geändert. Bitte Liste aktualisieren und Termin erneut öffnen.");
        _history = history;
        Current = current;
        Earlier = versions.Skip(1).ToArray();
        Selected = Earlier.FirstOrDefault();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public VisitIndex Current { get; }
    public IReadOnlyList<VisitIndex> Earlier { get; }
    public bool HasEarlier => Earlier.Count > 0;
    public string Heading => HasEarlier
        ? $"Frühere Speicherstände · aktuell ist Stand {Current.Revision}"
        : "Für diesen Termin gibt es noch keinen früheren Speicherstand.";
    public string Preview { get; private set; } = "";
    public string Notes { get; private set; } = "";
    public bool CanRestore => _ready;
    public string RestoreLabel => $"Stand {Selected?.Revision} wiederherstellen";
    public VisitIndex? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value || (value != null && !Earlier.Contains(value))) return;
            _selected = value;
            PropertyChanged?.Invoke(this, new(nameof(Selected)));
            PropertyChanged?.Invoke(this, new(nameof(RestoreLabel)));
            _ = PreviewAsync(value);
        }
    }

    private async Task PreviewAsync(VisitIndex? selected)
    {
        ShowPreview(selected == null ? "" : "Vorschau wird geladen …");
        if (selected == null) return;

        try
        {
            var saved = await Task.Run(() => _history.LoadVisit(Current.Id, Current.ProfileId, selected.Revision));
            if (Selected != selected) return;
            var visit = saved.Snapshot;
            var parts = new List<string> { VisitSnapshot.OriginText(visit.Origin) };
            if (visit.Vehicle.Length > 0) parts.Add(VinMask.Apply(visit.Vehicle));
            if (visit.Faults != null) parts.Add(visit.Faults.Value.Complete ? "Fehlerspeicher" : "Teillesung");
            if (visit.Recording != null) parts.Add($"{visit.Recording.Value.Frames.Count} Messrahmen");
            if (visit.Data != null) parts.Add("Fahrzeugdaten");
            if (visit.Battery != null) parts.Add("Starttest");
            ShowPreview(string.Join(" · ", parts),
                string.IsNullOrWhiteSpace(visit.Notes) ? "Keine Notizen" : VinMask.Apply(visit.Notes));
        }
        catch (Exception ex)
        {
            if (Selected == selected) ShowPreview("Vorschau nicht verfügbar · " + ex.Message);
        }
    }

    private void ShowPreview(string summary, string? notes = null)
    {
        Preview = summary;
        Notes = notes ?? "";
        _ready = notes != null;
        PropertyChanged?.Invoke(this, new(nameof(Preview)));
        PropertyChanged?.Invoke(this, new(nameof(Notes)));
        PropertyChanged?.Invoke(this, new(nameof(CanRestore)));
    }
}
