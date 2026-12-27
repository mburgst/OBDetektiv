using OBDetektiv.Core;

internal static class OfflineInputChecks
{
    private static void CheckExposure(OfflineDiagnosticPackage package, TelemetryRecording before,
        TelemetryRecording after, Action<bool, string> check)
    {
        static TelemetryRecording Load(TelemetryRecording source, double value) => source with
        {
            Frames = source.Frames.Select(f => f with
            {
                Values = f.Values.Select(v => v.Id == "load" ? v with { Value = value, Quality = "external-unverified" } : v).ToArray()
            }).ToArray()
        };
        var first = Load(before, 100);
        var second = Load(after, 90);
        var partial = first with { Frames = [first.Frames[0], before.Frames[1], first.Frames[2]] };
        var interrupted = RepairComparison.Compare(package, partial, second).Rules.Single();
        check(interrupted.Finding == "insufficient-conditions" && interrupted.Conditions.Any(c =>
            c.State == "unknown" && c.Note.Contains("nicht durchgehend")), "Intermittent load must not clear an earlier event");

        var rule = package.Rules.Single();
        var loadOnly = rule with { Id = "load-only", Conditions = [new("load", "%", "gt", 95)] };
        var withLoad = rule with { Id = "high-load", Conditions = [.. rule.Conditions, new("load", "%", "gte", 90)] };
        var withRpm = rule with { Id = "rpm", Conditions = [.. rule.Conditions,
            new("rpm", ObdMode01.Find("rpm")!.Unit, "gte", 1000)] };
        var multiple = RepairComparison.Compare(package with { Rules = [loadOnly, withLoad, withRpm] }, first, second);
        check(multiple.Rules[0].Conditions is [{ State: "unknown" }] &&
            multiple.Rules[0].Finding == "insufficient-conditions", "Load alone cannot be its own opportunity criterion");
        check(multiple.Rules[1].Conditions is [{ State: "covered" }, { Conditions: [{ Minimum: 90, Maximum: 100 }] }] &&
            multiple.Rules[1].Finding == "not-observed-later", "The 100 percent sample belongs to the last inclusive load band");
        check(multiple.Rules[2] is { Finding: "insufficient-observation", Conditions.Length: 0 },
            "A missing RPM channel cannot borrow events from a different rule");

        int runs = OfflineDiagnosticPackages.MaxEvents + 1;
        var start = before.Frames[0].CapturedAt;
        var many = before with { Frames = Enumerable.Range(0, runs * 4).Select(i =>
            (i % 4 == 3 ? after.Frames[0] : before.Frames[0]) with { CapturedAt = start.AddSeconds(i) }).ToArray() };
        var later = after with { Frames = after.Frames.Select(f => f with
            { CapturedAt = f.CapturedAt.AddSeconds(runs * 4) }).ToArray() };
        var truncated = RepairComparison.Compare(package, many, later).Rules.Single();
        check(truncated.Before.OmittedEvents == 1 && truncated.Finding == "insufficient-conditions" &&
            truncated.Conditions.Any(c => c.State == "unknown" && c.Note.Contains("gekürzt")),
            "An omitted event prevents an all-clear despite a fully sampled follow-up");
    }

    // Mutate one field at a time. Each baseline must be accepted before testing invalid variants.
    public static void Run(Action<bool, string> check, OfflineDiagnosticPackage package,
        TelemetryRecording before, TelemetryRecording after)
    {
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true, reason); return; }
            throw new Exception("Unexpected acceptance: " + reason);
        }

        void Invalid<T>(Action<T> validate, T valid, params (string Reason, T Value)[] cases)
        {
            validate(valid);
            foreach (var (reason, value) in cases)
                Reject(() => validate(value), typeof(T).Name + " rejects " + reason);
        }

        const string header = "step;channel;before;during;after\n";
        foreach (var (text, reason) in new[] { (null, "absent"), (" \r\n", "blank"), ("step", "header"),
            (header + "set;16;0;1", "short row"), (header + "unknown;01;0;1;0", "step"),
            (header + "on;03;0;1;0", "channel"), (header + "clutch;16;0;1;0", "pedal in column"),
            (header.PadRight(16001), "over length limit") })
            Reject(() => SignalMatrix.Analyze(text!), "Manual signal matrix rejects " + reason);
        var openBits = SignalMatrix.Analyze((header + "set;01;?; 1 ;").PadRight(16000));
        check(openBits.Evidence.Single() is { Before: null, During: true, After: null },
            "Blank and question-mark phases stay unknown at the matrix size limit");

        string Capture(string schema, string samples) =>
            $"{{\"samples\":{samples},\"schema\":{schema},\"source\":\"manual-unverified\",\"step\":\"set\"}}";
        const string schemaName = "\"autodiag.digital.v1\"";
        foreach (var (json, reason) in new[] { ("[]", "array at root"), (Capture("1", "[]"), "numeric schema"),
            (Capture(schemaName, "{}"), "non-array readings"), (Capture(schemaName, "[null]"), "non-object reading"),
            (Capture(schemaName, "[" + string.Join(",", Enumerable.Repeat("{}", DigitalSignals.MaxSamples + 1)) + "]"), "reading count"),
            (new string('ö', DigitalSignals.MaxBytes / 2 + 1), "encoded byte count") })
            Reject(() => DigitalSignals.Parse(json), "Digital recording rejects " + reason);

        foreach (var (duration, temperature, rpm, expected) in new (int, double?, double?, bool)[]
        {
            (600, 74, 501, true), (599, 74, 501, false), (600, 75, 501, false),
            (600, 74, 500, false), (600, null, 501, false), (600, 74, null, false)
        })
        {
            var sample = before with { Frames = before.Frames.Select((f, index) => f with
            {
                CapturedAt = before.Frames[0].CapturedAt.AddSeconds(index * duration / 2.0),
                Values = f.Values.Select(v => v.Id switch
                {
                    "rpm" when index == 1 && rpm == null => v,
                    "rpm" => v with { Value = rpm ?? 501, Quality = "external-unverified" },
                    "coolant" when index == 2 && temperature == null => v with { Value = null, Quality = "external-missing" },
                    "coolant" => v with { Value = temperature ?? 74 },
                    _ => v
                }).ToArray()
            }).ToArray() };
            if (expected)
            {
                foreach (int missingIndex in new[] { 0, 1, 2 })
                {
                    var interrupted = sample with { Frames = sample.Frames.Select((f, index) => index != missingIndex ? f :
                        f with { Values = f.Values.Select(v => v.Id == "coolant"
                            ? v with { Value = null, Quality = "external-missing" } : v).ToArray() }).ToArray() };
                    var partial = RecordingReview.Analyze(interrupted).Observations;
                    check(!partial.Any(n => n.Contains("zehnminütigen")) && partial.Any(n => n.Contains("Messwertlücken")) &&
                        partial.Any(n => n.StartsWith("Kühlmittel:")) == (missingIndex == 1),
                        $"A missing coolant sample at position {missingIndex} limits the claim about the full interval");
                }
            }
            var observations = RecordingReview.Analyze(sample).Observations;
            check(observations.Any(n => n.Contains("zehnminütigen")) == expected &&
                observations.Any(n => n.StartsWith("Kühlmittel:")) == temperature.HasValue,
                $"Warm-up observation uses measured endpoints, duration and RPM ({duration}, {temperature}, {rpm})");
        }

        const double limit = MeasurementWorkbench.MaxMagnitude;
        var trigger = new TriggerSettings("coolant", "below", 75, 1, 0, 0, 1);
        Invalid<TriggerSettings>(s => TriggerCapture.Review(before, s), trigger,
            ("missing settings", null!), ("unknown channel", trigger with { Metric = "unknown" }),
            ("invalid direction", trigger with { Direction = "both" }),
            ("nonfinite threshold", trigger with { Threshold = double.NaN }),
            ("excessive negative threshold", trigger with { Threshold = -limit - 1 }),
            ("nonfinite hysteresis", trigger with { Hysteresis = double.PositiveInfinity }),
            ("negative hysteresis", trigger with { Hysteresis = -1 }),
            ("excessive hysteresis", trigger with { Hysteresis = limit + 1 }),
            ("nonfinite lead time", trigger with { BeforeSeconds = double.NaN }),
            ("negative lead time", trigger with { BeforeSeconds = -1 }),
            ("excessive lead time", trigger with { BeforeSeconds = 3601 }),
            ("nonfinite follow-up", trigger with { AfterSeconds = double.NaN }),
            ("negative follow-up", trigger with { AfterSeconds = -1 }),
            ("excessive follow-up", trigger with { AfterSeconds = 3601 }),
            ("nonfinite gap", trigger with { MaximumGapSeconds = double.NaN }),
            ("zero gap", trigger with { MaximumGapSeconds = 0 }),
            ("excessive gap", trigger with { MaximumGapSeconds = 3601 }));
        var upper = trigger with { Threshold = limit, Hysteresis = limit, BeforeSeconds = 3600,
            AfterSeconds = 3600, MaximumGapSeconds = 3600 };
        check(TriggerCapture.Review(before, upper).TriggerCount == 0,
            "An initially low value alone does not establish a crossing at the inclusive limits");

        var rule = package.Rules.Single();
        var condition = rule.Conditions.First();
        Invalid<OfflineDiagnosticPackage>(OfflineDiagnosticPackages.Validate, package,
            ("missing package", null!), ("schema", package with { Schema = "next" }),
            ("empty id", package with { Id = "" }), ("invalid version", package with { Version = "1/2" }),
            ("control character", package with { Title = "a\tb" }), ("author", package with { Author = new string('a', 121) }),
            ("license", package with { License = "" }), ("missing provenance", package with { Provenance = " " }),
            ("active scope", package with { Scope = "live" }), ("missing rules", package with { Rules = null! }),
            ("no rules", package with { Rules = [] }),
            ("too many rules", package with { Rules = Enumerable.Range(0, OfflineDiagnosticPackages.MaxRules + 1)
                .Select(i => rule with { Id = "rule-" + i }).ToArray() }));
        Invalid<OfflineEventRule>(r => OfflineDiagnosticPackages.Validate(package with { Rules = [r] }), rule,
            ("missing rule", null!), ("invalid id", rule with { Id = " " }),
            ("title", rule with { Title = "" }), ("rationale", rule with { Rationale = "" }),
            ("next check", rule with { NextCheck = "" }),
            ("earliest time", rule with { EarliestSeconds = -1 }),
            ("span", rule with { MinimumSpanSeconds = 86401 }),
            ("too few frames", rule with { MinimumFrames = 0 }),
            ("too many frames", rule with { MinimumFrames = Telemetry.MaxFrames + 1 }),
            ("gap", rule with { MaximumGapSeconds = 3601 }),
            ("absent conditions", rule with { Conditions = null! }), ("no conditions", rule with { Conditions = [] }),
            ("too many conditions", rule with { Conditions = Enumerable.Repeat(condition, 5).ToArray() }));
        Invalid<EventCondition>(c => OfflineDiagnosticPackages.Validate(package with
            { Rules = [rule with { Conditions = [c] }] }), condition,
            ("absent condition", null!), ("unknown comparison", condition with { Operator = "eq" }),
            ("unit mismatch", condition with { Unit = "V" }), ("excessive threshold", condition with { Threshold = limit + 1 }));
        Reject(() => OfflineDiagnosticPackages.Parse("null"), "Explicitly empty package");
        Reject(() => OfflineDiagnosticPackages.Parse(new string('ä', OfflineDiagnosticPackages.MaxBytes / 2 + 1)),
            "Package size limit counts encoded bytes");

        TelemetryRecording Shift(TelemetryRecording source, int seconds) => source with
        {
            Frames = source.Frames.Select(f => f with { CapturedAt = f.CapturedAt.AddSeconds(seconds) }).ToArray()
        };
        var firstWarm = Shift(after, -10);
        var laterCold = Shift(before, 10);
        string Finding(TelemetryRecording x, TelemetryRecording y) =>
            RepairComparison.Compare(package, x, y).Rules.Single().Finding;
        check(Finding(firstWarm, laterCold) == "observed-later", "Event seen only in follow-up");
        check(Finding(firstWarm, after) == "not-observed-in-either", "No event in two complete intervals");
        check(Finding(before, laterCold) == "observed-in-both", "Event recurs with the same observation opportunity");
        check(Finding(before with { Frames = [before.Frames[0]] }, laterCold) == "insufficient-observation",
            "A short baseline cannot establish a newly appearing event");
        TelemetryRecording WithGap(TelemetryRecording r) => r with
        {
            Frames = [.. r.Frames, r.Frames[^1] with { CapturedAt = r.Frames[^1].CapturedAt.AddSeconds(4) }]
        };
        check(Finding(WithGap(before), after) == "incomplete-data", "Gap after an observed baseline event");
        check(Finding(before, WithGap(after)) == "incomplete-data", "Gap after a complete follow-up interval");

        CheckExposure(package, before, after, check);

        var ui = UiPreferences.Default;
        Invalid<UiPreferences>(UiPreferenceStore.Validate, ui,
            ("schema", ui with { Schema = "v2" }), ("theme", ui with { Theme = "auto" }),
            ("unavailable language", ui with { Language = "xx" }), ("narrow window", ui with { Width = 899 }),
            ("wide window", ui with { Width = 2401 }), ("short window", ui with { Height = 649 }),
            ("tall window", ui with { Height = 1601 }));
        UiPreferenceStore.Validate(ui with { Theme = "light", Language = "en", Width = 900, Height = 650 });
        UiPreferenceStore.Validate(ui with { Theme = "system", Width = 2400, Height = 1600 });
        var preset = new PlotPreset("autodiag.plot-preset.v1", "coolant", "speed", 0);
        foreach (var duration in new[] { 0, 60, 300, 900 }) PlotPresets.Validate(preset with { WindowSeconds = duration });
        Invalid<PlotPreset>(PlotPresets.Validate, preset, ("schema", preset with { Schema = "" }),
            ("first metric", preset with { Primary = "unavailable" }), ("second metric", preset with { Secondary = "" }),
            ("unsupported duration", preset with { WindowSeconds = 59 }));
        foreach (var (quality, label) in new[] {
            ("ok", ""), ("synthetic", ""), ("unsupported", "nicht unterstützt"), ("no-response", "keine Antwort"),
            ("invalid-response", "ungültige Antwort"), ("external-unverified", "importiert"),
            ("external-missing", "fehlt im Import"), ("unknown-state", "unknown-state") })
            check(LiveTiles.StateText(quality) == label, "Tile distinguishes " + quality);
        check(LiveTiles.Format(5.26, "g/s") == "5,3" && LiveTiles.Format(4.2, "kPa") == "4" &&
            LiveTiles.Format(4.2, "unknown") == "4,2", "Tile precision follows metric units");

        var report = new CruiseSession(Scenario.Healthy).Report();
        void Parse(DiagnosticReport r) => ReportJson.Parse(ReportJson.Serialize(r));
        Invalid<DiagnosticReport>(Parse, report,
            ("schema", report with { Schema = "other" }), ("source", report with { Source = "live" }),
            ("unrelated vehicle", report with { Vehicle = "other" }), ("undefined scenario", report with { Scenario = (Scenario)99 }),
            ("missing results", report with { Results = null! }), ("missing findings", report with { Findings = null! }),
            ("no results", report with { Results = [] }));
        var first = report.Results[0];
        void ParseFirst(StepResult s) => Parse(report with { Results = [s, .. report.Results.Skip(1)] });
        Invalid<StepResult>(ParseFirst, first,
            ("absent step", null!), ("duplicate step", report.Results[1]), ("unknown step", first with { Id = "missing" }),
            ("wrong label", first with { Label = "other" }), ("status mismatch", first with { Observation = Observation.Changed }),
            ("undated baseline", first with { Before = false }), ("undated second reading", first with { During = true }));
        var missing = first with { CapturedAt = report.CreatedAt, Observation = Observation.Missing };
        ParseFirst(missing with { During = false });
        ParseFirst(missing with { Before = false });

        var future = DateTimeOffset.UtcNow.AddDays(1);
        var inventory = ModuleInventory.DemoCapture();
        var module = inventory.Modules.First();
        Invalid<InventoryCapture>(c => ModuleInventory.Review(c), inventory,
            ("absent inventory", null!), ("schema", inventory with { Schema = "" }),
            ("source", inventory with { Source = "verified" }), ("no capture time", inventory with { CapturedAt = default }),
            ("future capture", inventory with { CapturedAt = future }), ("missing provenance", inventory with { Provenance = "" }),
            ("long provenance", inventory with { Provenance = new string('a', 501) }),
            ("control character", inventory with { Provenance = "a\tb" }), ("missing modules", inventory with { Modules = null! }),
            ("module count", inventory with { Modules = Enumerable.Repeat(module, VehicleCatalog.Q5.Count + 1).ToArray() }));
        Invalid<ModuleObservation>(m => ModuleInventory.Review(inventory with { Modules = [m] }), module,
            ("missing module", null!), ("address", module with { Address = "xx" }),
            ("gateway status", module with { GatewayStatus = "other" }), ("protocol", module with { Protocol = "other" }),
            ("identity status", module with { IdentityStatus = "other" }));

        var reference = new ReferenceModule("03", "responded", "unknown");
        var scan = new ReferenceScanCapture("autodiag.reference-scan.v1", "simulation", "other",
            "1", "synthetic", report.CreatedAt, [reference]);
        Invalid<ReferenceScanCapture>(ReferenceScans.Validate, scan,
            ("missing scan", null!), ("schema", scan with { Schema = "" }), ("source", scan with { Source = "trusted" }),
            ("tool", scan with { Tool = "" }), ("tool version", scan with { ToolVersion = "" }),
            ("vehicle", scan with { VehicleAlias = "" }), ("time", scan with { CapturedAt = default }),
            ("future time", scan with { CapturedAt = future }), ("missing modules", scan with { Modules = null! }),
            ("module count", scan with { Modules = Enumerable.Repeat(reference, 11).ToArray() }));
        var silent = reference with { Reachability = "no-response" };
        Invalid<ReferenceModule>(m => ReferenceScans.Validate(scan with { Modules = [m] }), reference,
            ("absent entry", null!), ("address", reference with { Address = "xx" }),
            ("reachability", reference with { Reachability = "ok" }), ("installation", reference with { Installation = "yes" }),
            ("part number", reference with { PartNumber = " " }), ("version", reference with { SoftwareVersion = "" }),
            ("protocol", reference with { Protocol = "other" }), ("unobserved part number", silent with { PartNumber = "demo" }),
            ("unobserved version", silent with { SoftwareVersion = "1" }), ("unobserved protocol", silent with { Protocol = "uds" }));

        var identity = Gd101IdentityLab.Sample("19");
        Invalid<Gd101IdCapture>(c => Gd101Identity.Review(c), identity,
            ("missing capture", null!), ("schema", identity with { Schema = "v2" }),
            ("trusted source", identity with { Source = "verified" }), ("alias", identity with { VehicleAlias = " demo" }),
            ("missing timestamp", identity with { CapturedAt = default }), ("future time", identity with { CapturedAt = future }),
            ("address", identity with { Address = "xx" }), ("protocol", identity with { Protocol = "other" }),
            ("transport", identity with { Transport = "other" }), ("route", identity with { RouteEvidence = " " }),
            ("initial control character", identity with { Initial = "\t" }), ("null transcript", identity with { Exchanges = null! }),
            ("transcript count", identity with { Exchanges = [.. identity.Exchanges, identity.Exchanges[0]] }),
            ("invalid request id", identity with { RequestId = "xxx" }), ("invalid response id", identity with { ResponseId = "xxx" }),
            ("identical pair", identity with { ResponseId = identity.RequestId }));
        var exchange = identity.Exchanges[0];
        Invalid<IdExchange>(e => Gd101Identity.Review(identity with { Exchanges = [e, .. identity.Exchanges.Skip(1)] }), exchange,
            ("missing exchange", null!), ("command", exchange with { Command = "" }), ("reply", exchange with { Reply = "\t" }),
            ("start", exchange with { StartMs = 60001 }), ("negative duration", exchange with { ElapsedMs = -1 }),
            ("excessive duration", exchange with { ElapsedMs = 60001 }));
    }
}
