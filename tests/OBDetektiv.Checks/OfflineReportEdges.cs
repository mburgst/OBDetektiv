using OBDetektiv.Core;
using System.Text;

internal static class OfflineReportEdges
{
    internal static void Verify(Action<bool, string> check)
    {
        void Invalid(Action test, string reason)
        {
            try { test(); }
            catch (InvalidDataException) { check(true, reason); return; }
            check(false, "Unexpected acceptance: " + reason);
        }

        Invalid(() => OfflineUdsTrace.Evaluate(UdsReadOperation.PartNumber, new ScriptedReadTransport(null!)),
            "A broken transport must not become an empty response");
        Invalid(() => VirtualVehicleLab.Run("healthy", null!), "Missing completed check list");
        Invalid(() => VirtualVehicleLab.Run("healthy", Enumerable.Repeat("x", VirtualVehicleLab.Checks.Count + 1).ToArray()),
            "Oversize completed list");
        Invalid(() => UiPreferenceStore.Parse("null"u8), "Null preferences cannot replace defaults");
        check(FaultSearch.FilterCodes(["P0562"], null).Single() == "P0562", "No filter retains all codes");

        var read = FaultObservation.Index([new(DateTimeOffset.UnixEpoch, true, [new("confirmed", true, [])])]).Single();
        check(!read.Covers(FaultLists.None) && read.Covers(FaultLists.Confirmed),
            "No requested lists cannot establish coverage even after a confirmed read");
        var faultCase = FaultCases.Review(FaultCases.Demo());
        var group = faultCase.FreezeFrames.Single();
        var sample = group.Samples.First(s => s.Measurement != null);
        var unavailable = sample.Measurement! with { Value = null, Quality = "missing", Raw = null };
        var gap = faultCase with { FreezeFrames = [group with { Samples = [sample with { Measurement = unavailable }] }] };
        check(FaultCases.Summary(gap).Contains(unavailable.Label + ": unbekannt") &&
            System.Net.WebUtility.HtmlDecode(FaultCases.Html(gap)).Contains("<td>– " + unavailable.Unit),
            "A missing freeze-frame reading stays unknown in both representations");
        var band = new ConditionBand("fixture-unknown", 2, 4, "V").ToString();
        check(band.Trim() == "2–4 V", "An unknown catalog key has no invented signal label");
        var demo = Telemetry.MakeDemo(40);
        var elm = ElmLiveLab.Run("warm-idle").Result.Recording!;
        var external = demo with { Source = ExternalMeasurements.Source, Frames = demo.Frames.Select(f =>
            f with { Values = f.Values.Select(v => v.Id is "rpm" or "speed" or "load"
                ? v with { Value = null, Quality = "external-missing", Raw = null }
                : v with { Value = v.Id == "coolant" ? 85 : v.Value, Quality = "external-unverified", Raw = null }).ToArray() }).ToArray() };
        check(LiveAnalysis.Analyze(external, EngineKind.Diesel).Frames == demo.Frames.Count,
            "Missing speed, load and RPM do not discard measured temperatures");
        var trim = new Measurement("stft1", "Kurzzeit-Gemischkorrektur Bank 1", "%", 0, "external-unverified");
        var partial = external with { Frames = external.Frames.Select((f, i) => f with {
            Values = f.Values.Select(v => i > 0 && v.Id == "rpm" ? v with { Value = 850, Quality = "external-unverified" } : v)
                .Append(trim).ToArray() }).ToArray() };
        var findingsWithGaps = LiveAnalysis.Analyze(partial, EngineKind.Diesel, 2).Findings;
        check(findingsWithGaps.Single(f => f.Area.StartsWith("Gemisch (")).Level == FindingLevel.NotAssessable &&
            findingsWithGaps.Single(f => f.Area.StartsWith("Luftmasse (")).Level != FindingLevel.Abnormal,
            "Missing rpm, load and long-term trim cannot establish an airflow or mixture fault");
        var excessiveSpeed = demo with { Frames = demo.Frames.Select(f => f with {
            Values = f.Values.Select(v => v.Id == "speed" ? v with { Value = 1700 } : v).ToArray() }).ToArray() };
        check(VisitReport.DriveChart(excessiveSpeed) == "", "Reject a speed axis with more than 32 steps");
        var compare = ThermostatComparison.Compare(external, external);
        check(compare.Change == ThermostatChange.NotComparable && !compare.Caveats.Any(c => c.StartsWith("SIMULATION")),
            "External-only comparison keeps missing driving context open");
        check(ThermostatComparison.Compare(external, elm).Caveats.Any(c => c.StartsWith("SIMULATION")),
            "A simulated later recording also requires a warning");
        check(ThermostatComparison.Compare(ExternalWithSpeed(), external).Change == ThermostatChange.NotComparable,
            "A missing speed channel in the follow-up is not a stationary test");
        TelemetryRecording ExternalWithSpeed() => external with { Frames = external.Frames.Select(f =>
            f with { Values = f.Values.Select(v => v.Id == "speed" ? v with {
                Value = 0, Quality = "external-unverified" } : v).ToArray() }).ToArray() };
        var drive = ReferenceDrive.Create(demo, "-", "same", "offline");
        Invalid(() => drive.Compare(elm, "-"), "Different simulation origins cannot share a reference");
        var workspace = new SavedMeasurementWorkspace("old", demo, ["rpm"], 1, 0, 0, 100, null, null);
        Invalid(() => MeasurementWorkspaces.Review(workspace), "Reject obsolete workspace id");
        var steps = demo with { Frames = demo.Frames.Take(4).Select((f, i) => f with {
            Values = f.Values.Select(v => v.Id == "rpm" ? v with { Value = i == 0 ? 900 : 750 } : v).ToArray() }).ToArray() };
        var triggered = TriggerCapture.Review(steps, new("rpm", "below", 800, 0, 5, 5, 2));
        check(triggered.Windows.Single() is { FirstFrame: 0, LastFrame: 3, FullBefore: false, FullAfter: false },
            "A trigger may exhaust the available recording on both sides");

        var time = DateTimeOffset.UnixEpoch;
        var interrupted = steps with { Frames = steps.Frames.Select((f, i) => f with {
            CapturedAt = time.AddSeconds(new[] { 0, 20, 21, 41 }[i]), Values = f.Values.Select(v =>
                v.Id == "rpm" ? v with { Value = i < 2 ? 900 : 750 } : v).ToArray() }).ToArray() };
        check(TriggerCapture.Review(interrupted, new("rpm", "below", 800, 0, 30, 30, 2)).Windows.Single()
            is { FirstFrame: 1, LastFrame: 2, FullBefore: false, FullAfter: false },
            "Gaps in both directions trim the window even when both samples are in range");
        var fault = ElmFaultLab.Run("multi").Result;
        var incomplete = fault with { CapturedUtc = time, Report = fault.Report! with { Source = "elm-mode03-experimental" },
            Additional = [new("07", "pending", "timeout", "", null, null)] };
        check(FaultHistory.FromElm(incomplete, false) is { Simulated: false, Sets: [_, { Read: false }] },
            "A missing secondary list cannot change source or become positive-empty");
        var unsupported = new VehicleDataSnapshot(ElmVehicleData.SimulationSource, time,
            StandardObdReview.DecodeReadiness("410100000100"), [], "P0562", [],
            [new("01", "Test", "01", 1, 2, 0, 1, false)], [], [], "", []);
        var findings = VehicleDataAnalysis.Analyze(unsupported);
        check(findings.Any(f => f.Observation.Contains("Benziner")) &&
            findings.Any(f => f.Observation.Contains("keine Umgebungswerte")) &&
            findings.Any(f => f.Area.Contains("Mode 06") && !f.Observation.Contains("Aussetzerzähler")),
            "Spark readiness, freeze code without a valid trigger code and non-counter Mode 06 result");
        check(StandardObdReview.Analyze("410100000100", null, null, null).Groups[0].Codes == null,
            "Readiness alone does not establish an empty fault list");
        var open = ReadinessGuide.Build(unsupported with { Readiness = StandardObdReview.DecodeReadiness("410100000101") });
        check(open.Open.Count > 0 && !open.Headline.Contains("vor kurzem"), "Unknown distance does not date a reset");
        var intakeOnly = unsupported with { FreezeFrame = [new("0F", "iat", "Luft", 22, "°C", "simulation", null, null)] };
        check(FreezeFrameStory.Read(intakeOnly)?.Temperature == EngineTemperatureState.Unknown &&
            VehicleDataAnalysis.Analyze(intakeOnly).Any(f => f.Area == "Freeze Frame" && f.Observation.Contains("Luft")),
            "An isolated intake temperature is evidence but cannot classify engine temperature");
        var history = VehicleHistory.Analyze([unsupported, unsupported with { CapturedUtc = time.AddDays(1) }]);
        var file = VehicleFileReport.Render("Test", time, [], [], history, null);
        check(file.Contains("SIMULATION") && file.Contains("class=\"bad\">1"),
            "A simulated failed monitor remains visible in the history table");
        var observed = unsupported with { Source = ElmVehicleData.Source };
        var shortTrend = VehicleHistory.Analyze([observed, observed with { CapturedUtc = time.AddDays(1) }]) with {
            Trends = [new("01", "01", "Test", [null, 2], FindingLevel.NotAssessable, "Incomplete trend")] };
        var previous = FaultHistory.Analyze([new(time, false, [new("confirmed", true, [])])]);
        var withoutSimulation = VehicleFileReport.Render("Test", time, [], [], shortTrend, previous);
        check(!withoutSimulation.Contains("SIMULATION") && withoutSimulation.Contains("Incomplete trend") &&
            !VehicleHistory.SectionHtml(shortTrend).Contains("<svg"), "One margin cannot support a trend line");
        var sections = new VisitFaultSection[] { new("03", true, ["P0562"], ""),
            new("07", false, [], "timeout"), new("0A", false, [], "missing") };
        foreach (var snapshot in new[] { unsupported with { FreezeFrameDtc = "invalid" }, unsupported with { FreezeFrameDtc = null } })
        {
            string note = WorkshopNote.Build(sections, true, snapshot, time, "Demo");
            check(note.Contains("07: nicht gelesen") && note.Contains("0A: nicht gelesen") && !note.Contains("Freeze Frame:"),
                "Two missing lists and no interpreted freeze frame without measurements");
        }
        var id = Guid.NewGuid();
        var visit = new VisitSnapshot(Guid.NewGuid(), null, time, VisitOrigin.Example, "Demo", "", "", "", "", null, "",
            new(id, demo), null, null, null);
        var faultEntry = new VisitFaultReading("simulation", "7E8", null, true, sections);
        var tooMany = Enumerable.Repeat("P0562", 256).ToArray();
        Invalid(() => VisitCodec.Encode(visit with { Faults = new(id, faultEntry with {
            Sections = [sections[0] with { Codes = tooMany }, sections[1], sections[2]] }) }), "No oversized confirmed list");
        Invalid(() => VisitCodec.Encode(visit with { Recording = new(id, external) }), "No external data in example visit");
        var other = visit with { Recording = new(id, elm) };
        check(VisitComparison.Compare(visit, other).Count > 0, "Incompatible recorded sources remain distinguishable");
        var battery = VisitBattery.From(ElmBatteryLab.Run("good").Result);
        var updated = unsupported with { CapturedUtc = time.AddMinutes(1), Tests = [unsupported.Tests[0] with { Passed = true }] };
        var changed = VisitComparison.Compare(visit with { Data = new(id, unsupported) }, visit with { Data = new(id, updated) });
        check(changed.Any(c => c.Before.Contains("nicht bestanden") && c.After.Contains("bestanden")),
            "Monitor results distinguish failed and passed tests");
        var unknown = updated with { Tests = [updated.Tests[0] with { Passed = null }] };
        check(VisitComparison.Compare(visit with { Data = new(id, updated) }, visit with { Data = new(id, unknown) })
            .Any(c => c.After.Contains("Ergebnis offen")), "Unknown monitor result does not imply a failed test");
        var complete = new VisitReportInput(time, "", "", VisitReport.FromCodes([]), true,
            ElmLiveLab.Run("thermostat-ok").Result.Recording!, 8, unsupported, battery);
        check(!VisitSummary.Text(complete).Contains("Nicht gemacht:"), "A complete visit omits the missing-work section");
        var first = visit with { Battery = new(id, battery) };
        var second = first with { Origin = VisitOrigin.Experimental };
        check(VisitComparison.Compare(first, second).Count > 0, "Different visit origins do not form a common battery series");

        var raw = new byte[152];
        raw[0] = 0x5a; raw[1] = 0x9f; raw[2] = 0x91; raw[3] = 0x19; raw[4] = raw[^1] = 0xff;
        KwpEvidence Evidence(byte[] bytes) => new("simulation", "positive-option-unverified", "identity", 0x9f,
            Convert.ToHexString(bytes), null, null, "Synthetic only");
        check(Tp20GatewayObservation.Decode(Evidence(raw)).State == "unknown-target", "FF is not a gateway candidate");
        foreach (int i in new[] { 0, 1, 2, 151 })
        {
            var damaged = raw.ToArray();
            damaged[i] = 0;
            check(Tp20GatewayObservation.Decode(Evidence(damaged)).State == "unsupported-format",
                "Unknown gateway header or terminator at " + i);
        }
        var identity = new byte[48];
        identity[0] = 0x5a; identity[1] = 0x9b;
        Encoding.ASCII.GetBytes("TEST00000001/123").CopyTo(identity, 2);
        check(Tp20Observation.IdentityPattern(Evidence(identity)).Part == null,
            "A version byte immediately below ASCII zero is not a digit");
    }
}
