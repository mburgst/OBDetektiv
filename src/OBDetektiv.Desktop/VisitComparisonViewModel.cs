using System.ComponentModel;
using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// Page and filter changes reuse the validated comparison of the selected revisions.
public sealed class VisitComparisonViewModel : INotifyPropertyChanged
{
    private const string All = "Alle Messgrößen";
    private readonly VisitSeriesDetails _details;
    private VisitSeriesPage? _page;
    private string _group = All;
    private bool _pairedOnly;

    internal VisitComparisonViewModel(VisitComparison? comparison)
    {
        Summary = comparison?.Summary ?? [];
        Alignment = string.Join("\n", (comparison?.Alignments ?? []).Select(Describe));
        CanFilterPairs = comparison?.Alignments.Any(a => a.Basis != VisitTimeBasis.Position &&
            a.Matched > 0 && (a.OnlyBefore > 0 || a.OnlyAfter > 0)) == true;
        _details = comparison?.SeriesDetails ?? new();
        Groups = [All, .. _details.Groups];
        PreviousCommand = new ActionCommand(_ => PageNumber--);
        NextCommand = new ActionCommand(_ => PageNumber++);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<VisitChange> Summary { get; }
    public string Alignment { get; }
    public bool HasAlignment => Alignment.Length > 0;
    public IReadOnlyList<VisitChange> Rows => _page?.Rows ?? Summary;
    public IReadOnlyList<string> Groups { get; }
    public ICommand PreviousCommand { get; }
    public ICommand NextCommand { get; }
    public bool HasDetails => _details.Count > 0;
    public bool CanFilterPairs { get; }
    public bool PairedOnly
    {
        get => _pairedOnly;
        set
        {
            if (!CanFilterPairs || !ShowDetails || value == _pairedOnly) return;
            _pairedOnly = value;
            ShowPage(1);
        }
    }

    private static string Describe(VisitTimeAlignment info)
    {
        if (info.Incompatible)
            return $"{info.Series} · Quelle oder Fahrzeugangabe abweichend. Nur Positionsvergleich möglich.";
        if (info.Basis == VisitTimeBasis.Position)
            return $"{info.Series} · Gespeicherte Reihenfolge ohne zeitliche Zuordnung.";
        string basis = info.Basis == VisitTimeBasis.Utc ? "UTC" : "seit Start";
        string pairs = info.Matched switch { 0 => "keine Zeitpaare", 1 => "1 Zeitpaar", _ => $"{info.Matched} Zeitpaare" };
        string gap = info.MaxDifferenceSeconds is > 0 ? $" · größter Abstand {info.MaxDifferenceSeconds:0.#######} s" : "";
        return $"{info.Series} {basis} · {pairs} · ohne Partner links {info.OnlyBefore}, rechts {info.OnlyAfter}" +
            $" · Toleranz ±{info.ToleranceSeconds:0.#######} s{gap}";
    }

    public string ToggleLabel => ShowDetails ? "Zur Übersicht" : $"Messdetails ({_details.Count})";
    public bool HasPrevious => PageNumber > 1;
    public bool HasNext => PageNumber < PageCount;
    public int PageCount => _page?.PageCount ?? 1;
    public string Range
    {
        get
        {
            if (_page == null) return "";
            if (_page.Total == 0) return "0 Abweichungen";
            int offset = (_page.Number - 1) * VisitSeriesDetails.PageSize;
            return $"{offset + 1}–{offset + _page.Rows.Count} von {_page.Total}";
        }
    }

    public bool ShowDetails
    {
        get => _page != null;
        set
        {
            if (value == ShowDetails || !HasDetails) return;
            if (value) ShowPage(1);
            else SetPage(null);
        }
    }

    public string Group
    {
        get => _group;
        set
        {
            if (!ShowDetails || value == _group || !Groups.Contains(value)) return;
            _group = value;
            ShowPage(1);
        }
    }

    public int PageNumber
    {
        get => _page?.Number ?? 1;
        set
        {
            if (!ShowDetails || value == PageNumber || value < 1 || value > PageCount) return;
            ShowPage(value);
        }
    }

    private void ShowPage(int number) => SetPage(_details.Page(number, Group == All ? null : Group, PairedOnly));

    private void SetPage(VisitSeriesPage? page)
    {
        _page = page;
        PropertyChanged?.Invoke(this, new(null));
    }
}
