namespace OBDetektiv.Core;

public sealed record ManeuverRecording(int Number, Guid VisitId, long Revision, Guid Acquisition,
    DateTimeOffset Start, DateTimeOffset End);

public sealed record ManeuverHit(int Recording, int FirstFrame, int LastFrame, double Difference,
    double MedianDifference, double Threshold, bool ContextChanged, int? AirflowDirection,
    int? PressureDirection, IReadOnlyList<string> ContextSignals)
{
    internal ManeuverSample? Sample { get; init; }
}

public sealed record RecurringManeuverFinding(ManeuverSection Reference, string MetricId, string Label, string Unit,
    bool Higher, IReadOnlyList<ManeuverHit> Hits, int Opposite, int BelowThreshold, int Notices, int Unassessed,
    int WithoutMatch, string Counterevidence, IReadOnlyList<ManeuverHypothesis> Hypotheses)
{
    public string PossibleCause => Hypotheses[0].Title;
    public ManeuverRecommendation Recommendation => ManeuverRecommendation.For(this);
    public string NextCheck => Recommendation.Step;
    public CountercheckResources Resources { get; init; } = new();
    public ManeuverCheckPlan Plan => ManeuverCheckPlan.For(this);
    internal IReadOnlyList<ManeuverMeasurements> ReferenceSections { get; init; } = [];
    internal ProfileMeasurements? Measurements { get; init; }
    internal bool Conflicting => Opposite > 0 || Notices > 0 || BelowThreshold >= Hits.Count;
    public int Assessed => Hits.Count + Opposite + BelowThreshold + Notices;
}

public sealed record ManeuverRecurrence(bool AcrossProfile, VisitOrigin Origin, string? Source,
    IReadOnlyList<ManeuverRecording> Recordings, int OutsideWindow, int WithoutData, int Incompatible,
    int Overlapping, IReadOnlyList<RecurringManeuverFinding> Findings)
{
    internal IReadOnlyList<ManeuverMeasurements> Baseline { get; init; } = [];
    internal string? RecordedVehicle { get; init; }
    public IReadOnlyList<MeasurementObservation>? DetectedSources { get; init; }
    public int UnreadableProfileVersions { get; init; }
    public string? ReviewId { get; init; }
    public MeasurementReassessment? Reassessment { get; init; }
    public const int WindowSize = 32;
    public const string Limitation = "Auch die erste Messreihe kann abweichen. Wiederholungen sind keine " +
        "unabhängige Bestätigung einer Ursache und kein Nachweis eines Defekts oder einer Reparatur.";

    // The store supplies validated versions in save order. Keep only the reference and the current
    // candidate in memory. A visit acquisition can span several distinct recordings.
    public static ManeuverRecurrence Analyze(VisitSnapshot anchor, bool acrossProfile, int outsideWindow,
        IEnumerable<(long Revision, VisitSnapshot Visit)> versions, CancellationToken cancellation = default,
        Action<VisitSnapshot>? onRecording = null,
        IEnumerable<(long Revision, VisitSnapshot Visit)>? profileHistory = null)
    {
        if (acrossProfile && anchor.ProfileId == null)
            throw new InvalidOperationException("Für den Vergleich mehrerer Termine ist ein Fahrzeugprofil erforderlich.");

        var recordings = new List<ManeuverRecording>();
        var tracks = new Dictionary<(int FirstFrame, string Id), Track>();
        var source = anchor.Recording?.Value.Source;
        var vehicle = anchor.Recording?.Value.Vehicle;
        var measurements = anchor.ProfileId == null ? null : new ProfileMeasurements();
        bool Compatible(VisitSnapshot visit, TelemetryRecording recording) =>
            visit.ProfileId == anchor.ProfileId && visit.Origin == anchor.Origin && visit.Vehicle == anchor.Vehicle &&
            (source == null || recording.Source == source && recording.Vehicle == vehicle);

        TelemetryRecording? reference = null;
        IReadOnlyList<ManeuverMeasurements> referenceSections = [];
        int withoutData = 0, incompatible = 0, overlapping = 0;
        foreach (var (revision, visit) in versions)
        {
            cancellation.ThrowIfCancellationRequested();
            if (visit.ProfileId != anchor.ProfileId || (!acrossProfile && (visit.Id != anchor.Id || visit.Started != anchor.Started)))
                throw new InvalidDataException("Messreihe gehört nicht zum gewählten Vergleich.");
            if (visit.Recording is not { Value: var recording } observation)
            {
                withoutData++;
                continue;
            }
            if (!Compatible(visit, recording))
            {
                incompatible++;
                continue;
            }
            if (source != null) measurements?.Observe(revision, visit);
            var start = recording.Frames[0].CapturedAt;
            var end = recording.Frames[^1].CapturedAt;
            if (recordings.Any(r => start <= r.End && end >= r.Start))
            {
                overlapping++;
                continue;
            }
            var sections = ManeuverDetector.Find(recording, out _);
            if (sections.Count == 0)
            {
                withoutData++;
                continue;
            }
            onRecording?.Invoke(visit);
            int number = recordings.Count + 1;
            recordings.Add(new(number, visit.Id, revision, observation.Acquisition, start, end));
            if (reference == null)
            {
                reference = recording;
                referenceSections = sections.Select(s => ManeuverMeasurements.Read(recording, s)).ToArray();
                if (source == null) measurements?.Observe(revision, visit);
                source = recording.Source;
                vehicle = recording.Vehicle;
                continue;
            }
            var pairs = ManeuverComparison.Match(referenceSections, recording, sections, includeSingles: false);
            foreach (var sample in ManeuverSample.Collect(reference, recording, pairs))
            {
                var pair = sample.Match;
                var context = pair.Metrics.Where(m => m.Id is ("rpm" or "load" or "speed" or "ambient" or "baro") &&
                    m.Assessment?.Level == FindingLevel.Notice).ToArray();
                var signals = context.Where(m => m.Assessment!.ConfirmedContextShift).Select(m => m.Id).ToArray();
                int? Direction(string id) => pair.Metrics.FirstOrDefault(m => m.Id == id &&
                    m.Assessment?.Level == FindingLevel.Abnormal)?.Difference is double d ? Math.Sign(d) : null;
                foreach (var metric in pair.Metrics)
                {
                    var key = (pair.Before!.FirstFrame, metric.Id);
                    if (!tracks.TryGetValue(key, out var track))
                        tracks[key] = track = new(pair.Before, metric.Id, metric.Label, metric.Unit);
                    track.Add(number, sample, metric, context.Length > 0, signals,
                        metric.Id == "map" ? Direction("maf") : metric.Id == "maf" ? Direction("map") : null);
                }
            }
        }

        var findings = tracks.Values.SelectMany(t => t.Findings(recordings.Count - 1))
            .OrderByDescending(f => f.Hits.Count).ThenBy(f => f.Opposite).ThenBy(f => f.Reference.FirstFrame)
            .ThenBy(f => f.MetricId, StringComparer.Ordinal)
            .Select(f => f with { ReferenceSections = referenceSections, Measurements = measurements }).ToArray();

        // Other visits may establish channel availability, but never participate in this diagnosis.
        if (measurements != null && findings.Length > 0 && profileHistory != null)
            foreach (var (revision, visit) in profileHistory)
            {
                cancellation.ThrowIfCancellationRequested();
                if (visit.Recording is { Value: var recording } && Compatible(visit, recording))
                    measurements.Observe(revision, visit);
            }
        return new(acrossProfile, anchor.Origin, source, recordings, outsideWindow, withoutData, incompatible, overlapping, findings)
            { RecordedVehicle = vehicle, Baseline = referenceSections, DetectedSources = measurements?.Sources() };
    }

    // The one-to-one matcher contributes at most one observation per recording and reference section.
    private sealed class Track(ManeuverSection section, string id, string label, string unit)
    {
        private readonly List<ManeuverHit> _hits = [];
        private int _normal, _notices, _open;

        public void Add(int number, ManeuverSample sample, ManeuverMetric metric, bool contextChanged,
            string[] signals, int? companion)
        {
            switch (metric.Assessment)
            {
                case { Level: FindingLevel.Abnormal, MedianDifference: double median, Threshold: double threshold }:
                    var other = sample.Match.After!;
                    _hits.Add(new(number, other.FirstFrame, other.LastFrame, metric.Difference!.Value, median, threshold,
                        contextChanged, id == "map" ? companion : null, id == "maf" ? companion : null, signals)
                        { Sample = sample });
                    break;
                case { Level: FindingLevel.Normal }: _normal++; break;
                case { Level: FindingLevel.Notice }: _notices++; break;
                default: _open++; break;
            }
        }

        public IEnumerable<RecurringManeuverFinding> Findings(int candidates)
        {
            if (_hits.Count < 2) yield break;
            foreach (var direction in _hits.GroupBy(hit => hit.Difference > 0))
            {
                var hits = direction.ToArray();
                if (hits.Length < 2) continue;
                int opposite = _hits.Count - hits.Length;
                int unmatched = candidates - _hits.Count - _normal - _notices - _open;
                var (hypotheses, counter) = ManeuverCauses.Explain(section, id, direction.Key, hits, opposite, _normal);
                yield return new(section, id, label, unit, direction.Key, hits, opposite, _normal, _notices,
                    _open, unmatched, counter, hypotheses);
            }
        }
    }
}
