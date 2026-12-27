namespace OBDetektiv.Core;

public sealed record ManeuverRecording(int Number, Guid VisitId, long Revision, Guid Acquisition,
    DateTimeOffset Start, DateTimeOffset End);

public sealed record ManeuverHit(int Recording, int FirstFrame, int LastFrame, double Difference,
    double MedianDifference, double Threshold, bool ContextChanged, int? AirflowDirection);

public sealed record RecurringManeuverFinding(ManeuverSection Reference, string MetricId, string Label, string Unit,
    bool Higher, IReadOnlyList<ManeuverHit> Hits, int Opposite, int BelowThreshold, int Notices, int Unassessed,
    int WithoutMatch, string PossibleCause, string Counterevidence, string NextCheck)
{
    public int Assessed => Hits.Count + Opposite + BelowThreshold + Notices;
}

public sealed record ManeuverRecurrence(bool AcrossProfile, VisitOrigin Origin, string? Source,
    IReadOnlyList<ManeuverRecording> Recordings, int OutsideWindow, int WithoutData, int Incompatible,
    int Overlapping, IReadOnlyList<RecurringManeuverFinding> Findings)
{
    public const int WindowSize = 32;
    public const string Limitation = "Auch die erste Messreihe kann abweichen. Wiederholungen sind keine " +
        "unabhängige Bestätigung einer Ursache und kein Nachweis eines Defekts oder einer Reparatur.";

    // The store supplies validated versions in save order. Keep only the reference and the current
    // candidate in memory. A visit acquisition can span several distinct recordings.
    public static ManeuverRecurrence Analyze(VisitSnapshot anchor, bool acrossProfile, int outsideWindow,
        IEnumerable<(long Revision, VisitSnapshot Visit)> versions, CancellationToken cancellation = default)
    {
        if (acrossProfile && anchor.ProfileId == null)
            throw new InvalidOperationException("Für den Vergleich mehrerer Termine ist ein Fahrzeugprofil erforderlich.");

        var recordings = new List<ManeuverRecording>();
        var tracks = new Dictionary<(int FirstFrame, string Id), Track>();
        var source = anchor.Recording?.Value.Source;
        var vehicle = anchor.Recording?.Value.Vehicle;
        TelemetryRecording? reference = null;
        IReadOnlyList<ManeuverSection> referenceSections = [];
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
            if (visit.Origin != anchor.Origin || visit.Vehicle != anchor.Vehicle ||
                (source != null && (recording.Source != source || recording.Vehicle != vehicle)))
            {
                incompatible++;
                continue;
            }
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
            int number = recordings.Count + 1;
            recordings.Add(new(number, visit.Id, revision, observation.Acquisition, start, end));
            if (reference == null)
            {
                reference = recording;
                referenceSections = sections;
                source = recording.Source;
                vehicle = recording.Vehicle;
                continue;
            }
            foreach (var pair in ManeuverComparison.Match(reference, referenceSections, recording, sections, includeSingles: false))
            {
                bool contextChanged = pair.Metrics.Any(m => m.Id is ("rpm" or "load" or "speed" or "ambient" or "baro") &&
                    m.Assessment?.Level == FindingLevel.Notice);
                var air = pair.Metrics.FirstOrDefault(m => m.Id == "maf" && m.Assessment?.Level == FindingLevel.Abnormal);
                foreach (var metric in pair.Metrics)
                {
                    var key = (pair.Before!.FirstFrame, metric.Id);
                    if (!tracks.TryGetValue(key, out var track))
                        tracks[key] = track = new(pair.Before, metric.Id, metric.Label, metric.Unit);
                    track.Add(number, pair.After!, metric, contextChanged, air?.Difference);
                }
            }
        }

        var findings = tracks.Values.SelectMany(t => t.Findings(recordings.Count - 1))
            .OrderByDescending(f => f.Hits.Count).ThenBy(f => f.Opposite).ThenBy(f => f.Reference.FirstFrame)
            .ThenBy(f => f.MetricId, StringComparer.Ordinal).ToArray();
        return new(acrossProfile, anchor.Origin, source, recordings, outsideWindow, withoutData, incompatible, overlapping, findings);
    }

    // The one-to-one matcher contributes at most one observation per recording and reference section.
    private sealed class Track(ManeuverSection section, string id, string label, string unit)
    {
        private readonly List<ManeuverHit> _hits = [];
        private int _normal, _notices, _open;
        private string _nextCheck = "";

        public void Add(int number, ManeuverSection other, ManeuverMetric metric, bool contextChanged, double? air)
        {
            switch (metric.Assessment)
            {
                case { Level: FindingLevel.Abnormal, MedianDifference: double median, Threshold: double threshold } finding:
                    _hits.Add(new(number, other.FirstFrame, other.LastFrame, metric.Difference!.Value, median, threshold,
                        contextChanged, id == "map" && air.HasValue ? Math.Sign(air.Value) : null));
                    _nextCheck = finding.NextCheck;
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
                var (cause, counter) = ManeuverCauses.Explain(section, id, direction.Key, hits, opposite, _normal);
                yield return new(section, id, label, unit, direction.Key, hits, opposite, _normal, _notices,
                    _open, unmatched, cause, counter, _nextCheck);
            }
        }
    }
}
