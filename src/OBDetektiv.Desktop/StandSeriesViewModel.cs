using System.ComponentModel;
using OBDetektiv.Core;
using OBDetektiv.History;
using OBDetektiv.J2534;

namespace OBDetektiv.Desktop;

// Independent of the single-start form. Opening a series never replaces an unsaved entry.
public sealed partial class StandSeriesViewModel(HistoryStore history) : INotifyPropertyChanged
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

    private GraGuide? Guide => Result?.Guide;
    public bool HasGuide => Guide != null;
    public bool CanAnswer => Guide?.Next != null;
    public bool CanUndo => Guide is { Answers.Length: > 0 };
    public string StepTitle => Guide?.Next is { } step ? $"Schritt {Guide.Answers.Length + 1} · {step.Title}" : "Ergebnis";
    public string Question => Guide?.Next?.Question ?? "";
    public string Instruction => Guide?.Next?.Instruction ?? "";
    public string Advice => Guide?.Advice ?? "";
    public string HistorySummary => Result?.HistorySummary ?? "";
    public string Priority => Guide?.Causes.FirstOrDefault() is not { } first ? "" : first.Status switch
    {
        "supported-for-review" => "Erster Verdacht · " + first.Title,
        "mixed" => "Widerspruch · " + first.Title,
        _ => "Keine Ursache eindeutig gestützt"
    };
    public string Ranking => string.Join("\n\n", (Guide?.Causes ?? []).Select((cause, i) =>
        $"{i + 1}. {cause.Title} · {GraGuide.Status(cause)}\n{GraGuide.Reason(cause)}"));
    public string Journal => string.Join("\n", (Guide?.Answers ?? []).Select((a, i) =>
        $"{i + 1}. {a.Step.Question} · {a.Label}"));
    public string GuideLimit => Guide?.Limit ?? "";

    internal void Answer(string value)
    {
        if (Result is { Guide.Next: { } step } series) Commit(series.Answer(step.Id, value));
    }

    internal void Undo()
    {
        if (CanUndo && Result != null) Commit(Result.Undo());
    }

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
            if (request == _revision) await ShowForProfile(result, profile);
        }
        catch (Exception ex)
        {
            if (request == _revision) Clear("Kein Vergleich · " + ex.Message);
        }
    }

    internal async Task ShowForProfile(StandSeries result, string? profile)
    {
        if (profile != null && result.VehicleProfileId != null && profile != result.VehicleProfileId)
            Clear("Die Dateien gehören zu einem anderen Fahrzeugprofil. Bitte die Auswahl in der Fahrzeughistorie prüfen.");
        else await OpenComparisonAsync(result);
    }

    internal void Saved(StandSeries report, string message)
    {
        if (ReferenceEquals(Result, report)) Show(report, message, _saved);
    }

    private void Show(StandSeries? result, string message = "", CruiseGuideInfo? saved = null)
    {
        _revision++;
        _saved = saved;
        Result = result;
        Status = message;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}

public sealed partial class MainViewModel
{
    public StandSeriesViewModel StandHistory { get; }

    internal void OpenStandSignals()
    {
        if (StandHistory.Result?.Pair?.Signals is not { } comparison) return;
        ShowPair(comparison);
        Page = 8;
    }
}
