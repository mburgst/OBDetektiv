using System.ComponentModel;
using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// One editor per open comparison. Only immutable preferences cross to the background writer.
public sealed class VisitCountercheckSettings : INotifyPropertyChanged
{
    public sealed record TimeLimit(int? Minutes)
    {
        public override string ToString() => Minutes is int value ? $"Bis {value} Min." : "Ohne Zeitlimit";
    }

    private readonly Action<CountercheckResources> _changed;
    private readonly Action<CountercheckResources, CountercheckResources>? _save;
    private CountercheckResources _saved;
    private bool _closed;

    internal VisitCountercheckSettings(Action<CountercheckResources> changed, CountercheckResources initial,
        Action<CountercheckResources, CountercheckResources>? save = null)
    {
        _changed = changed;
        _save = save;
        _saved = Resources = initial;
        Limits = new int?[] { null, 3, 5, 10, 15, initial.Minutes }
            .Distinct().Order().Select(m => new TimeLimit(m)).ToArray();
        Sources = CreateSources();
        ResetCommand = new ActionCommand(_ => Reset());
        RetryCommand = new ActionCommand(_ => RequestSave());
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ICommand ResetCommand { get; }
    public ICommand RetryCommand { get; }
    public IReadOnlyList<CountercheckSourceChoice> Sources { get; private set; }
    public IReadOnlyList<TimeLimit> Limits { get; }
    public TimeLimit Limit
    {
        get => Limits.Single(l => l.Minutes == Resources.Minutes);
        set
        {
            if (value != null && Limits.Contains(value) && value.Minutes != Resources.Minutes)
                Update(Resources with { Minutes = value.Minutes });
        }
    }

    internal CountercheckResources Resources { get; private set; }
    internal string Summary => $"Zeit und Messquellen · {Limit} · {Sources.Count(s => s.Available)} von {Sources.Count} Quellen";
    internal Task Completion { get; private set; } = Task.CompletedTask;
    public string Scope => _save == null
        ? "Ohne Fahrzeugprofil gilt die Auswahl nur für diesen Vergleich."
        : "Änderungen werden für dieses Fahrzeugprofil gespeichert und bei künftigen Vergleichen übernommen.";
    public string Error { get; private set; } = "";
    public bool HasError => Error.Length != 0;

    private CountercheckSourceChoice[] CreateSources() => Enum.GetValues<CountercheckSource>()
        .Where(s => s is not (CountercheckSource.All or CountercheckSource.None))
        .Select(s => new CountercheckSourceChoice(s, Toggle, Resources.Available.HasFlag(s))).ToArray();

    private void Toggle(CountercheckSource source, bool allowed) =>
        Update(Resources with { Available = allowed ? Resources.Available | source : Resources.Available & ~source });

    private void Reset()
    {
        if (_closed || Resources == new CountercheckResources()) return;
        Resources = new();
        Sources = CreateSources();
        PropertyChanged?.Invoke(this, new(nameof(Sources)));
        PropertyChanged?.Invoke(this, new(nameof(Limit)));
        Update(Resources);
    }

    private void Update(CountercheckResources resources)
    {
        if (_closed) return;
        Resources = resources;
        _changed(resources);
        RequestSave();
    }

    private void RequestSave()
    {
        if (!_closed && _save != null && Completion.IsCompleted) Completion = SaveAsync(_save);
    }

    private async Task SaveAsync(Action<CountercheckResources, CountercheckResources> save)
    {
        await Task.Yield();
        if (HasError) SetError("");
        while (_saved != Resources)
        {
            var next = Resources;
            var expected = _saved;
            try
            {
                await Task.Run(() => save(next, expected));
                _saved = next;
            }
            catch (Exception ex)
            {
                SetError("Zeit und Messquellen nicht gespeichert · " + ex.Message);
                break;
            }
        }
    }

    private void SetError(string message)
    {
        Error = message;
        PropertyChanged?.Invoke(this, new(nameof(Error)));
        PropertyChanged?.Invoke(this, new(nameof(HasError)));
    }

    internal void Close() => _closed = true;
}

public sealed class CountercheckSourceChoice(CountercheckSource source, Action<CountercheckSource, bool> toggle, bool available)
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
    } = available;
}
