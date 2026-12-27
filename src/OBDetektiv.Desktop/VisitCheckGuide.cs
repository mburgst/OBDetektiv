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

    internal VisitCheckGuide(ManeuverRecurrence report, int number, Action<VisitCheckGuide> submit)
    {
        var finding = report.Findings[number - 1];
        Plan = finding.Plan;
        if (Plan.Capture is { } plan)
        {
            Capture = new(plan, report, number, AppendNote);
            Capture.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new(nameof(CanSubmit)));
        }
        Recommendation = finding.Recommendation;
        Current = finding.Hypotheses.SingleOrDefault(h => h.Id == Recommendation.CauseId);
        var suggestedAnswer = Answers.SingleOrDefault(a => a.Outcome == Plan.Suggestion?.Outcome);
        SuggestionLabel = suggestedAnswer == null ? "" : $"Vorschlag · {suggestedAnswer.Label}";
        UseSuggestionCommand = new ActionCommand(_ => SelectedAnswer = suggestedAnswer);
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
    public string SuggestionLabel { get; }
    public string SuggestionReason => Plan.Suggestion?.Reason ?? "";
    public string SuggestionEvidence => Plan.Suggestion?.Evidence ?? "";
    public ICommand UseSuggestionCommand { get; }
    public ICommand SubmitCommand { get; }
    public VisitMeasurementCapture? Capture { get; }
    public bool HasCapture => Capture != null;
    public string Note { get; set; } = "";

    private bool AppendNote(string observation)
    {
        if (Note?.Contains(observation, StringComparison.Ordinal) == true) return true;
        string combined = string.IsNullOrWhiteSpace(Note) ? observation : $"{Note} · {observation}";
        if (combined.Length > ManeuverCheckResult.MaxNoteLength) return false;
        Note = combined;
        PropertyChanged?.Invoke(this, new(nameof(Note)));
        return true;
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
            field = value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedAnswer)));
            PropertyChanged?.Invoke(this, new(nameof(CanSubmit)));
        }
    }

    public bool CanSubmit => HasStep && Capture?.Active != true && SelectedAnswer != null;
}
