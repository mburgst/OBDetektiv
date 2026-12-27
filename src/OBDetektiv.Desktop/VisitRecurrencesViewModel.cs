using System.ComponentModel;
using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

public sealed record RecurrenceChoice(string Title, RecurringManeuverFinding Finding);

public sealed class HypothesisChoice(ManeuverHypothesis cause)
{
    public ManeuverHypothesis Cause { get; } = cause;
    public string Rank => $"Rang {Cause.Rank} · " + (Cause.Support switch
    {
        CauseSupport.Corroborated => "Zusätzlich gestützt",
        CauseSupport.Compatible => "Vereinbar",
        CauseSupport.Open => "Offen",
        CauseSupport.Weakened => "Abgeschwächt",
        _ => throw new ArgumentOutOfRangeException(nameof(Cause))
    });
}

public sealed class VisitRecurrencesViewModel : INotifyPropertyChanged
{
    private readonly HistoryStore _history;
    private readonly VisitIndex _current;
    private CancellationTokenSource? _pending;
    private ManeuverRecurrence? _report;
    private bool _acrossProfile;
    private RecurrenceChoice? _selected;
    private HypothesisChoice? _selectedCause;

    internal VisitRecurrencesViewModel(HistoryStore history, VisitIndex current)
    {
        _history = history;
        _current = current;
        if (Available) _ = RefreshAsync();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
    public bool CanUseProfile => _current.ProfileId != null;
    public bool Available => CanUseProfile || _current.Revision >= 3;
    public string Heading => _report == null ? "Wiederkehrende Auffälligkeiten" :
        $"Wiederkehrende Auffälligkeiten · {_report.Findings.Count}";
    public string Status { get; private set; } = "";
    public string Limitation => ManeuverRecurrence.Limitation;
    public IReadOnlyList<RecurrenceChoice> Choices { get; private set; } = [];
    public bool HasFindings => Choices.Count != 0;
    public string Counterevidence => Selected?.Finding.Counterevidence ?? "";
    public string Evidence { get; private set; } = "";
    public IReadOnlyList<HypothesisChoice> Causes { get; private set; } = [];
    public HypothesisChoice? SelectedCause
    {
        get => _selectedCause;
        set
        {
            if (value == null || value == _selectedCause || !Causes.Contains(value)) return;
            _selectedCause = value;
            Notify(nameof(SelectedCause));
        }
    }

    public bool AcrossProfile
    {
        get => _acrossProfile;
        set
        {
            if (value == _acrossProfile || !CanUseProfile) return;
            _acrossProfile = value;
            Notify(nameof(AcrossProfile));
            _ = RefreshAsync();
        }
    }

    public RecurrenceChoice? Selected
    {
        get => _selected;
        set
        {
            if (value == null || value == _selected || !Choices.Contains(value)) return;
            Select(value);
        }
    }

    internal void Cancel() => _pending?.Cancel();

    private async Task RefreshAsync()
    {
        Cancel();
        bool profile = AcrossProfile;
        if (!profile && _current.Revision < 3)
        {
            Show(null, "Für diesen Termin liegen noch keine drei Speicherstände vor.");
            return;
        }
        using var request = new CancellationTokenSource();
        _pending = request;
        Show(null, "Gespeicherte Messreihen werden geprüft …");
        try
        {
            var report = await Task.Run(() => _history.ReviewVisitManeuvers(
                _current.Id, _current.ProfileId, profile, _current.Revision, request.Token), request.Token);
            if (!request.IsCancellationRequested) Show(report, Describe(report));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested) Show(null, "Auswertung nicht verfügbar · " + ex.Message);
        }
        finally
        {
            if (_pending == request) _pending = null;
        }
    }

    private void Show(ManeuverRecurrence? report, string status)
    {
        _report = report;
        Status = status;
        Choices = report?.Findings.Select(f => new RecurrenceChoice(
            $"{f.Label} {(f.Higher ? "höher" : "niedriger")} · {f.Hits.Count} von {f.Assessed} · " +
            VisitManeuversViewModel.DescribeState(f.Reference) + $" · ab Rahmen {f.Reference.FirstFrame}", f)).ToArray() ?? [];
        Notify(nameof(Heading));
        Notify(nameof(Status));
        Notify(nameof(Choices));
        Notify(nameof(HasFindings));
        Select(Choices.FirstOrDefault());
    }

    private void Select(RecurrenceChoice? choice)
    {
        _selected = choice;
        Evidence = choice == null ? "" : DescribeHits(_report!, choice.Finding);
        // Release the old selection before Avalonia reconciles the replacement list.
        _selectedCause = null;
        Notify(nameof(SelectedCause));
        Causes = choice?.Finding.Hypotheses.Select(h => new HypothesisChoice(h)).ToArray() ?? [];
        Notify(nameof(Causes));
        SelectedCause = Causes.FirstOrDefault();
        Notify(nameof(Selected));
        Notify(nameof(Counterevidence));
        Notify(nameof(Evidence));
    }

    private static string Describe(ManeuverRecurrence report)
    {
        int count = report.Recordings.Count;
        var lines = new List<string>
        {
            $"{VisitSnapshot.OriginText(report.Origin)} · {report.Source ?? "ohne Messquelle"} · verwendete Messreihen {count}"
        };
        if (count < 3) lines.Add("Erforderlich sind eine Referenz und zwei weitere zeitlich getrennte Messreihen.");
        else if (report.Findings.Count == 0) lines.Add("Keine gleichgerichtete Auffälligkeit zweimal beim selben Referenzmanöver beobachtet.");
        if (count > 0) lines.Add("Erste verwendbare Messreihe als Referenz · " + Identify(report.Recordings[0], report.AcrossProfile));
        if (report.Overlapping + report.WithoutData + report.Incompatible + report.OutsideWindow > 0)
            lines.Add($"Ausgelassen · gleiche oder überlappende Zeiten {report.Overlapping} · ohne Abschnitt {report.WithoutData} · " +
                $"unvereinbar {report.Incompatible} · außerhalb der Auswahl {report.OutsideWindow}");
        return string.Join("\n", lines);
    }

    private static string Identify(ManeuverRecording r, bool profile) =>
        (profile ? $"Termin {r.VisitId.ToString("N")[..8]} · " : "") + $"Stand {r.Revision} · {r.Start:dd.MM.yyyy HH:mm:ss zzz}";

    private static string DescribeHits(ManeuverRecurrence report, RecurringManeuverFinding finding)
    {
        var lines = new List<string>
        {
            $"Referenzrahmen {finding.Reference.FirstFrame}–{finding.Reference.LastFrame} · " +
            $"Hinweise {finding.Notices} · offen {finding.Unassessed} · ohne passendes Manöver {finding.WithoutMatch}"
        };
        foreach (var hit in finding.Hits)
        {
            string source = Identify(report.Recordings[hit.Recording - 1], report.AcrossProfile);
            lines.Add($"{source} · Rahmen {hit.FirstFrame}–{hit.LastFrame} · " +
                $"Mittel {VisitManeuversViewModel.Delta(hit.Difference, finding.Unit)} · " +
                $"Median {VisitManeuversViewModel.Delta(hit.MedianDifference, finding.Unit)} · " +
                VisitManeuversViewModel.Threshold(hit.Threshold, finding.Unit) +
                (hit.ContextChanged ? " · abweichende Bedingungen" : ""));
        }
        return string.Join("\n", lines);
    }
}
