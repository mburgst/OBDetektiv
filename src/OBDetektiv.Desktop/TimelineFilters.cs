using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private IReadOnlyList<TimelineRow>? _timeline;
    public IReadOnlyList<TimelineRow> TimelineRows => _timeline ??= BuildTimelineRows();
    public bool HasTimeline => TimelineRows.Count > 0;

    private string _moduleFilter = "", _sourceFilter = "", _visitFilter = "";
    public string TimelineModule { get => _moduleFilter; set { _moduleFilter = value ?? ""; Notify(); RefreshTimelineRows(); } }
    public string TimelineSource { get => _sourceFilter; set { _sourceFilter = value ?? ""; Notify(); RefreshTimelineRows(); } }
    public string TimelineVisit { get => _visitFilter; set { _visitFilter = value ?? ""; Notify(); RefreshTimelineRows(); } }

    private void RefreshTimelineRows()
    {
        _timeline = null;
        Notify(nameof(TimelineRows));
        Notify(nameof(HasTimeline));
    }

    private IReadOnlyList<TimelineRow> BuildTimelineRows()
    {
        bool Include(string module, string source) =>
            module.Contains(_moduleFilter.Trim(), StringComparison.OrdinalIgnoreCase) &&
            source.Contains(_sourceFilter.Trim(), StringComparison.OrdinalIgnoreCase);
        var visitKey = _visitFilter.Trim();
        if (visitKey.Length == 0)
        {
            return _timelineEvents.Where(e => Include(e.Module, e.Source))
                .Select(e => new TimelineRow(VehicleTimeline.DateText(e.When), e.Kind, e.Title,
                    $"{e.Module} · {e.Source} · {e.Detail}", GarageBrush(e.Level))).ToArray();
        }

        // Historical entries have no visit key. Never infer one from a date or vehicle label.
        var rows = new List<TimelineRow>();
        foreach (var visit in VisitChoices)
        {
            if (!visit.Id.ToString("N").StartsWith(visitKey, StringComparison.OrdinalIgnoreCase)) continue;
            void Add(DateTimeOffset? at, string module, string source, string title)
            {
                if (Include(module, source))
                    rows.Add(new(at is { } time ? VehicleTimeline.DateText(time) : "Zeit unbekannt", module, title,
                        $"{visit} · {source}", GarageBrush(FindingLevel.NotAssessable)));
            }
            if (visit.Faults is { } faults) Add(faults.CapturedUtc, "Motor " + faults.Responder, faults.Source, "Fehlerspeicher · " + faults.Describe());
            if (visit.Data is { } data) Add(data.CapturedUtc, "Motor 7E8", data.Source, "Fahrzeugdaten");
            if (visit.Battery is { } battery) Add(battery.CapturedUtc, "Adapter", battery.Source, "Starttest");
            if (visit.Recording is { } rec) Add(rec.Source is "simulation" or ElmLive.SimulationSource ? null : rec.Frames[0].CapturedAt,
                rec.Source == ElmLive.Source ? "Motor 7E8" : "unbekannt", rec.Source, $"Messung · {rec.Frames.Count} Rahmen");
        }
        return rows.ToArray();
    }
}
