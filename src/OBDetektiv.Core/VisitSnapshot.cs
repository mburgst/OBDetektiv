using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

public enum VisitOrigin { Empty, Example, Experimental, Import }

// Each run has its own acquisition context. A reopened visit can contain earlier observations
// without implying that a later recording belongs to the same measurement session.
public sealed record VisitObservation<T>(Guid Acquisition, T Value) where T : class;

public interface IBatteryObservation
{
    string Source { get; }
    string Message { get; }
    IReadOnlyList<LiveFinding> Findings { get; }
}

public sealed class VisitBattery(string source, string state, string message, DateTimeOffset? capturedUtc,
    IReadOnlyList<BatteryPoint> points) : IBatteryObservation
{
    private IReadOnlyList<LiveFinding>? _findings;
    public string Source { get; } = source;
    public string State { get; } = state;
    public string Message { get; } = message;
    public DateTimeOffset? CapturedUtc { get; } = capturedUtc;
    public IReadOnlyList<BatteryPoint> Points { get; } = points;

    [JsonIgnore]
    public IReadOnlyList<LiveFinding> Findings => _findings ??= ElmBatteryTest.Analyze(Points);

    public static VisitBattery From(ElmBatteryResult result) => new(result.Source, result.State, result.Message,
        result.Trace.Samples.FirstOrDefault()?.Exchange.ReceivedUtc, result.Points);
}

// Only evidence and editable visit fields. Hardware state, transport traces, reports and derived
// analyses are deliberately not part of this contract.
public sealed record VisitSnapshot(Guid Id, string? ProfileId, DateTimeOffset Started, VisitOrigin Origin,
    string Vehicle, string Notes, string Ambient, string Conditions, string Reason,
    VisitObservation<VisitFaultReading>? Faults, string LastAttempt,
    VisitObservation<TelemetryRecording>? Recording, IReadOnlyList<string>? ScenarioCodes,
    VisitObservation<VehicleDataSnapshot>? Data, VisitObservation<VisitBattery>? Battery)
{
    public const string Schema = "autodiag.visit.v1";

    public static string OriginText(VisitOrigin origin) => origin switch
    {
        VisitOrigin.Example => "SIMULATION",
        VisitOrigin.Import => "Import · Zuordnung ungeprüft",
        VisitOrigin.Experimental => "experimentell · Fahrzeugidentität ungeprüft",
        VisitOrigin.Empty => "ohne Messung",
        _ => throw new InvalidDataException("Unbekannte Terminquelle.")
    };
}
