using OBDetektiv.Core;
using OBDetektiv.History;

internal static class ControlProfileChecks
{
    // Synthetic imported readings. Only the ELM format can document individual response times.
    internal static void Verify(HistoryStore store, VisitSnapshot[] rows, Action<bool, string> check)
    {
        var now = DateTimeOffset.UtcNow;
        string AddProfile() => store.AddVehicle("Same", "Test", "unknown", 2010, "unknown").Id;
        var baro = ObdMode01.Find("baro")!;
        TelemetryRecording Series(int row, DateTimeOffset start, bool gap = false)
        {
            var template = rows[row].Recording!.Value;
            var pressure = new Measurement(baro.Key, baro.Label, baro.Unit, gap ? null : 100, gap ? "no-response" : "ok");
            return template with
            {
                Source = ElmLive.Source,
                Frames = template.Frames.Select((f, i) => new TelemetryFrame(start.AddSeconds(i), [.. f.Values, pressure])).ToArray()
            };
        }

        TelemetryRecording Pair(int days, int? offset = 0, bool moving = false)
        {
            var t = now.AddDays(-days);
            var series = Series(0, t);
            var values = series.Frames[0].Values.Select(m => m.Id switch
            {
                "speed" => m with { Value = moving ? 1 : 0 },
                "rpm" => m with { Value = 0 },
                "map" => m with { Value = 100, ReceivedUtc = t },
                "baro" => m with { ReceivedUtc = offset == null ? null : t.AddMilliseconds(-offset.Value) },
                _ => m
            }).ToArray();
            return series with { Frames = [new(t, values)] };
        }

        VisitIndex Create(string? owner, string vehicle = "Demo")
        {
            var visit = rows[0] with { Id = Guid.NewGuid(), ProfileId = owner, Origin = VisitOrigin.Import, Vehicle = vehicle };
            VisitIndex head = null!;
            for (int i = 0; i < rows.Length; i++)
                head = store.SaveVisit(visit with { Recording = new(Guid.NewGuid(), Series(i, visit.Started.AddMinutes(i))) }, i);
            return head;
        }

        string profile = AddProfile();
        var head = Create(profile);
        void Add(TelemetryRecording recording) => store.SaveVisit(rows[0] with
        {
            Id = Guid.NewGuid(), ProfileId = profile, Origin = VisitOrigin.Import, Recording = new(Guid.NewGuid(), recording)
        }, 0);
        ManeuverRecurrence Review(VisitIndex visit) => new HistoryStore(store.DatabasePath).ReviewVisitManeuvers(visit.Id, visit.ProfileId);
        int index = Review(head).Findings.Select(f => f.MetricId).ToList().IndexOf("map");
        ManeuverCheckPlan Plan(ManeuverRecurrence report) => report.Findings[index].Plan;
        ManeuverRecurrence Save(ManeuverRecurrence before, string cause, TelemetryRecording? control = null) =>
            store.SetManeuverCheck(head.Id, profile, false, before.ReviewId!, index + 1, cause, CheckOutcome.Inconclusive, control: control);
        void Reject(Action write, string reason)
        {
            try { write(); check(false, reason); }
            catch (InvalidOperationException) { check(true, reason); }
        }

        Add(Pair(100));
        var old = Save(Review(head), "measurement");
        var pair = Plan(old).CaptureFor("measurement")!;
        var unknown = ManeuverCheckEvaluation.For(old.Findings[index], "unknown", countercheck: true);
        check(unknown.Suggestion.Outcome == CheckOutcome.Inconclusive && unknown.Capture == null,
            "An unsupported countercheck cannot invent a capture plan");
        var newer = new ProfileMeasurements(now);
        newer.Observe(1, rows[0] with { Recording = new(Guid.NewGuid(), Pair(1)) });
        var previous = pair.Observation!.CapturedAt;
        var earlier = new ControlEvidence(previous, previous, 1, previous, ["map", "baro"], true);
        var middle = now.AddDays(-3);
        check(newer.Preview(pair, earlier) == null &&
            newer.Preview(pair, earlier with { Start = middle, End = middle, CapturedAt = middle }) == null &&
            newer.Find(pair) is { FromControl: false, RecordingsInWindow: 1 },
            "A stale pressure plan cannot replace a newer independent measurement");
        ControlBoundaryChecks.Verify(pair, head, now, check);
        check(pair.PressureControl && ManeuverCaptureReview.Manual(pair, "100", "100", "Test").Reassessment == null,
            "An unverified manual pair cannot confirm acquisition");
        foreach (var invalid in new[] { Pair(1, null), Pair(1, 1), Pair(1, moving: true), Pair(-1), Pair(91),
            Pair(1) with { Vehicle = "Other" }, Pair(1) with { Stop = new("map", "timeout") } })
            Reject(() => Save(old, "measurement", invalid), "A failed pressure control cannot update the check or profile");
        var intermittent = Pair(2) with { Frames = [Pair(2).Frames[0], Pair(1, 1).Frames[0]] };
        check(ManeuverCaptureReview.Inspect(old, index + 1, intermittent, "measurement") is
            { Complete: true, Reassessment: null } mixedPair && mixedPair.Summary.Contains("Lücken"),
            "A valid pair embedded in intermittent readings cannot certify the source");
        var valid = Pair(5);
        try
        {
            store.SetManeuverCheck(head.Id, profile, false, old.ReviewId!, index + 1, "measurement", null, control: valid);
            check(false, "Cannot clear a decision and add a control simultaneously");
        }
        catch (InvalidDataException) { check(true, "Reset refuses an attached control"); }
        var preview = ManeuverCaptureReview.Inspect(old, index + 1, valid, "measurement");
        check(preview is { Reassessment: { Before: MeasurementReliability.Unknown, After: MeasurementReliability.Single }, Suggestion.Source: "recording-capture" } &&
            HistoryBackup.Verify(store.DatabasePath).SchemaVersion == 5 && Review(head).ReviewId == old.ReviewId,
            "Preview and rejected writes preserve the schema, review token and evidence");

        var saved = Save(old, "measurement", valid);
        var reopened = Review(head);
        var observation = reopened.DetectedSources!.Single(s => s.Source == CountercheckSource.Pressure);
        check(saved.Reassessment is { After: MeasurementReliability.Single, ChannelIds: ["map", "baro"] } &&
            observation is { FromControl: true, Reliability: MeasurementReliability.Single, Frame: 1, Revision: 3 } &&
            observation.CapturedAt == valid.Frames[0].CapturedAt && Plan(reopened).CaptureFor("measurement")!.Control == null &&
            reopened.Recordings.SequenceEqual(old.Recordings) && store.LoadVisit(head.Id, profile).Index == head,
            "Reopening retains the pressure control without changing the comparison or the visit");
        Reject(() => Save(old, "measurement", valid), "A stale check cannot submit the same control twice");
        Reject(() => Save(reopened, "measurement", valid), "An already refreshed source cannot accept another copy");
        check(Review(Create(profile)).DetectedSources!.Any(s => s.Source == CountercheckSource.Pressure && s.FromControl) &&
            !Review(Create(AddProfile())).DetectedSources!.Any(s => s.FromControl) &&
            !Review(Create(profile, "Other")).DetectedSources!.Any(s => s.FromControl),
            "Only compatible visits of the exact profile inherit the control");
        var copy = Path.ChangeExtension(store.DatabasePath, "backup.db");
        check(HistoryBackup.Copy(store.DatabasePath, copy).SchemaVersion == 7 &&
            new HistoryStore(copy).ReviewVisitManeuvers(head.Id, profile).DetectedSources!.Any(s => s.FromControl),
            "The validated schema 7 backup includes profile controls");
        ControlBoundaryChecks.DamagedCopy(copy, head, check);
        check(!ProfileMeasurements.HasGap(new(now, now, 1, now, ["map", "baro"], true), rows[0].Recording!.Value),
            "An unrequested pressure channel is not a failed control");

        Add(Series(1, now.AddDays(-8)));
        Add(Series(1, now.AddDays(-6), gap: true));
        var mixed = Save(Review(head), "conditions");
        var current = Series(2, now.AddDays(-4));
        var older = Series(2, now.AddDays(-7));
        Reject(() => Save(mixed, "conditions", older), "An earlier success cannot clear a later channel gap");
        var interrupted = current with { Frames = [.. current.Frames, Series(2, now.AddDays(-3), gap: true).Frames[0]] };
        Reject(() => Save(mixed, "conditions", interrupted), "A good segment cannot hide a later failed channel");
        var refreshed = Save(mixed, "conditions", current);
        MeasurementObservation Conditions() => Plan(Review(head)).Counterchecks.Single(c => c.CauseId == "conditions").Observation!;
        check(refreshed.Reassessment is { Before: MeasurementReliability.Inconsistent, After: MeasurementReliability.Single } &&
            Conditions() is { Preferred: true, RecordingsSinceGap: 1, Reliability: MeasurementReliability.Single } &&
            Plan(refreshed).CaptureFor("conditions")!.Control == null,
            "The current control starts a new clean run without counting successes before the gap");
        Add(current);
        check(Conditions() is { RecordingsSinceGap: 1, Reliability: MeasurementReliability.Single }, "Importing a control as a visit cannot duplicate it");
        Add(Series(2, now.AddDays(-3)));
        check(Conditions() is { RecordingsSinceGap: 2, Reliability: MeasurementReliability.Repeated }, "A second disjoint success confirms repeatability");
        Add(Series(2, now.AddDays(-2), gap: true));
        check(Conditions() is { Preferred: false, Reliability: MeasurementReliability.Inconsistent } &&
            Plan(Review(head)).CaptureFor("conditions")!.Control?.ChannelIds is ["baro"],
            "A later failure reopens the exact control even after recovery");
        var pending = Plan(Review(head)).CaptureFor("conditions")!;
        var gap = Conditions().LastGap!.Value;
        var evidence = new ControlEvidence(gap, gap, 1, gap, pending.Channels.Select(c => c.Id).ToArray(), false);
        check(Review(head).Findings[index].Measurements!.Preview(pending, evidence) == null,
            "The exact time of a failed channel cannot be its own recovery");
        Add(Series(0, now.AddDays(-1), gap: true));
        check(Conditions().LastGap > gap && Conditions().Reliability == MeasurementReliability.Inconsistent,
            "The latest of two failures remains decisive independent of input order");

        var detached = Create(null);
        var noProfile = store.SetManeuverCheck(detached.Id, null, false, Review(detached).ReviewId!,
            index + 1, "conditions", CheckOutcome.Inconclusive);
        check(Plan(noProfile).CaptureFor("conditions") is { AcceptsRecording: true },
            "A comparison without a profile still allows a recording");
        Reject(() => store.SetManeuverCheck(detached.Id, null, false, noProfile.ReviewId!, index + 1,
            "conditions", CheckOutcome.Inconclusive, control: current),
            "An unassigned visit cannot store a profile control");
        check(Review(detached).ReviewId == noProfile.ReviewId,
            "An unassigned control leaves the original decision unchanged");
    }
}
