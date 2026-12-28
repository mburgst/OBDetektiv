using OBDetektiv.Core;
using OBDetektiv.History;
using OBDetektiv.J2534;

internal static class OfflineArchiveChecks
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        void Invalid(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true, reason); return; }
            check(false, "Unexpected acceptance: " + reason);
        }

        var blank = DiagnosticDossier.NewCruise(SignalMatrix.Template, "manual");
        var profile = Guid.NewGuid().ToString("N");
        var capture = ReferenceScans.Demo(false) with { Source = "manual-unverified" };
        var snapshot = new DossierReferenceSnapshot(Guid.NewGuid().ToString("N"), profile, capture);
        var linked = blank with { VehicleProfileId = profile, ReferenceSnapshot = snapshot };
        foreach (var bad in new[] { blank with { ReferenceSnapshot = snapshot },
            DiagnosticDossier.Demo() with { ReferenceSnapshot = snapshot },
            linked with { ReferenceSnapshot = snapshot with { EntryId = Guid.Empty.ToString("N") } } })
            Invalid(() => DiagnosticDossier.Review(bad), "Unbound, simulated or empty archive authority refused");

        var store = new HistoryStore(Path.Combine(root, "independent-reference.db"));
        var car = store.AddVehicle("Synthetic", "Test", "unknown", 2010, "unknown");
        var recorded = capture with { CaptureContext = "offline", Modules = [
            new("01", "responded", "reported-present"), new("16", "not-tested", "reported-absent"),
            new("03", "not-tested", "unknown")] };
        var entry = store.ArchiveReference(car.Id, recorded, null, "Observed");
        Invalid(() => store.AttachDossierReference(DiagnosticDossier.Demo(), entry.Id), "Demo cannot attach a manual reference");
        var attached = store.AttachDossierReference(blank with { VehicleProfileId = car.Id }, entry.Id);
        check(attached.ReferenceSnapshot!.Capture.CaptureContext == "offline" &&
            System.Text.Json.JsonSerializer.SerializeToElement(store.ShareSummary(entry.Id), ReportJson.Options)
                .GetProperty("summary").GetProperty("documentedModules").GetInt32() == 2,
            "Original context and installation-only observations survive an archive round trip");
        var same = CruiseRecheckPlan.Review(attached, attached);
        check(same.Setup.ReferenceState == "same-historical-reference" &&
            same.Preparation.Any(a => a.Id == "same-revision"), "Reusing a reference does not create independent evidence");

        var completeScan = capture with { Modules = new[] { "19", "16", "01", "03" }.Select(addr =>
            new ReferenceModule(addr, "responded", "reported-present", "TEST", "0001", "uds")).ToArray() };
        var full = DiagnosticDossier.Review(linked with { ReferenceSnapshot = snapshot with { Capture = completeScan } });
        check(full.ReferenceEvidence!.Next?.Address == "19" &&
            DossierReferences.Summary(full.ReferenceEvidence).Contains("Erfassungskontext: unbekannt"),
            "A complete focus set keeps its stable first module and unknown acquisition context");
        var partial = new DossierDefinitionReview("test", linked.Source, linked.Topic, full.EvidenceRevision,
            new string('0',64), snapshot.EntryId, capture.CapturedAt, null, 0,
            [new("01", "Test", "reference-response", "identity-incomplete",
                new("reported-incomplete", null, null, null), 0, [], "Verify")], "Synthetic");
        check(DossierDefinitionMatching.Summary(partial).Contains("Gemeldet: – / – / –") &&
            DossierDefinitionMatching.Summary(partial).Contains("Kontext unbekannt"),
            "Missing fingerprint fields remain unset in the local definition summary");

        var package = DeclarativeWorkflow.CruiseDefault();
        var wait = package.Stages.Single(s => s.Id == "origin-expected");
        var workflow = DeclarativeWorkflow.Review(package with { Stages = [wait] }, blank);
        check(workflow.Next == null && DeclarativeWorkflow.Summary(workflow).Contains("Paketvorschlag: –"),
            "Waiting for evidence is not an executable workflow step");
        var start = blank with { Workflow = package with { Stages = [package.Stages[0]] } };
        var change = DossierComparison.Compare(start, start with { Workflow = package with {
            Stages = [package.Stages[0] with { Action = "Andere Beobachtung dokumentieren" }] } });
        check(change.StepChanges.Any(s => s.Kind == "recommendation-changed") && change.EvidenceChanges.Count == 0,
            "Changing an applicable action alone does not change primary evidence");

        // All eight known combinations, plus partial and deleted rows, for both pedals and switches.
        foreach (var key in new[] { "on", "off", "resume", "brake-pedal" })
        for (int mask = 0; mask < 8; mask++)
        {
            var row = new SignalEvidence(key, "01", (mask & 4) != 0, (mask & 2) != 0, (mask & 1) != 0);
            var expected = mask == (key == "on" ? 3 : key == "off" ? 4 : 2) ? "expected" :
                mask is 0 or 7 ? "unchanged" : "unexpected";
            var report = AdaptiveDiagnosis.Cruise(SignalMatrix.Serialize([row]), "manual");
            check(SignalMatrix.State(row) == expected &&
                report.Evidence.Single(x => x.Id == key + ".01").State.ToString().ToLowerInvariant() == expected,
                $"Consistent normalized signal classification for {key} {mask}");
        }
        foreach (var row in new[] { new SignalEvidence("clutch", "01", null, true, null),
            new SignalEvidence("clutch", "01", null, null, false) })
        {
            check(SignalMatrix.RemovesKnown(row, null), "Omitted row would remove a recorded pedal phase");
            var manual = blank with { Signals = SignalMatrix.Serialize([row]) };
            Invalid(() => DossierSignalEdits.Preview(manual, manual.Signals!, "automatic"),
                "A later clutch phase prevents silently changing gearbox context");
        }
        var signals = SignalMatrix.Analyze(blank.Signals!).Evidence.Select(e =>
            e with { Before = false, During = true, After = false }).ToArray();
        var all = blank with { Signals = SignalMatrix.Serialize(signals) };
        var plan = GuidedSignalPlan.Review(all);
        check(plan.Next == null && GuidedSignalPlan.Summary(plan).Contains("0 offen"),
            "A fully recorded plan can finish even with unexpected switches");
        var altered = all with { Signals = all.Signals!.Replace("brake-pedal;01;0;1;0", "brake-pedal;01;0;0;1") };
        var pedal = CruiseRecheckPlan.Review(all, altered).Steps.Single(s => s.Step == "brake-pedal");
        check(pedal.State == "later-deviation-changed" && pedal.Action.Contains("Pedalsignal"),
            "A changed pedal deviation gets a pedal-specific countercheck");
        var earlierReview = DiagnosticDossier.Review(all);
        var laterReview = DiagnosticDossier.Review(altered);
        var repeated = RepeatEvidence.Review(all, altered);
        foreach (var missing in new RepeatSignalReview?[] { null, repeated with { Signals = [] } })
        {
            var withoutPattern = CruiseRecheckPlan.FromPair(all, altered, earlierReview, laterReview, missing, null);
            check(withoutPattern.Steps.Single(s => s.Step == "brake-pedal").State == "deviation-repeated-in-records",
                "Without a repeat classification the plan cannot assert a changed observation");
        }
        Invalid(() => RepeatEvidence.FromCases(earlierReview,
            laterReview with { Primary = laterReview.Primary with { Source = "simulation" } }, all.Context, altered.Context),
            "Consistent outer labels cannot legitimize incompatible primary evidence");
        var otherContext = CruiseRecheckPlan.Review(all with { Context = "automatic" }, altered);
        check(otherContext.Preparation.Any(p => p.Id == "gearbox-context"), "Changing gearbox blocks like-for-like attribution");

        var voltage = Path.Combine(root, "standalone-supply.json");
        var unavailable = new ElmReading("simulation", "DEMO", "port-unavailable", null, null, null, null, false, false, "", "", "");
        foreach (var input in new[] { unavailable, unavailable with { State = "identity-timeout", Opened = true } })
        {
            File.WriteAllText(voltage, ReportJson.Serialize(input));
            var review = SupplyReplay.Load(voltage);
            check(review.Origin == "simulation" && review.FirstStop == 1 && review.Points[0].Volts == null &&
                review.Points[0].State == (input.Opened ? "close-failed" : "port-unavailable"),
                "Missing voltage and missing close remain distinct in simulation");
        }
        foreach (var row in new[] { "7E801", "7E8010", "7E8010000000000000000", "7E801000" })
            Invalid(() => ElmFaults.DecodeCanPayload([row], "7E8"), "Reject truncated, odd or oversize compact CAN reply " + row);
        var stamp = DateTimeOffset.UnixEpoch;
        foreach (var state in new[] { "unexpected-input", "communication-error" })
        {
            var input = unavailable with { State = state, InitialHex = "4142", Opened = true, Closed = true };
            var review = ElmEvidence.Parse(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(input, ReportJson.Options));
            check(review.Stop && review.Voltage == null && review.Phases[0].ReceivedBytes == 2,
                "Unsolicited initial bytes do not establish adapter readiness");
        }
        var history = new SupplyHistory();
        var port = new ElmPort("COM7", new string('A', 64));
        Invalid(() => history.Append(port, unavailable with { Source = ElmReading.Live, Port = port.Port,
            Voltage = 12.5m, VoltageUtc = stamp.ToOffset(TimeSpan.FromHours(1)) }), "A sample timestamp must be UTC");
    }
}
