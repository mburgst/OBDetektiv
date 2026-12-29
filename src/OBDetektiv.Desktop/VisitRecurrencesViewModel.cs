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
    public string Outcome => DescribeOutcome(Cause.Result?.Outcome);
    internal static string DescribeOutcome(CheckOutcome? outcome) => outcome switch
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
    private VisitCountercheckSettings? _settings;
    private bool _closed;
    private CancellationTokenSource? _pending;
    private ManeuverRecurrence? _report;
    private bool _acrossProfile;
    private RecurrenceChoice? _selected;
    private HypothesisChoice? _selectedCause;

    internal VisitRecurrencesViewModel(HistoryStore history, VisitIndex current)
    {
        _history = history;
        _current = current;
        RecordCheckCommand = new ActionCommand(RecordCheck);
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
    public ManeuverRecommendation? Recommendation => Selected?.Finding.Recommendation;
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

    public VisitCheckGuide? Guide { get; private set; }
    public string GuideLabel => IsGuided ? "Zur Ursachenliste" : Guide switch
    {
        { HasStep: false } => "Prüfplan ansehen",
        { HasResults: true } => "Prüfplan fortsetzen",
        _ => "Prüfplan starten"
    };

    public bool IsGuided
    {
        get;
        set
        {
            if (SavingCheck || field == value || (value && Guide == null)) return;
            field = value;
            CheckMessage = "";
            Notify(nameof(IsGuided));
            Notify(nameof(GuideLabel));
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

    private void RecordCheck(object? action)
    {
        if (IsGuided || SelectedCause is not { Cause: var cause }) return;
        switch (action)
        {
            case "supports": _ = SaveCheckAsync(cause, CheckOutcome.Supports, CheckNote); break;
            case "contradicts": _ = SaveCheckAsync(cause, CheckOutcome.Contradicts, CheckNote); break;
            case "inconclusive": _ = SaveCheckAsync(cause, CheckOutcome.Inconclusive, CheckNote); break;
            case "clear" when CanResetCheck: _ = SaveCheckAsync(cause, null, ""); break;
            default: CheckMessage = "Bitte ein gültiges Ergebnis wählen."; break;
        }
    }

    internal static (RecurrenceChoice Choice, ManeuverRecurrence Report)? ActiveSelection(
        RecurrenceChoice? choice, ManeuverRecurrence? report) =>
        choice != null && report != null ? (choice, report) : null;

    private void NavigateCountercheck(VisitCheckGuide guide, ManeuverCountercheck? check)
    {
        if (!IsGuided || SavingCheck || guide != Guide || ActiveSelection(Selected, _report) is not { } active) return;
        Guide = new(active.Report, active.Choice.Number, SubmitGuide, NavigateCountercheck, check, _settings);
        CheckMessage = "";
        Notify(nameof(Guide));
    }

    private void SubmitGuide(VisitCheckGuide guide)
    {
        if (IsGuided && guide == Guide && guide.Submission is { } submission)
            _ = SaveCheckAsync(submission.Cause, submission.Answer.Outcome, guide.Note, guide.ControlRecording);
    }

    private async Task SaveCheckAsync(ManeuverHypothesis cause, CheckOutcome? outcome, string note,
        TelemetryRecording? control = null)
    {
        if (SavingCheck || ActiveSelection(Selected, _report) is not { } active || active.Report.ReviewId is not { } reviewId) return;
        var choice = active.Choice;
        try
        {
            bool profile = AcrossProfile;
            SavingCheck = true;
            Notify(nameof(SavingCheck));
            CheckMessage = "Prüfergebnis wird gespeichert …";
            await SettingsSaved;
            var report = await Task.Run(() => _history.SetManeuverCheck(
                _current.Id, _current.ProfileId, profile, reviewId, choice.Number, cause.Id, outcome, note, control: control));
            if (_closed) return;
            Show(report, Describe(report), choice.Number);
            var saved = Causes.Single(c => c.Cause.Id == cause.Id);
            SelectedCause = saved;
            string status = outcome == null ? "Zurückgesetzt" : "Ergebnis gespeichert";
            CheckMessage = IsGuided
                ? $"{status} · {cause.Title} · {saved.Outcome}"
                : $"{status} · vorher Rang {cause.Rank}, jetzt Rang {saved.Cause.Rank}.";
            if (report.Reassessment is { } update) CheckMessage += $"\nProfil aktualisiert · {update.Summary}.";
        }
        catch (Exception ex) { CheckMessage = "Nicht gespeichert · " + ex.Message; }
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
            if (SavingCheck || value == _acrossProfile || !CanUseProfile) return;
            IsGuided = false;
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
            if (SavingCheck || value == null || value == _selected || !Choices.Contains(value)) return;
            IsGuided = false;
            Select(value);
        }
    }

    internal Task SettingsSaved => _settings?.Completion ?? Task.CompletedTask;
    internal string SettingsError => _settings?.Error ?? "";

    internal void Close()
    {
        _closed = true;
        _pending?.Cancel();
        _settings?.Close();
    }

    private async Task RefreshAsync()
    {
        _pending?.Cancel();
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
            await SettingsSaved;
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
        if (report?.Findings.FirstOrDefault() is { } first &&
            (_settings == null || CanUseProfile && !_settings.HasError && _settings.Resources != first.Resources))
        {
            _settings?.Close();
            _settings = new(resources => Guide?.ApplyResources(resources), first.Resources,
                _current.ProfileId is { } id ? (next, expected) => _history.SaveCountercheckResources(id, next, expected) : null);
        }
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
        Guide = choice == null ? null : new VisitCheckGuide(_report!, choice.Number, SubmitGuide, NavigateCountercheck, settings: _settings);
        Notify(nameof(Guide));
        Notify(nameof(GuideLabel));
        var recommended = Recommendation?.CauseId;
        Causes = choice?.Finding.Hypotheses.Select(h => new HypothesisChoice(h, h.Id == recommended)).ToArray() ?? [];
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
