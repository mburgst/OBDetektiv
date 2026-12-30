using System.ComponentModel;
using OBDetektiv.J2534;

namespace OBDetektiv.Desktop;

// Independent of the single-start form. Opening a series never replaces an unsaved entry.
public sealed class StandSeriesViewModel : INotifyPropertyChanged
{
    private int _revision;
    public event PropertyChangedEventHandler? PropertyChanged;
    public StandSeries? Result { get; private set; }
    public string Status { get; private set; } = "";
    public bool CanShowSignals => Result?.Pair?.Signals != null;
    public bool HasResult => Result != null;
    public string Context => Result?.Context ?? "";
    public string Selection => Result?.Selection ?? "";
    public string NextCheck => Result?.NextCheck ?? "";
    public string Limit => Result?.Limit ?? "";
    public IReadOnlyList<StandCounts> Counts => Result?.Counts ?? [];
    public IReadOnlyList<StandStart> Starts => Result?.Starts ?? [];
    public string Findings => Result is not { } series ? "" :
        string.Join("\n", series.Pair?.Findings ?? series.Stops.Skip(1).Select(stop => stop.Summary));

    internal void Clear(string message = "") => Show(null, message);

    internal void Example()
    {
        var a = StandSessions.Example("A");
        var b = StandSessions.Example("B");
        var c = a with { CycleId = "Start ohne Signalaufnahme", Supply = null, Gra = null, IgnitionUtc = null };
        var d = c with { CycleId = "Start mit Hebel AUS", LeverBefore = "off", ReportedCruise = "unknown" };
        Show(StandSeries.Review([c, b, d, a]));
    }

    internal async Task LoadAsync(string[] paths, string? profile)
    {
        Clear("Standprotokolle werden geprüft …");
        int request = _revision;
        try
        {
            var result = await Task.Run(() => StandSeries.Load(paths));
            if (request != _revision) return;
            if (profile != null && result.VehicleProfileId != null && profile != result.VehicleProfileId)
                Clear("Die Dateien gehören zu einem anderen Fahrzeugprofil. Bitte die Auswahl in der Fahrzeughistorie prüfen.");
            else Show(result);
        }
        catch (Exception ex)
        {
            if (request == _revision) Clear("Kein Vergleich · " + ex.Message);
        }
    }

    internal void Saved(StandSeries report, string message)
    {
        if (ReferenceEquals(Result, report)) Show(report, message);
    }

    private void Show(StandSeries? result, string message = "")
    {
        _revision++;
        Result = result;
        Status = message;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}

public sealed partial class MainViewModel
{
    public StandSeriesViewModel StandHistory { get; } = new();

    internal void OpenStandSignals()
    {
        if (StandHistory.Result?.Pair?.Signals is not { } comparison) return;
        ShowPair(comparison);
        Page = 8;
    }
}
