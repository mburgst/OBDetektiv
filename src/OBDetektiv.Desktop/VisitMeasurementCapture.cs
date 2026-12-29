using System.ComponentModel;
using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// One draft belongs to one open question. Only a reviewed observation can be applied to that question.
public sealed class VisitMeasurementCapture : INotifyPropertyChanged
{
    private enum Stage { Closed, Prepare, Enter, Review }

    private readonly ManeuverRecurrence _report;
    private readonly int _number;
    private readonly Func<ManeuverCaptureReview, bool> _append;
    private Stage _stage;
    private ManeuverCaptureReview? _review;

    internal VisitMeasurementCapture(ManeuverCapturePlan plan, ManeuverRecurrence report, int number,
        Func<ManeuverCaptureReview, bool> append)
    {
        Plan = plan;
        _report = report;
        _number = number;
        _append = append;
        NavigateCommand = new ActionCommand(Navigate);
        var target = report.Findings[number - 1].Reference;
        Target = plan.CauseId is "fuel-demand" or "pressure-reference" ||
            plan.CauseId == "measurement" && report.Findings[number - 1].MetricId == "map"
            ? "" : $"Referenz · {VisitManeuversViewModel.DescribeState(target)} · {target.Seconds:0.#} s · " +
                $"Ø {target.MeanRpm:0} 1/min, {target.MeanLoad:0.#} % Last, {target.MeanCoolant:0.#} °C";
        Channels = string.Join(" · ", plan.Channels.Select(c => $"{c.Label} ({c.Unit})" + (c.Missing ? " fehlt" : "")));
        RecordingHint = report.Source switch
        {
            "simulation" or ElmLive.SimulationSource => "Nur passende Beispieldaten verwenden. Die Simulation benötigt keinen Adapter.",
            ExternalMeasurements.Source => "Eine separat importierte Aufzeichnung mit gleicher Kanalzuordnung und denselben Einheiten verwenden.",
            ElmLive.Source when plan.Extended => "Bei einer freigegebenen ELM-Aufnahme unter Live-Daten „Erweiterte Werte mitlesen“ wählen. Nicht unterstützte Werte nicht erneut anfordern.",
            _ => "Eine vorhandene oder separat freigegebene Aufnahme verwenden."
        };
        Source = $"Lokale Messreihe aus derselben Quelle ({report.Source}) und für dasselbe Fahrzeug wählen. " +
            "Die Zeiträume dürfen sich nicht überschneiden.";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ManeuverCapturePlan Plan { get; }
    public ICommand NavigateCommand { get; }
    public string Target { get; }
    public string Channels { get; }
    public string Source { get; }
    public string RecordingHint { get; }
    public bool HasChannels => Plan.Channels.Count > 0;
    public bool HasTarget => Target.Length > 0;
    public bool HasMessage => Message.Length > 0;
    public bool Recording => Plan.Kind == ManeuverCaptureKind.Recording;
    public bool Active => _stage != Stage.Closed;
    public bool Preparing => _stage == Stage.Prepare;
    public bool Entering => _stage == Stage.Enter;
    public bool Reviewing => _stage == Stage.Review;
    public string Heading => _stage switch
    {
        Stage.Prepare => "1 von 3 · Messung vorbereiten",
        Stage.Enter => "2 von 3 · Gegenprobe erfassen",
        Stage.Review => "3 von 3 · Angaben prüfen",
        _ => Plan.Control == null ? "Gezielte Messung vorgeschlagen" : "Messauftrag"
    };
    public string FirstLabel => Label(Plan.FirstLabel);
    public string SecondLabel => Label(Plan.SecondLabel);
    private string Label(string name) => Plan.Unit.Length == 0 ? name : $"{name} ({Plan.Unit})";
    public string First { get; set; } = "";
    public string Second { get; set; } = "";
    public string Context { get; set; } = "";
    public string Message { get; private set; } = "";
    public string? FurtherCheck => _review?.FurtherCheck;
    public ManeuverCheckSuggestion? PreviewSuggestion => _review?.Suggestion;
    public string Preview => _review?.Summary ?? "";
    public bool Busy { get; private set; }

    internal static bool CanAppend(bool reviewing, ManeuverCaptureReview? review) =>
        reviewing && review is { Complete: true, Note: not null };

    private void Navigate(object? action)
    {
        if (Busy) return;
        Message = "";
        switch (action)
        {
            case "begin" when !Active: _stage = Stage.Prepare; break;
            case "enter" when Preparing: _stage = Stage.Enter; break;
            case "review" when Entering && !Recording:
                Show(ManeuverCaptureReview.Manual(Plan, First, Second, Context));
                break;
            case "back" when Reviewing || Entering:
                _stage = Reviewing ? Stage.Enter : Stage.Prepare;
                _review = null;
                break;
            case "append" when CanAppend(Reviewing, _review):
                if (!_append(_review!))
                {
                    Message = "Die Notiz reicht über 400 Zeichen hinaus. Kürze die bisherige Notiz oder die Eingabe.";
                    break;
                }
                Message = "Gegenprobe übernommen. Vorschlag prüfen und Ergebnis separat speichern.";
                Close();
                break;
            case "cancel": Close(); break;
        }
        Refresh();
    }

    public async Task OpenRecordingAsync(Func<Task<string?>> pick)
    {
        if (Busy || !Plan.AcceptsRecording || !Entering) return;
        Busy = true;
        Message = "";
        Refresh();
        try
        {
            if (await pick() is not { } path) return;
            Show(await Task.Run(() => ManeuverCaptureReview.InspectRecording(
                _report, _report.Findings[_number - 1], Telemetry.Load(path), Plan)));
        }
        catch (Exception ex) { Message = "Messreihe nicht übernommen · " + ex.Message; }
        finally
        {
            Busy = false;
            Refresh();
        }
    }

    private void Show(ManeuverCaptureReview review)
    {
        if (!review.Complete)
        {
            Message = review.Summary;
            return;
        }
        _review = review;
        _stage = Stage.Review;
    }

    private void Close()
    {
        _stage = Stage.Closed;
        _review = null;
        First = Second = Context = "";
    }

    private void Refresh() => PropertyChanged?.Invoke(this, new(null));
}
