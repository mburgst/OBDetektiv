namespace OBDetektiv.Core;

public sealed record VisitSeriesPage(int Number, int PageCount, int Total, IReadOnlyList<VisitChange> Rows);

// Index differences once. Format only the visible page, even for long recordings.
public sealed class VisitSeriesDetails
{
    public const int PageSize = 20;
    private sealed class Index
    {
        public readonly List<Func<VisitChange>> Rows = [];
        public readonly Dictionary<string, List<Func<VisitChange>>> Groups = new(StringComparer.Ordinal);

        public void Add(string group, Func<VisitChange> describe)
        {
            if (!Groups.TryGetValue(group, out var rows)) Groups[group] = rows = [];
            rows.Add(describe);
            Rows.Add(describe);
        }
    }

    private readonly Index _all = new();
    private readonly Index _paired = new();

    public int Count => _all.Rows.Count;
    public IEnumerable<string> Groups => _all.Groups.Keys;
    internal VisitChange this[int index] => _all.Rows[index]();

    internal void Add(string group, SamplePair pair, Func<VisitChange> describe)
    {
        _all.Add(group, describe);
        if (pair.IsTimePair) _paired.Add(group, describe);
    }

    public VisitSeriesPage Page(int number, string? group = null, bool pairedOnly = false)
    {
        if (group != null && !_all.Groups.ContainsKey(group)) throw new ArgumentException("Unbekannte Messgröße.", nameof(group));
        var index = pairedOnly ? _paired : _all;
        var rows = group == null ? index.Rows : index.Groups.GetValueOrDefault(group) ?? [];
        int pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize);
        if (number < 1 || number > pages) throw new ArgumentOutOfRangeException(nameof(number));
        var page = rows.Skip((number - 1) * PageSize).Take(PageSize).Select(describe => describe()).ToArray();
        return new(number, pages, rows.Count, page);
    }
}
