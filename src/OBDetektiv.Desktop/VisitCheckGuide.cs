using System.ComponentModel;
using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// One draft per regular step or optional countercheck. Only an explicit save changes the plan.
public sealed class VisitCheckGuide : INotifyPropertyChanged
{
    public sealed record Answer(CheckOutcome Outcome, string Label)
    {
        public override string ToString() => Label;
    }

    private ManeuverCaptureReview? _accepted;
    private bool _usingSuggestion;
    private readonly ManeuverRecurrence _report;
    private readonly int _number;
    private RecurringManeuverFinding Finding => _report.Findings[_number - 1];
    private int _countercheckIndex;
    private readonly ManeuverCountercheck? _review;

    internal VisitCheckGuide(ManeuverRecurrence report, int number, Action<VisitCheckGuide> submit,
        Action<VisitCheckGuide, ManeuverCountercheck?> navigate, ManeuverCountercheck? review = null,
        VisitCountercheckSettings? settings = null)
    {
        _report = report;
        _number = number;
        Settings = settings ?? new(ApplyResources, Finding.Resources);
        Plan = PlanFor(Settings.Resources);
        _review = review;
        if (report.DetectedSources is { } sources)
        {
            ProfileSummary = $"Im Profil erkannt · {sources.Count} von 3 prüfbaren Messquellen";
            var examples = sources.Select(m => $"{CountercheckEffort.Describe(m.Source)} · {Location(m)}");
            ProfileDetails = string.Join("\n", examples.Prepend($"{VisitSnapshot.OriginText(report.Origin)} · {report.Source}"));
            if (report.UnreadableProfileVersions > 0)
                ProfileDetails += $"\nÜbersprungene unlesbare Speicherstände · {report.UnreadableProfileVersions}";
        }
        UpdateCapture();
        Recommendation = review == null ? Finding.Recommendation
            : new(review.CauseId, review.Title, review.Step, review.Reason);
        Current = Finding.Hypotheses.SingleOrDefault(h => h.Id == Recommendation.CauseId);
        Note = Current?.Result?.Note ?? "";
        CountercheckCommand = new ActionCommand(action =>
        {
            switch (action)
            {
                case "open" when CanOpenCountercheck: navigate(this, Countercheck); break;
                case "return" when Reviewing && Capture?.Active != true: navigate(this, null); break;
                case "next" when HasOtherCounterchecks:
                    ShowCountercheck((_countercheckIndex + 1) % Plan.Counterchecks.Count);
                    break;
                case "recommended" when BrowsingAlternatives: ShowCountercheck(0); break;
            }
        });
        UseSuggestionCommand = new ActionCommand(_ =>
        {
            if (!CanUseSuggestion) return;
            SelectedAnswer = SuggestedAnswer;
            _usingSuggestion = true;
        });
        SubmitCommand = new ActionCommand(_ => submit(this));
        Results = string.Join("\n", Plan.Completed.Select(s => $"{HypothesisChoice.DescribeOutcome(s.Outcome)} · {s.Title}"));
        Preview = string.Join("\n", Plan.Remaining.Skip(1).Select((s, i) => $"{Plan.Completed.Count + i + 2}. {s.Title}"));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ManeuverCheckPlan Plan { get; private set; }
    public VisitCountercheckSettings Settings { get; }
    public string SettingsSummary => Settings.Summary;

    private ManeuverCheckPlan PlanFor(CountercheckResources resources) => (Finding with { Resources = resources }).Plan;

    internal void ApplyResources(CountercheckResources resources)
    {
        Plan = PlanFor(resources);
        UpdateCapture();
        PropertyChanged?.Invoke(this, new(nameof(Plan)));
        PropertyChanged?.Invoke(this, new(nameof(SettingsSummary)));
        ShowCountercheck(0);
    }

    public ManeuverRecommendation Recommendation { get; }
    public ManeuverHypothesis? Current { get; }
    public string Interpretation => Current?.Interpretation ?? "";
    public string Results { get; }
    public string Preview { get; }
    public ICommand CountercheckCommand { get; }
    public bool Reviewing => _review != null;
    public bool HasCounterchecks => !Reviewing && Plan.Counterchecks.Count > 0;
    public bool HasOtherCounterchecks => HasCounterchecks && Plan.Counterchecks.Count > 1;
    public ManeuverCountercheck? Countercheck => HasCounterchecks ? Plan.Counterchecks[_countercheckIndex] : null;
    public bool BrowsingAlternatives => HasCounterchecks && _countercheckIndex != 0 && Plan.RecommendedCountercheckId != null;
    public string CountercheckHeading => Plan.RecommendedCountercheckId == null
        ? "Keine passende Gegenprobe für diese Auswahl"
        : BrowsingAlternatives ? "Weitere Gegenprobe" : "Als nächste Gegenprobe empfohlen";

    public string? ProfileSummary { get; }
    public string? ProfileDetails { get; }
    public bool HasProfile => ProfileSummary != null;
    public string? CaptureHistory => HasProfile && !Reviewing && Plan.Capture != null
        ? DescribeHistory(Plan.CaptureObservation, CountercheckEffort.Estimate(Plan.Capture).Source) : null;
    public bool HasCaptureHistory => CaptureHistory != null;

    private static string Location(MeasurementObservation observation)
    {
        string age = observation.AgeDays switch
        {
            0 => "unter einem Tag alt",
            1 => "1 Tag alt",
            _ => $"{observation.AgeDays} Tage alt"
        };
        string reliability = observation.Reliability switch
        {
            MeasurementReliability.Repeated => $"{observation.RecordingsInWindow} getrennte Aufnahmen",
            MeasurementReliability.Single => "eine Aufnahme",
            MeasurementReliability.Inconsistent => "lückenhaft · kein Vorrang",
            _ => "nur historisch · kein Vorrang"
        };
        if (observation.RecordingsSinceGap is int count)
            reliability = $"{count} {(count == 1 ? "Aufnahme" : "getrennte Aufnahmen")} seit der letzten Lücke";
        string origin = observation.FromControl ? "Kontrollmessung zu Stand" : "Stand";
        return $"{age} · {reliability}\n{observation.CapturedAt:dd.MM.yyyy HH:mm:ss zzz} · " +
            $"Termin {observation.VisitId.ToString("N")[..8]} · {origin} {observation.Revision} · Rahmen {observation.Frame}";
    }

    internal static string DescribeHistory(MeasurementObservation? observation, CountercheckSource source) =>
        observation != null ? $"Benötigte Messwerte gemeinsam aufgezeichnet · {Location(observation)}" : source switch
        {
            CountercheckSource.Basic or CountercheckSource.Extended or CountercheckSource.Pressure =>
                "Diese Kombination ist in den ausgewerteten Messreihen noch offen.",
            CountercheckSource.None => "",
            _ => "Diese Messmöglichkeit lässt sich nur manuell bestätigen."
        };

    public string Effort
    {
        get
        {
            var check = _review ?? Countercheck;
            if (check == null) return "";
            var effort = check.Effort;
            string time = effort.Minutes is int minutes ? $"Ca. {minutes} Min. · " : "";
            string reason = check.DeferredReason == null ? "" : $" · {check.DeferredReason}";
            string history = HasProfile ? DescribeHistory(check.Observation, effort.Source) : "";
            string label = $"{time}{effort.Requirement}{reason}";
            return history.Length == 0 ? label : $"{label}\n{history}";
        }
    }
    public MeasurementControl? CountercheckControl => Countercheck?.Capture?.Control;
    public string CountercheckPosition
    {
        get
        {
            if (Countercheck == null) return "";
            if (Countercheck.Priority is not int priority)
                return $"Zurückgestellt · {_countercheckIndex + 1} von {Plan.Counterchecks.Count}";
            bool shared = Plan.Counterchecks.Count(c => c.Priority == priority) > 1;
            return $"Priorität {priority}{(shared ? " (geteilt)" : "")} · {_countercheckIndex + 1} von {Plan.Counterchecks.Count}";
        }
    }

    public string Benefit
    {
        get
        {
            var benefit = (_review ?? Countercheck)?.Benefit;
            if (benefit == null) return "";
            return benefit.Limitation == null ? benefit.Explanation : $"{benefit.Limitation} {benefit.Explanation}";
        }
    }

    private void ShowCountercheck(int index)
    {
        _countercheckIndex = index;
        PropertyChanged?.Invoke(this, new(nameof(Countercheck)));
        PropertyChanged?.Invoke(this, new(nameof(CountercheckHeading)));
        PropertyChanged?.Invoke(this, new(nameof(CountercheckControl)));
        PropertyChanged?.Invoke(this, new(nameof(CountercheckPosition)));
        PropertyChanged?.Invoke(this, new(nameof(Benefit)));
        PropertyChanged?.Invoke(this, new(nameof(Effort)));
        PropertyChanged?.Invoke(this, new(nameof(BrowsingAlternatives)));
    }

    public bool CanNavigate => Capture?.Active != true;
    public bool CanOpenCountercheck => HasCounterchecks && CanNavigate && SelectedAnswer == null && Note.Length == 0;
    public bool HasStep => Current != null;
    public bool HasResults => Plan.Completed.Count > 0;
    public bool HasPreview => !Reviewing && Plan.Remaining.Count > 1;
    public string Progress => $"{Plan.Completed.Count} von {Plan.Total} Ergebnissen erfasst";
    public string Heading => Reviewing ? $"Gegenprobe · bisher {HypothesisChoice.DescribeOutcome(Current?.Result?.Outcome)}"
        : Plan.CurrentStep is int step ? $"Schritt {step} von {Plan.Total}" : "Alle Ergebnisse erfasst";
    public string SubmitLabel => Reviewing ? "Ergebnis aktualisieren" : HasPreview ? "Speichern und weiter" : "Speichern und auswerten";
    public ManeuverCheckSuggestion? Suggestion => Capture?.PreviewSuggestion ?? _accepted?.Suggestion ?? (Reviewing ? null : Plan.Suggestion);
    public bool HasSuggestion => Suggestion != null;
    public string FurtherCheck
    {
        get
        {
            if (Capture?.Reviewing == true) return Capture.FurtherCheck ?? "";
            if (Current != null && SelectedAnswer is { Outcome: var choice })
            {
                if (choice == CheckOutcome.Inconclusive) return ManeuverCountercheck.StepFor(Current.Id, Finding.Label);
                if (Suggestion is { Outcome: not CheckOutcome.Inconclusive } proposed && choice != proposed.Outcome)
                    return "Deine Auswahl widerspricht dem Messvorschlag. " + ManeuverCountercheck.StepFor(Current.Id, Finding.Label);
            }
            if (_accepted != null) return _accepted.FurtherCheck ?? "";
            return Reviewing ? "" : Plan.FurtherCheck ?? "";
        }
    }
    public bool HasFurtherCheck => FurtherCheck.Length > 0;
    private Answer? SuggestedAnswer => Answers.SingleOrDefault(a => a.Outcome == Suggestion?.Outcome);
    public bool CanUseSuggestion => Capture?.Active != true && Suggestion != null;
    public string SuggestionLabel => SuggestedAnswer == null ? "" : Capture?.Reviewing == true
        ? $"Vorschau der Gegenprobe · {SuggestedAnswer.Label}"
        : _accepted != null ? $"Vorschlag aus der Gegenprobe · {SuggestedAnswer.Label}" : $"Vorschlag · {SuggestedAnswer.Label}";
    public string SuggestionReason => Suggestion?.Reason ?? "";
    public string SuggestionEvidence => Suggestion?.Evidence ?? "";
    public string SuggestionHint => Capture?.Reviewing != true && _accepted?.Reassessment is { } update
        ? $"{update.Summary}. Wird mit dem Ergebnis im Profil gespeichert."
        : Suggestion?.Source == "manual-unverified"
        ? "Manuell, ungeprüft. Zeitbezug und Messbedingungen selbst prüfen."
        : "Aus den Aufnahmen abgeleitet. Vor dem Speichern prüfen.";
    public ICommand UseSuggestionCommand { get; }
    public ICommand SubmitCommand { get; }
    public VisitMeasurementCapture? Capture { get; private set; }
    public bool HasCapture => Capture != null;
    internal TelemetryRecording? ControlRecording => _accepted?.ControlRecording;
    public MeasurementControl? CaptureControl => _accepted == null && Capture?.Reviewing != true
        ? Capture?.Plan.Control : null;

    private void UpdateCapture()
    {
        // Changing the filters must not replace an in-progress acquisition.
        var plan = Reviewing ? _review!.Capture : Plan.Capture;
        if (Capture?.Active == true) return;
        if ((Capture?.Plan.Kind, Capture?.Plan.Control?.Trigger) == (plan?.Kind, plan?.Control?.Trigger)) return;

        if (Capture != null) Capture.PropertyChanged -= CaptureChanged;
        Capture = plan == null ? null : new(plan, _report, _number, ApplyObservation);
        if (Capture != null) Capture.PropertyChanged += CaptureChanged;
        PropertyChanged?.Invoke(this, new(nameof(Capture)));
        PropertyChanged?.Invoke(this, new(nameof(HasCapture)));
        PropertyChanged?.Invoke(this, new(nameof(CaptureHistory)));
        PropertyChanged?.Invoke(this, new(nameof(HasCaptureHistory)));
        PropertyChanged?.Invoke(this, new(nameof(CaptureControl)));
    }

    private void CaptureChanged(object? sender, PropertyChangedEventArgs args)
    {
        UpdateCapture();
        RefreshSuggestion();
    }

    public string Note
    {
        get;
        set
        {
            field = value ?? "";
            PropertyChanged?.Invoke(this, new(nameof(CanOpenCountercheck)));
            if (_accepted?.Note is not { } text || field.Contains(text, StringComparison.Ordinal)) return;
            _accepted = null;
            ClearPrefill();
            RefreshSuggestion();
        }
    } = "";

    internal static string? AppendNote(string note, string? observation)
    {
        if (observation == null) return null;
        string combined = string.IsNullOrWhiteSpace(note) ? observation
            : note.Contains(observation, StringComparison.Ordinal) ? note : $"{note} · {observation}";
        return combined.Length <= ManeuverCheckResult.MaxNoteLength ? combined : null;
    }

    private bool ApplyObservation(ManeuverCaptureReview review)
    {
        if (AppendNote(Note, review.Note) is not { } combined) return false;
        ClearPrefill();
        _accepted = review;
        Note = combined;
        PropertyChanged?.Invoke(this, new(nameof(Note)));
        return true;
    }

    private void ClearPrefill()
    {
        if (_usingSuggestion) SelectedAnswer = null;
    }

    private void RefreshSuggestion()
    {
        PropertyChanged?.Invoke(this, new(nameof(CanOpenCountercheck)));
        PropertyChanged?.Invoke(this, new(nameof(CanNavigate)));
        PropertyChanged?.Invoke(this, new(nameof(HasSuggestion)));
        PropertyChanged?.Invoke(this, new(nameof(CaptureControl)));
        RefreshFurtherCheck();
        PropertyChanged?.Invoke(this, new(nameof(Suggestion)));
        PropertyChanged?.Invoke(this, new(nameof(SuggestionLabel)));
        PropertyChanged?.Invoke(this, new(nameof(SuggestionReason)));
        PropertyChanged?.Invoke(this, new(nameof(SuggestionEvidence)));
        PropertyChanged?.Invoke(this, new(nameof(SuggestionHint)));
        PropertyChanged?.Invoke(this, new(nameof(CanUseSuggestion)));
        PropertyChanged?.Invoke(this, new(nameof(CanSubmit)));
    }

    private void RefreshFurtherCheck()
    {
        PropertyChanged?.Invoke(this, new(nameof(FurtherCheck)));
        PropertyChanged?.Invoke(this, new(nameof(HasFurtherCheck)));
    }

    public IReadOnlyList<Answer> Answers { get; } =
    [
        new(CheckOutcome.Supports, "Stützt die Ursache"),
        new(CheckOutcome.Contradicts, "Spricht dagegen"),
        new(CheckOutcome.Inconclusive, "Unklar")
    ];

    public Answer? SelectedAnswer
    {
        get;
        set
        {
            if (field == value) return;
            _usingSuggestion = false;
            field = value;
            RefreshFurtherCheck();
            PropertyChanged?.Invoke(this, new(nameof(CanOpenCountercheck)));
            PropertyChanged?.Invoke(this, new(nameof(SelectedAnswer)));
            PropertyChanged?.Invoke(this, new(nameof(CanSubmit)));
        }
    }

    internal (ManeuverHypothesis Cause, Answer Answer)? Submission =>
        Current is { } cause && Capture?.Active != true && SelectedAnswer is { } answer ? (cause, answer) : null;

    public bool CanSubmit => Submission.HasValue;
}
