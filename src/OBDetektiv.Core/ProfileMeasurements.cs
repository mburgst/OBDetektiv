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
    public bool FromControl { get; internal init; }
    public int? RecordingsSinceGap { get; internal init; }
    internal DateTimeOffset? LastGap { get; init; }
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
        Dictionary<Channels, Sample> Samples, bool Control = false);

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

    internal void ObserveControl(Guid visit, long revision, ControlEvidence evidence)
    {
        if (visit == Guid.Empty || revision <= 0 || evidence.Frame is < 1 or > Telemetry.MaxFrames ||
            evidence.Start == default || evidence.Start > evidence.CapturedAt || evidence.CapturedAt > evidence.End ||
            evidence.Channels.Distinct().Count() != evidence.Channels.Length ||
            !evidence.Channels.All(Bits.ContainsKey) || (evidence.Pressure
                ? evidence.Channels is not ["map", "baro"]
                : !ManeuverCapturePlan.RecordingContext.All(evidence.Channels.Contains)))
            throw new InvalidDataException("Ungültiger Beleg für eine Kontrollmessung.");
        if (evidence.End > _asOf) return;
        int valid = evidence.Pressure ? TimedPair : Mask(evidence.Channels);
        if ((valid & Extra) != 0) valid |= AnyExtra;
        var samples = new Dictionary<Channels, Sample> { [new(valid, valid)] = new(evidence.Frame, evidence.CapturedAt) };
        _series.Add(new(visit, revision, evidence.Start, evidence.End, samples, Control: true));
        // The immediate result and the next database read must see the same bounded window.
        var controls = _series.Where(s => s.Control);
        if (controls.Count() > ManeuverRecurrence.WindowSize)
            _series.Remove(controls.MinBy(s => s.End)!);
    }

    internal static bool HasGap(ControlEvidence evidence, TelemetryRecording recording)
    {
        int required = evidence.Pressure ? TimedPair : Mask(evidence.Channels);
        return recording.Frames.Select(Read).Any(c =>
            (c.Reported & required) == required && (c.Valid & required) != required);
    }

    internal MeasurementReassessment? Preview(ManeuverCapturePlan plan, ControlEvidence evidence)
    {
        var before = plan.Observation!;
        if (evidence.Start <= before.CapturedAt || evidence.Start <= before.LastGap ||
            _series.Any(s => evidence.Start <= s.End && evidence.End >= s.Start)) return null;

        var updated = new ProfileMeasurements();
        updated._series.AddRange(_series);
        updated.ObserveControl(before.VisitId, before.Revision, evidence);
        var after = updated.Find(plan);
        if (after is not { FromControl: true } || after.CapturedAt != evidence.CapturedAt) return null;
        return new(before.Source, before.Reliability, after.Reliability, evidence.CapturedAt,
            after.RecordingsInWindow, evidence.Channels);
    }

    private MeasurementObservation? Assess(CountercheckSource source, int required)
    {
        MeasurementObservation? latest = null;
        DateTimeOffset? lastGap = null;
        var matches = new List<Series>();
        int gaps = 0;
        var lastControl = _series.Where(s => s.Control && s.Samples.Keys.Any(c => (c.Valid & required) == required))
            .Max(s => (DateTimeOffset?)s.Start);
        foreach (var series in _series)
        {
            bool observed = false;
            foreach (var (channels, sample) in series.Samples)
            {
                if ((channels.Reported & required) != required) continue;
                int age = (_asOf - sample.Time).Days;
                if ((channels.Valid & required) != required)
                {
                    if (age < MeasurementObservation.WindowDays)
                    {
                        if (lastControl is not { } control || sample.Time >= control) gaps |= required & ~channels.Valid;
                        if (lastGap is not { } previousGap || sample.Time > previousGap) lastGap = sample.Time;
                    }
                    continue;
                }
                observed |= age < MeasurementObservation.WindowDays;
                if (latest == null || sample.Time > latest.CapturedAt || series.Control && sample.Time == latest.CapturedAt)
                    latest = new(source, series.Visit, series.Revision, sample.Frame, sample.Time)
                        { AgeDays = age, FromControl = series.Control };
            }
            if (observed) matches.Add(series);
        }

        if (latest == null) return null;
        // Only a verified control later than the last gap starts a new clean run.
        // Keep the full window count, but never use pre-gap recordings to establish repeatability.
        matches.Sort((a, b) => a.End.CompareTo(b.End));
        int recordings = CountDisjoint(matches);
        int? recovered = lastGap is { } gap && lastControl > gap
            ? CountDisjoint(matches.Where(s => s.Start > gap)) : null;
        return latest with
        {
            LastGap = lastGap,
            RecordingsSinceGap = recovered,
            IncompleteChannels = gaps == 0 ? [] : Bits.Where(p => (gaps & p.Value) != 0).Select(p => p.Key).ToArray(),
            RecordingsInWindow = recordings,
            Reliability = (recovered ?? recordings) switch
            {
                0 => MeasurementReliability.Unknown,
                _ when gaps != 0 => MeasurementReliability.Inconsistent,
                1 => MeasurementReliability.Single,
                _ => MeasurementReliability.Repeated
            }
        };
    }

    // Earliest finishing interval first. Copies, notes and restored versions add no votes.
    private static int CountDisjoint(IEnumerable<Series> ordered)
    {
        int count = 0;
        DateTimeOffset? lastEnd = null;
        foreach (var series in ordered)
        {
            if (series.Start <= lastEnd) continue;
            count++;
            lastEnd = series.End;
        }
        return count;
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
