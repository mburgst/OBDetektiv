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

    internal VisitComparisonViewModel(VisitComparison? comparison)
    {
        Summary = comparison?.Summary ?? [];
        _details = comparison?.SeriesDetails ?? new();
        Groups = [All, .. _details.Groups];
        PreviousCommand = new ActionCommand(_ => PageNumber--);
        NextCommand = new ActionCommand(_ => PageNumber++);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<VisitChange> Summary { get; }
    public IReadOnlyList<VisitChange> Rows => _page?.Rows ?? Summary;
    public IReadOnlyList<string> Groups { get; }
    public ICommand PreviousCommand { get; }
    public ICommand NextCommand { get; }
    public bool HasDetails => _details.Count > 0;
    public string ToggleLabel => ShowDetails ? "Zur Übersicht" : $"Messdetails ({_details.Count})";
    public bool HasPrevious => PageNumber > 1;
    public bool HasNext => PageNumber < PageCount;
    public int PageCount => _page?.PageCount ?? 1;
    public string Range
    {
        get
        {
            if (_page == null) return "";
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

    private void ShowPage(int number) => SetPage(_details.Page(number, Group == All ? null : Group));

    private void SetPage(VisitSeriesPage? page)
    {
        _page = page;
        PropertyChanged?.Invoke(this, new(null));
    }
}
