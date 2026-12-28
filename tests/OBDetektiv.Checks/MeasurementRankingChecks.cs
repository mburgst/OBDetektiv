using OBDetektiv.Core;
using static OBDetektiv.Core.MeasurementRecency;

internal static class MeasurementRankingChecks
{
    // One fixed evaluation instant. Frame times, never revision times, determine the age.
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(50);

    internal static void Verify(RecurringManeuverFinding peers, RecurringManeuverFinding complete, Action<bool, string> check)
    {
        var capture = peers.Plan.CaptureFor("conditions")!;
        var pair = peers.Plan.CaptureFor("measurement")!;
        ProfileMeasurements History(params TelemetryFrame[] frames)
        {
            var history = new ProfileMeasurements(Now);
            foreach (var frame in frames) Add(history, frame);
            return history;
        }

        ManeuverCheckPlan Plan(ProfileMeasurements history) => (peers with { Measurements = history }).Plan;

        foreach (var (days, recency) in new[] { (0, Recent), (29, Recent), (30, Aging), (89, Aging), (90, Historical) })
        {
            var history = History(Frame(days));
            var evidence = history.Find(capture)!;
            check(evidence.AgeDays == days && evidence.Recency == recency && evidence.Preferred == (days < 90) &&
                evidence.Reliability == (days < 90 ? MeasurementReliability.Single : MeasurementReliability.Unknown) &&
                Plan(history).RecommendedCountercheckId == (days < 90 ? "conditions" : "measurement"),
                $"Capture age {days} days controls the advantage over an unknown faster option");
            var control = Plan(history).CaptureFor("conditions")!.Control;
            check(days < 90 ? control == null : control is { Trigger: MeasurementControlTrigger.Historical } &&
                control.ChannelIds.SequenceEqual(capture.Channels.Select(c => c.Id)) && control.Reason.Contains("90 Tage"),
                $"Only historical evidence prompts a control of the entire channel set ({days} days)");
        }

        var stale = History(Frame(91));
        var regular = (complete with { Measurements = stale }).Plan;
        check(complete.Plan.Capture == null && regular.Capture is { CauseId: "air-path", Control.Trigger: MeasurementControlTrigger.Historical } &&
            regular.Suggestion == complete.Plan.Suggestion && regular.Completed.Count == 0 &&
            (complete with { Measurements = History(Frame(2)) }).Plan.Capture == null &&
            (complete with { Measurements = stale, Resources = new(14) }).Plan.Capture == null,
            "An old but conclusive comparison offers an optional control without changing the existing suggestion");
        check((peers with { Measurements = stale, Resources = new(5) }).Plan.CaptureFor("conditions") is { Control: null } &&
            (peers with { Measurements = stale, Resources = new(null, CountercheckSource.Basic) })
                .Plan.CaptureFor("conditions") is { Control: null },
            "Deferred checks remain manually accessible without a control recommendation");

        var future = Frame(-1);
        var unknown = Frame(0) with { CapturedAt = default };
        check(History(unknown, future).Sources().Count == 0 &&
            History(Frame(3), future).Find(capture)?.AgeDays == 3, "Missing and future times cannot refresh historical evidence");
        var shifted = Frame(30) with { CapturedAt = Now.AddDays(-30).AddTicks(1).ToOffset(TimeSpan.FromHours(-3)) };
        check(History(shifted).Find(capture)?.Recency == Recent, "Age uses elapsed time across UTC offsets");

        var duplicate = History(Frame(2, stopped: true));
        Add(duplicate, Frame(3), Frame(2, stopped: true));
        Add(duplicate, Frame(2, stopped: true));
        check(duplicate.Find(capture) is { RecordingsInWindow: 1, Reliability: MeasurementReliability.Single } &&
            duplicate.Find(pair) is { RecordingsInWindow: 1, Reliability: MeasurementReliability.Single } &&
            Plan(duplicate).RecommendedCountercheckId == "measurement",
            "Overlapping series, copies and extra frames do not multiply evidence or defeat the shorter duration");
        Add(duplicate, Frame(1));
        check(duplicate.Find(capture) is { RecordingsInWindow: 2, Reliability: MeasurementReliability.Repeated } &&
            duplicate.Find(pair)?.Reliability == MeasurementReliability.Single && Plan(duplicate).RecommendedCountercheckId == "conditions",
            "A second disjoint recording wins over a single pressure observation within the same age group");

        var newer = History(Frame(1), Frame(65, stopped: true), Frame(45, stopped: true));
        check(newer.Find(pair) is { Recency: Aging, Reliability: MeasurementReliability.Repeated } &&
            newer.Find(capture) is { Recency: Recent, Reliability: MeasurementReliability.Repeated } &&
            Plan(newer).RecommendedCountercheckId == "conditions",
            "A more recent channel combination wins over an older repeated pressure pair");
        check((peers with { Measurements = newer, Resources = new(5) }).Plan.RecommendedCountercheckId == "measurement",
            "Historical reliability cannot override the time budget");

        var gaps = History(Frame(3), Frame(2), Frame(1, missing: "baro"));
        check(gaps.Find(capture) is { Reliability: MeasurementReliability.Inconsistent, RecordingsInWindow: 2, Preferred: false } &&
            gaps.Sources().Single(s => s.Source == CountercheckSource.Basic).Reliability == MeasurementReliability.Repeated &&
            Plan(gaps).RecommendedCountercheckId == "measurement",
            "A reported gap affects only checks requiring that channel and removes the ranking bonus");
        var focused = Plan(gaps).CaptureFor("conditions")!;
        check(focused.Control is { Trigger: MeasurementControlTrigger.Inconsistent, ChannelIds: ["baro"] } warning &&
            warning.Instruction.Contains("Umgebungsdruck (kPa)") && focused.Channels.Any(c => c.Id == "map") &&
            Plan(gaps).CaptureFor("measurement")!.Control == null,
            "Only the unreliable channel is highlighted and the full recording requirements remain");
        Add(gaps, Frame(0, missing: "load"));
        check(Plan(gaps).CaptureFor("conditions")!.Control!.ChannelIds.Order().SequenceEqual(["baro", "load"]),
            "Separate gaps are named once each without assembling values across frames");
        var pressure = History(Frame(3, stopped: true), Frame(2, stopped: true, missing: "baro"));
        check(Plan(pressure).CaptureFor("measurement")!.Control is
            { Trigger: MeasurementControlTrigger.Inconsistent, ChannelIds: ["map", "baro"] } pairControl &&
            pairControl.Instruction.Contains("0 km/h") && pairControl.Instruction.Contains("Antwortzeiten") &&
            ManeuverCaptureReview.Manual(pair, "100", "100", "Test").Suggestion?.Source == "manual-unverified",
            "A pressure control requires documented simultaneity and manual values never certify the channel");
        check(Plan(History(Frame(0, missing: "map"), future, unknown)).Counterchecks.All(c => c.Capture?.Control == null),
            "Failed attempts without a valid observation do not establish an unreliable profile capability");
        var expired = History(Frame(2), Frame(90, missing: "baro"), Frame(95));
        check(expired.Find(capture) is { RecordingsInWindow: 1, Reliability: MeasurementReliability.Single },
            "Old incomplete and successful observations both drop out of the reliability window");
        var omitted = Frame(1);
        Add(expired, omitted with { Values = omitted.Values.Where(m => m.Id != "baro").ToArray() });
        check(expired.Find(capture)?.Reliability == MeasurementReliability.Single && Plan(expired).CaptureFor("conditions")!.Control == null, "An unrequested optional channel does not indicate failure");
    }

    private static TelemetryFrame Frame(int days, bool stopped = false, string? missing = null)
    {
        var time = Now.AddDays(-days);
        var values = ObdMode01.Live(true).Select(p => p.Key == missing ? ObdMode01.Missing(p, "no-response")
            : new Measurement(p.Key, p.Label, p.Unit, stopped && p.Key is "rpm" or "speed" ? 0 : 1, "ok")
            {
                ReceivedUtc = stopped && p.Key is "map" or "baro" ? time : null
            }).ToArray();
        return new(time, values);
    }

    private static void Add(ProfileMeasurements history, params TelemetryFrame[] frames)
    {
        var series = Telemetry.MakeDemo(1) with { Source = ElmLive.Source, Frames = frames };
        Telemetry.Validate(series);
        history.Observe(1, new(Guid.NewGuid(), null, Now, VisitOrigin.Experimental, "Test", "", "", "", "", null,
            "", new(Guid.NewGuid(), series), null, null, null));
    }
}
