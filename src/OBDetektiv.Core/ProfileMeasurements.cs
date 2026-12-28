namespace OBDetektiv.Core;

public enum MeasurementRecency { Recent, Aging, Historical }
public enum MeasurementReliability { Repeated, Single, Inconsistent, Unknown }

// A historical example of the required channels, never a new measurement or hardware authorization.
public sealed record MeasurementObservation(CountercheckSource Source, Guid VisitId, long Revision,
    int Frame, DateTimeOffset CapturedAt)
{
    // Planning thresholds in elapsed days. They are not a calibration interval or a probability.
    public const int RecentDays = 30, WindowDays = 90;
    public int AgeDays { get; internal init; }
    internal IReadOnlyList<string> IncompleteChannels { get; init; } = [];
    public int RecordingsInWindow { get; internal init; }
    public MeasurementReliability Reliability { get; internal init; } = MeasurementReliability.Unknown;
    public MeasurementRecency Recency => AgeDays switch
    {
        < RecentDays => MeasurementRecency.Recent,
        < WindowDays => MeasurementRecency.Aging,
        _ => MeasurementRecency.Historical
    };

    public bool Preferred => Recency != MeasurementRecency.Historical &&
        Reliability is MeasurementReliability.Repeated or MeasurementReliability.Single;
}

internal sealed class ProfileMeasurements
{
    // One bit per channel in the bounded Mode 01 catalogue. Extra and pressure are derived
    // requirements. Both must be met in a single frame, just like specific channel sets.
    private static readonly Dictionary<string, int> Bits = ObdMode01.Live(true)
        .Select((pid, index) => (pid.Key, Bit: 1 << (index + 2))).ToDictionary(p => p.Key, p => p.Bit);
    private static readonly int Context = Mask(ManeuverCapturePlan.RecordingContext);
    private static readonly int Extra = Mask(ObdMode01.Extra.Select(p => p.Key));
    private static readonly int Pressures = Bits["map"] | Bits["baro"];
    private const int AnyExtra = 1, TimedPair = 2;

    private readonly record struct Channels(int Reported, int Valid);
    private readonly record struct Sample(int Frame, DateTimeOffset Time);
    private sealed record Series(Guid Visit, long Revision, DateTimeOffset Start, DateTimeOffset End,
        Dictionary<Channels, Sample> Samples);

    private readonly List<Series> _series = [];
    private readonly DateTimeOffset _asOf;

    internal ProfileMeasurements(DateTimeOffset? asOf = null) => _asOf = asOf ?? DateTimeOffset.UtcNow;

    private static int Mask(IEnumerable<string> channels) => channels.Aggregate(0, (mask, id) => mask | Bits[id]);

    // Missing channels and unrequested external values are not failed attempts.
    private static Channels Read(TelemetryFrame frame)
    {
        int reported = 0, valid = 0;
        foreach (var m in frame.Values)
        {
            if (m.Quality == "external-missing") continue;
            reported |= Bits[m.Id];
            if (m.Value is double value && ManeuverDiagnostics.InRange(m.Id, value))
                valid |= Bits[m.Id];
        }
        if ((reported & Extra) != 0) reported |= AnyExtra;
        if ((valid & Extra) != 0) valid |= AnyExtra;
        if ((reported & Pressures) == Pressures && ObservationCoverage.Value(frame, "rpm") == 0 &&
            ObservationCoverage.Value(frame, "speed") == 0)
        {
            reported |= TimedPair;
            if (ObservationCoverage.TimedPressureOffset(frame) != null) valid |= TimedPair;
        }
        return new(reported, valid);
    }

    // VisitCodec has validated quality, units and chronological order. Retain the newest
    // frame per combination within each series, not the underlying recordings.
    internal void Observe(long revision, VisitSnapshot visit)
    {
        if (visit.Recording?.Value is not { Stop: null } recording) return;
        var samples = new Dictionary<Channels, Sample>();
        var frames = recording.Frames;
        for (int i = frames.Count - 1; i >= 0; i--)
        {
            var frame = frames[i];
            if (frame.CapturedAt == default || frame.CapturedAt > _asOf) continue;
            samples.TryAdd(Read(frame), new(i + 1, frame.CapturedAt));
        }
        if (samples.Count > 0)
            _series.Add(new(visit.Id, revision, frames[0].CapturedAt, frames[^1].CapturedAt, samples));
    }

    private MeasurementObservation? Assess(CountercheckSource source, int required)
    {
        MeasurementObservation? latest = null;
        DateTimeOffset? lastEnd = null;
        int recordings = 0;
        int gaps = 0;
        // Earliest finishing interval first gives the maximum number of disjoint recordings.
        // Copies, notes-only edits and restored versions cannot increase this count.
        foreach (var series in _series.OrderBy(s => s.End))
        {
            bool observed = false;
            foreach (var (channels, sample) in series.Samples)
            {
                if ((channels.Reported & required) != required) continue;
                int age = (_asOf - sample.Time).Days;
                if ((channels.Valid & required) != required)
                {
                    if (age < MeasurementObservation.WindowDays) gaps |= required & ~channels.Valid;
                    continue;
                }
                observed |= age < MeasurementObservation.WindowDays;
                if (latest == null || sample.Time > latest.CapturedAt)
                    latest = new(source, series.Visit, series.Revision, sample.Frame, sample.Time) { AgeDays = age };
            }
            if (!observed || series.Start <= lastEnd) continue;
            recordings++;
            lastEnd = series.End;
        }

        if (latest == null) return null;
        return latest with
        {
            IncompleteChannels = gaps == 0 ? [] : Bits.Where(p => (gaps & p.Value) != 0).Select(p => p.Key).ToArray(),
            RecordingsInWindow = recordings,
            Reliability = recordings switch
            {
                0 => MeasurementReliability.Unknown,
                _ when gaps != 0 => MeasurementReliability.Inconsistent,
                1 => MeasurementReliability.Single,
                _ => MeasurementReliability.Repeated
            }
        };
    }

    internal IReadOnlyList<MeasurementObservation> Sources() =>
        new[] { Assess(CountercheckSource.Basic, Context), Assess(CountercheckSource.Extended, Context | AnyExtra),
            Assess(CountercheckSource.Pressure, TimedPair) }.OfType<MeasurementObservation>().ToArray();

    internal MeasurementObservation? Find(ManeuverCapturePlan? capture) => capture switch
    {
        { Kind: ManeuverCaptureKind.Recording } => Assess(capture.Extended ? CountercheckSource.Extended : CountercheckSource.Basic,
            Mask(capture.Channels.Select(c => c.Id)) | Context),
        { Kind: ManeuverCaptureKind.Pair } when CountercheckEffort.Estimate(capture).Source == CountercheckSource.Pressure =>
            Assess(CountercheckSource.Pressure, TimedPair),
        _ => null
    };
}
