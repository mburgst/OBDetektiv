namespace OBDetektiv.Core;

// A control documents availability, independently of the operator's diagnostic decision.
public sealed record MeasurementReassessment(CountercheckSource Source, MeasurementReliability Before,
    MeasurementReliability After, DateTimeOffset CapturedAt, int RecordingsInWindow, IReadOnlyList<string> ChannelIds)
{
    public string Summary => $"Messquelle · {Describe(Before)} → {Describe(After)} · " +
        $"{CountercheckEffort.Describe(Source)}";

    private static string Describe(MeasurementReliability reliability) => reliability switch
    {
        MeasurementReliability.Repeated => "wiederholt belegt",
        MeasurementReliability.Single => "einmal belegt",
        MeasurementReliability.Inconsistent => "lückenhaft",
        _ => "nur historisch"
    };
}

// Persist only the jointly validated channels and their provenance, never a path or a raw recording.
internal sealed record ControlEvidence(DateTimeOffset Start, DateTimeOffset End, int Frame,
    DateTimeOffset CapturedAt, string[] Channels, bool Pressure);
