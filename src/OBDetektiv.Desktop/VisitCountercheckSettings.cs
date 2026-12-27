using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// These preferences belong to the open comparison and survive step changes without touching the visit.
public sealed class VisitCountercheckSettings
{
    public sealed record TimeLimit(int? Minutes)
    {
        public override string ToString() => Minutes is int value ? $"Bis {value} Min." : "Ohne Zeitlimit";
    }

    private readonly Action<CountercheckResources> _changed;
    internal VisitCountercheckSettings(Action<CountercheckResources> changed)
    {
        _changed = changed;
        Sources = Enum.GetValues<CountercheckSource>()
            .Where(s => s is not (CountercheckSource.All or CountercheckSource.None))
            .Select(s => new CountercheckSourceChoice(s, Toggle)).ToArray();
    }

    public IReadOnlyList<CountercheckSourceChoice> Sources { get; }
    public IReadOnlyList<TimeLimit> Limits { get; } = [new((int?)null), new(3), new(5), new(10), new(15)];
    public TimeLimit Limit
    {
        get => Limits.Single(l => l.Minutes == Resources.Minutes);
        set
        {
            if (value != null && Limits.Contains(value) && value.Minutes != Resources.Minutes)
                Update(Resources with { Minutes = value.Minutes });
        }
    }

    internal CountercheckResources Resources { get; private set; } = new();
    internal string Summary => $"Zeit und Messquellen · {Limit} · {Sources.Count(s => s.Available)} von {Sources.Count} Quellen";

    private void Toggle(CountercheckSource source, bool allowed) =>
        Update(Resources with { Available = allowed ? Resources.Available | source : Resources.Available & ~source });

    private void Update(CountercheckResources resources)
    {
        Resources = resources;
        _changed(resources);
    }
}

public sealed class CountercheckSourceChoice(CountercheckSource source, Action<CountercheckSource, bool> toggle)
{
    public CountercheckSource Source => source;
    public string Label => CountercheckEffort.Describe(source);
    public bool Available
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            toggle(source, value);
        }
    } = true;
}
