using System.ComponentModel;
using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// One instance per displayed finding. A successful save replaces it, so the next
// question always starts with an empty note and requires a fresh decision.
public sealed class VisitCheckGuide : INotifyPropertyChanged
{
    public sealed record Answer(CheckOutcome Outcome, string Label)
    {
        public override string ToString() => Label;
    }

    private ManeuverCaptureReview? _accepted;
    private bool _usingSuggestion;

    internal VisitCheckGuide(ManeuverRecurrence report, int number, Action<VisitCheckGuide> submit)
    {
        var finding = report.Findings[number - 1];
        Plan = finding.Plan;
        if (Plan.Capture is { } plan)
        {
            Capture = new(plan, report, number, ApplyObservation);
            Capture.PropertyChanged += (_, _) => RefreshSuggestion();
        }
        Recommendation = finding.Recommendation;
        Current = finding.Hypotheses.SingleOrDefault(h => h.Id == Recommendation.CauseId);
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
    public ManeuverCheckPlan Plan { get; }
    public ManeuverRecommendation Recommendation { get; }
    public ManeuverHypothesis? Current { get; }
    public string Interpretation => Current?.Interpretation ?? "";
    public string Results { get; }
    public string Preview { get; }
    public bool HasStep => Current != null;
    public bool HasResults => Plan.Completed.Count > 0;
    public bool HasPreview => Plan.Remaining.Count > 1;
    public string Progress => $"{Plan.Completed.Count} von {Plan.Total} Ergebnissen erfasst";
    public string Heading => Plan.CurrentStep is int step ? $"Schritt {step} von {Plan.Total}" : "Alle Ergebnisse erfasst";
    public string SubmitLabel => HasPreview ? "Speichern und weiter" : "Speichern und auswerten";
    public ManeuverCheckSuggestion? Suggestion => Capture?.PreviewSuggestion ?? _accepted?.Suggestion ?? Plan.Suggestion;
    private Answer? SuggestedAnswer => Answers.SingleOrDefault(a => a.Outcome == Suggestion?.Outcome);
    public bool CanUseSuggestion => Capture?.Active != true && Suggestion != null;
    public string SuggestionLabel => SuggestedAnswer == null ? "" : Capture?.Reviewing == true
        ? $"Vorschau der Gegenprobe · {SuggestedAnswer.Label}"
        : _accepted != null ? $"Vorschlag aus der Gegenprobe · {SuggestedAnswer.Label}" : $"Vorschlag · {SuggestedAnswer.Label}";
    public string SuggestionReason => Suggestion?.Reason ?? "";
    public string SuggestionEvidence => Suggestion?.Evidence ?? "";
    public string SuggestionHint => Suggestion?.Source == "manual-unverified"
        ? "Manuell, ungeprüft. Zeitbezug und Messbedingungen selbst prüfen."
        : "Aus den Aufnahmen abgeleitet. Vor dem Speichern prüfen.";
    public ICommand UseSuggestionCommand { get; }
    public ICommand SubmitCommand { get; }
    public VisitMeasurementCapture? Capture { get; }
    public bool HasCapture => Capture != null;
    public string Note
    {
        get;
        set
        {
            field = value ?? "";
            if (_accepted?.Note is not { } text || field.Contains(text, StringComparison.Ordinal)) return;
            _accepted = null;
            ClearPrefill();
            RefreshSuggestion();
        }
    } = "";

    private bool ApplyObservation(ManeuverCaptureReview review)
    {
        if (review.Note is not { } observation) return false;
        string combined = string.IsNullOrWhiteSpace(Note) ? observation
            : Note.Contains(observation, StringComparison.Ordinal) ? Note : $"{Note} · {observation}";
        if (combined.Length > ManeuverCheckResult.MaxNoteLength) return false;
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
        PropertyChanged?.Invoke(this, new(nameof(Suggestion)));
        PropertyChanged?.Invoke(this, new(nameof(SuggestionLabel)));
        PropertyChanged?.Invoke(this, new(nameof(SuggestionReason)));
        PropertyChanged?.Invoke(this, new(nameof(SuggestionEvidence)));
        PropertyChanged?.Invoke(this, new(nameof(SuggestionHint)));
        PropertyChanged?.Invoke(this, new(nameof(CanUseSuggestion)));
        PropertyChanged?.Invoke(this, new(nameof(CanSubmit)));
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
            PropertyChanged?.Invoke(this, new(nameof(SelectedAnswer)));
            PropertyChanged?.Invoke(this, new(nameof(CanSubmit)));
        }
    }

    public bool CanSubmit => HasStep && Capture?.Active != true && SelectedAnswer != null;
}
