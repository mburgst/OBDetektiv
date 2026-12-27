using System.ComponentModel;
using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

public sealed record RecurrenceChoice(string Title, RecurringManeuverFinding Finding, int Number = 0);

public sealed class HypothesisChoice(ManeuverHypothesis cause, bool isRecommended = false)
{
    public ManeuverHypothesis Cause { get; } = cause;
    public bool IsRecommended { get; } = isRecommended;
    public string Rank => $"Rang {Cause.Rank} · {Describe(Cause.Support)}";
    public string Outcome => Cause.Result?.Outcome switch
    {
        CheckOutcome.Supports => "Stützt",
        CheckOutcome.Contradicts => "Dagegen",
        CheckOutcome.Inconclusive => "Unklar",
        _ => ""
    };
    public string ResultInfo => Cause.Result is { } result
        ? $"Manuell · ungeprüft · {Outcome} · gespeichert am {result.SavedUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss} · " +
          $"Messwerte allein · {Describe(Cause.MeasurementSupport)}"
        : "Noch kein Prüfergebnis. Die Bewertung beruht auf den Messreihen.";

    private static string Describe(CauseSupport support) => support switch
    {
        CauseSupport.Corroborated => "Zusätzlich gestützt",
        CauseSupport.Compatible => "Vereinbar",
        CauseSupport.Open => "Offen",
        CauseSupport.Weakened => "Abgeschwächt",
        _ => throw new ArgumentOutOfRangeException(nameof(support))
    };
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
        RecordCheckCommand = new ActionCommand(action => _ = SaveCheckAsync(action as string));
        SelectRecommendationCommand = new ActionCommand(_ => SelectedCause = Causes.FirstOrDefault(c => c.IsRecommended));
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
    public ManeuverRecommendation? Recommendation { get; private set; }
    public ICommand SelectRecommendationCommand { get; }
    public bool CanSelectRecommendation => Recommendation?.CauseId != null && SelectedCause?.IsRecommended != true;

    public HypothesisChoice? SelectedCause
    {
        get => _selectedCause;
        set
        {
            if (value == null || value == _selectedCause || !Causes.Contains(value)) return;
            _selectedCause = value;
            CheckNote = value.Cause.Result?.Note ?? "";
            CheckMessage = "";
            Notify(nameof(SelectedCause));
            Notify(nameof(CheckNote));
            Notify(nameof(CanResetCheck));
            Notify(nameof(CanSelectRecommendation));
        }
    }

    public ICommand RecordCheckCommand { get; }
    public string CheckNote { get; set; } = "";
    public bool CanResetCheck => SelectedCause?.Cause.Result != null;
    public bool SavingCheck { get; private set; }
    public string CheckMessage
    {
        get;
        private set { field = value; Notify(nameof(CheckMessage)); }
    } = "";

    private async Task SaveCheckAsync(string? action)
    {
        var original = _report;
        if (SavingCheck || Selected is not { } choice || SelectedCause is not { Cause: var cause } ||
            original?.ReviewId is not { } reviewId) return;
        try
        {
            CheckOutcome? outcome = action switch
            {
                "supports" => CheckOutcome.Supports,
                "contradicts" => CheckOutcome.Contradicts,
                "inconclusive" => CheckOutcome.Inconclusive,
                "clear" when CanResetCheck => null,
                _ => throw new InvalidOperationException("Bitte ein gültiges Ergebnis wählen.")
            };
            bool profile = AcrossProfile;
            string note = outcome == null ? "" : CheckNote;
            SavingCheck = true;
            Notify(nameof(SavingCheck));
            CheckMessage = "Prüfergebnis wird gespeichert …";
            var report = await Task.Run(() => _history.SetManeuverCheck(
                _current.Id, _current.ProfileId, profile, reviewId, choice.Number, cause.Id, outcome, note));
            // The save belongs to the original comparison. A scope change starts its own refresh.
            if (!ReferenceEquals(original, _report)) return;
            Show(report, Describe(report), choice.Number);
            var saved = Causes.Single(c => c.Cause.Id == cause.Id);
            SelectedCause = saved;
            string status = outcome == null ? "Zurückgesetzt" : "Ergebnis gespeichert";
            CheckMessage = $"{status} · vorher Rang {cause.Rank}, jetzt Rang {saved.Cause.Rank}.";
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(original, _report)) CheckMessage = "Nicht gespeichert · " + ex.Message;
        }
        finally
        {
            SavingCheck = false;
            Notify(nameof(SavingCheck));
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

    private void Show(ManeuverRecurrence? report, string status, int number = 1)
    {
        _report = report;
        Status = status;
        Choices = report?.Findings.Select((f, i) => new RecurrenceChoice(
            $"{f.Label} {(f.Higher ? "höher" : "niedriger")} · {f.Hits.Count} von {f.Assessed} · " +
            VisitManeuversViewModel.DescribeState(f.Reference) + $" · ab Rahmen {f.Reference.FirstFrame}", f, i + 1)).ToArray() ?? [];
        Notify(nameof(Heading));
        Notify(nameof(Status));
        Notify(nameof(Choices));
        Notify(nameof(HasFindings));
        Select(Choices.ElementAtOrDefault(number - 1));
    }

    private void Select(RecurrenceChoice? choice)
    {
        _selected = choice;
        Evidence = choice == null ? "" : DescribeHits(_report!, choice.Finding);
        // Release the old selection before Avalonia reconciles the replacement list.
        _selectedCause = null;
        Notify(nameof(SelectedCause));
        Recommendation = choice?.Finding.Recommendation;
        Causes = choice?.Finding.Hypotheses.Select(h => new HypothesisChoice(h, h.Id == Recommendation?.CauseId)).ToArray() ?? [];
        Notify(nameof(Recommendation));
        Notify(nameof(CanSelectRecommendation));
        Notify(nameof(Causes));
        if (Causes.FirstOrDefault() is { } first)
            SelectedCause = first;
        else
        {
            CheckNote = "";
            CheckMessage = "";
            Notify(nameof(CheckNote));
            Notify(nameof(CanResetCheck));
        }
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
