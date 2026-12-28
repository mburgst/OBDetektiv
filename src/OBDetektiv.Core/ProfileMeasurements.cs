namespace OBDetektiv.Core;

// A historical example of the required channels, never a new measurement or hardware authorization.
public sealed record MeasurementObservation(CountercheckSource Source, Guid VisitId, long Revision,
    int Frame, DateTimeOffset CapturedAt);

internal sealed class ProfileMeasurements
{
    // One bit per channel in the bounded Mode 01 catalogue. Keep only the newest frame per
    // combination, never union readings from different frames, revisions or acquisitions.
    private static readonly Dictionary<string, int> Bits = ObdMode01.Live(true)
        .Select((pid, index) => (pid.Key, Bit: 1 << index)).ToDictionary(p => p.Key, p => p.Bit);
    private static readonly int Context = Mask(ManeuverCapturePlan.RecordingContext);
    private static readonly int Extra = Mask(ObdMode01.Extra.Select(p => p.Key));
    private readonly Dictionary<int, MeasurementObservation> _frames = [];
    private MeasurementObservation? _pressure;

    private static int Mask(IEnumerable<string> channels) => channels.Aggregate(0, (mask, id) => mask | Bits[id]);

    // VisitCodec has validated the source, quality/value combinations, units and response times.
    internal void Observe(long revision, VisitSnapshot visit)
    {
        if (visit.Recording?.Value is not { Stop: null } recording) return;
        // Frames are chronological. Visit the newest first to avoid allocating a witness per sample.
        for (int i = recording.Frames.Count - 1; i >= 0; i--)
        {
            var frame = recording.Frames[i];
            MeasurementObservation At(CountercheckSource source) =>
                new(source, visit.Id, revision, i + 1, frame.CapturedAt);

            if ((_pressure == null || frame.CapturedAt > _pressure.CapturedAt) &&
                ObservationCoverage.Value(frame, "rpm") == 0 && ObservationCoverage.Value(frame, "speed") == 0 &&
                ObservationCoverage.TimedPressureOffset(frame) != null)
                _pressure = At(CountercheckSource.Pressure);

            int mask = 0;
            foreach (var m in frame.Values)
                if (m.Value is double value && ManeuverDiagnostics.InRange(m.Id, value))
                    mask |= Bits[m.Id];
            if ((mask & Context) != Context) continue;
            if (!_frames.TryGetValue(mask, out var previous) || frame.CapturedAt > previous.CapturedAt)
                _frames[mask] = At((mask & Extra) == 0 ? CountercheckSource.Basic : CountercheckSource.Extended);
        }
    }

    private MeasurementObservation? Latest(int required)
    {
        var match = _frames.Where(p => (p.Key & required) == required)
            .Select(p => p.Value).MaxBy(m => m.CapturedAt);
        return match == null || (required & Extra) != 0 ? match : match with { Source = CountercheckSource.Basic };
    }

    internal IReadOnlyList<MeasurementObservation> Sources() =>
        new[] { Latest(Context), _frames.Values.Where(m => m.Source == CountercheckSource.Extended)
            .MaxBy(m => m.CapturedAt), _pressure }.OfType<MeasurementObservation>().ToArray();

    internal MeasurementObservation? Find(ManeuverCapturePlan? capture) => capture switch
    {
        { Kind: ManeuverCaptureKind.Recording } => Latest(Mask(capture.Channels.Select(c => c.Id))),
        { Kind: ManeuverCaptureKind.Pair } when CountercheckEffort.Estimate(capture).Source == CountercheckSource.Pressure => _pressure,
        _ => null
    };
}
