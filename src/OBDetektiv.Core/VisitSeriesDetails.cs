namespace OBDetektiv.Core;

public sealed record VisitSeriesPage(int Number, int PageCount, int Total, IReadOnlyList<VisitChange> Rows);

// Index differences once. Format only the visible page, even for long recordings.
public sealed class VisitSeriesDetails
{
    public const int PageSize = 20;
    private readonly List<Func<VisitChange>> _all = [];
    private readonly Dictionary<string, List<Func<VisitChange>>> _groups = new(StringComparer.Ordinal);

    public int Count => _all.Count;
    public IEnumerable<string> Groups => _groups.Keys;
    internal VisitChange this[int index] => _all[index]();

    internal void Add(string group, Func<VisitChange> describe)
    {
        if (!_groups.TryGetValue(group, out var rows)) _groups[group] = rows = [];
        rows.Add(describe);
        _all.Add(describe);
    }

    public VisitSeriesPage Page(int number, string? group = null)
    {
        var rows = group == null ? _all : _groups.GetValueOrDefault(group)
            ?? throw new ArgumentException("Unbekannte Messgröße.", nameof(group));
        int pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize);
        if (number < 1 || number > pages) throw new ArgumentOutOfRangeException(nameof(number));
        var page = rows.Skip((number - 1) * PageSize).Take(PageSize).Select(describe => describe()).ToArray();
        return new(number, pages, rows.Count, page);
    }
}
