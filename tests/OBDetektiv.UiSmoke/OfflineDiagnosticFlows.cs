using OBDetektiv.J2534;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static string Example(string file) =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../examples", file));

    private static string Save<T>(string dir, string filename, T value)
    {
        var path = Path.Combine(dir, filename);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(value, ReportJson.Options));
        return path;
    }

    private static void Identity(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        vm.SimulateFirstId();
        check(vm.FirstIdRows.Count == 3 && vm.FirstIdRows.All(r => r.Outcome == "Beide Felder")
            && vm.FirstIdStatus.StartsWith("SIMULATION"), "synthetic-identities", vm.FirstIdStatus);
        foreach (var scenario in new[] { "ok", "no-route", "kwp", "wrong-id", "silent", "supply", "negative", "close" })
        {
            var capture = Gd101IdentityLab.Sample("03", scenario);
            vm.OpenFirstId(Save(dir, scenario + ".json", capture));
            var row = vm.FirstIdRows.Single();
            check(vm.FirstIdStatus.StartsWith("SIMULATION") && (row.Outcome == "Beide Felder") == (scenario == "ok")
                && (scenario != "close" || row.Outcome == "Abschluss offen")
                && (scenario != "supply" || row.Outcome == "Teilbefund"), "id-" + scenario, row.Outcome);
        }
        var manual = Gd101IdentityLab.Sample("03", "ok") with { Source = "manual-unverified" };
        vm.OpenFirstId(Save(dir, "manual-id.json", manual));
        check(vm.FirstIdStatus.StartsWith("Manuelle Aufnahme · ungeprüft") && vm.FirstIdRows.Count == 1 &&
            !vm.CanConfirmStationary, "manual-id-unverified", vm.FirstIdStatus);

        var untimed = Gd101Tp20Lab.LongSample("19").Frames
            .Select(f => new GatewayFirstFrame(null, f.Direction, f.CanId, f.Hex)).ToArray();
        vm.OpenGatewayTrace(Save(dir, "untimed.json", new GatewayFirstCapture(Tp20GatewayTrace.FirstSchema,
            "simulation", "test", "synthetic", DateTimeOffset.UnixEpoch.AddDays(1), untimed)));
        check(vm.FirstIdStatus.Contains("Keine Framezeiten") && !vm.FirstIdStatus.Contains("Aufnahmezeit unbekannt") &&
            vm.FirstIdStatus.Contains("Keine Liste abgefragt"), "untimed-first-response", vm.FirstIdStatus);

        var trace = System.Text.Json.JsonSerializer.Deserialize<GatewayTraceCapture>(
            File.ReadAllText(Example("gd101-gateway-trace.json")), ReportJson.Options)!;
        var frames = trace.Frames.ToArray();
        void Inspect(string name, Tp20Frame[] data, string expected)
        {
            vm.OpenGatewayTrace(Save(dir, name + ".json", trace with { Frames = data }));
            check(vm.FirstIdStatus.Contains(expected) && !vm.CanConfirmStationary && !vm.HasFirstIdRows,
                name, vm.FirstIdStatus);
        }
        // Vary the same synthetic frame positions as the parser contract tests.
        Inspect("gateway-rejected", [..frames[..6], frames[6] with { Hex = "10 00 03 7F 1A 31" },
            frames[7] with { Direction = "tx", CanId = frames[4].CanId, Hex = "B1" }, ..frames[^2..]], "NRC 31");
        Inspect("gateway-gap", [..frames[..18], frames[18] with { Hex = "2C 00 15 64 00 00 29 65" },
            ..frames[19..]], "→ offen");
        frames[34] = frames[34] with { Hex = "26 00 30 5A 9B 38 54 30" };
        frames[35] = frames[35] with { Hex = "27 39 30 37 34 36 38 54" };
        frames[36] = frames[36] with { Hex = "28 20 20 30 31 30 35 00" };
        Inspect("gateway-same", frames, "Wie im Q5-Vergleichsscan");
        frames[36] = frames[36] with { Hex = "28 20 20 30 31 30 36 00" };
        Inspect("gateway-update", frames, "Andere Version als im Q5-Vergleichsscan");
        vm.SimulateTp20();
        check(!vm.HasFirstIdRows && vm.FirstIdStatus.Contains("Keine bestätigte ECU"), "tp-without-identity", vm.FirstIdStatus);
        vm.SimulateCan();
        check(vm.FirstIdStatus.Contains("Kanal geschlossen") && vm.FirstIdStatus.Contains("Kein Nachweis"),
            "can-in-memory", vm.FirstIdStatus);
        foreach (var id in new[] { "03", "16", "19" })
        {
            vm.OpenTp20(Save(dir, "tp.json", Gd101Tp20Lab.Sample(id)));
            check(vm.FirstIdStatus.StartsWith("SIMULATION") && vm.FirstIdStatus.Contains("TP-Ziel"),
                "tp-sim-" + id, vm.FirstIdStatus);
        }
        foreach (var file in new[] { "gd101-gateway-first.json", "gd101-gateway-trace.json" })
        {
            vm.OpenGatewayTrace(Example(file));
            check(vm.FirstIdStatus.Contains("Frames geprüft") && vm.FirstIdStatus.Contains("Offline"), file, vm.FirstIdStatus);
        }
        var noTimes = new GatewayFirstCapture(Tp20GatewayTrace.FirstSchema, "simulation", "lab", "lab", null, untimed);
        vm.OpenGatewayTrace(Save(dir, "no-times.json", noTimes));
        check(vm.FirstIdStatus.Contains("Aufnahmezeit unbekannt") && vm.FirstIdStatus.Contains("Keine Framezeiten") &&
            !vm.CanConfirmStationary, "untimed-trace-is-not-live-evidence", vm.FirstIdStatus);
        vm.OpenGatewayTrace(Example("gd101-gateway-record.json"));
        check(vm.FirstIdStatus.Contains("nicht auswertbar"), "record-is-not-a-trace", vm.FirstIdStatus);
        var invalid = Save(dir, "wrong.json", new { unexpected = true });
        foreach (Action<string> open in new Action<string>[] { vm.OpenFirstId, vm.OpenTp20, vm.OpenGatewayTrace })
        {
            open(invalid);
            check(!vm.HasFirstIdRows && vm.FirstIdStatus.Contains("nicht auswertbar"), "invalid-" + open.Method.Name, vm.FirstIdStatus);
        }
        vm.ResetFirstId();
        check(!vm.HasFirstIdRows && !vm.CanConfirmStationary && !vm.ConfirmHardware, "id-no-authorization", "");
    }

    private static void Modules(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        vm.ShowGraModules(GraModuleFaults.Review(GraModuleFaults.Demo()));
        check(vm.GraModuleStatus.StartsWith("SIMULATION") && vm.GraFaultRows.Count >= 2
            && vm.GraFaultRows.All(r => r.Next.Length > 0), "module-source-and-follow-up", vm.GraModuleStatus);
        foreach (var module in new[] { "03", "16" })
        foreach (var scenario in new[] { "faults", "identity", "mismatch", "supply", "silent", "negative" })
        {
            var report = GraDirectLab.Run(module, scenario).Report;
            vm.ShowGraDirect(report);
            var row = vm.GraFaultRows.Single();
            check(row.Title.StartsWith(module) && row.Title.Contains("SIMULATION") && row.Detail.Length > 0
                && row.Next.Length > 0 && (scenario != "mismatch" || row.Detail.Contains("abweichend"))
                && (scenario != "faults" || module != "03" || row.Detail.Contains("Status")),
                $"direct-{module}-{scenario}", row.Detail);
        }
        vm.ClearGraModules();
        check(vm.GraFaultRows.Count == 0, "module-clear", "");
        for (int i = 0; i < vm.GraScenarios.Length; i++)
        {
            vm.GraIndex = i;
            Run(vm.GraSimulateCommand);
            check(vm.HasGra && vm.GraStatus.StartsWith("SIMULATION") && vm.GraStatus.Contains("keine Live-Freigabe")
                && vm.GraDetails.Length > 0 && vm.GraRows.Length > 0 == vm.HasGraTracks, "gra-" + i, vm.GraStatus);
            if (vm.HasGraTracks) Run(vm.ShowGraCommand);
        }
        var example = GraCycleLab.Example("same", "A");
        vm.GraDefinitions = "";
        vm.GraPath = Save(dir, "without-catalog.json", example.Capture);
        Run(vm.GraImportCommand);
        Run(vm.ShowGraCommand);
        check(vm.HasGraTracks && vm.GraEcus.Contains("ohne Katalog") && !vm.CanPackCycle &&
            vm.GraRows.All(r => r.Before == "?" && r.During == "?" && r.After == "?"),
            "missing-catalog-cannot-supply-decoded-phases", vm.GraStatus);
        var unsupported = example.Capture with
        {
            Sequences = example.Capture.Sequences.Select(s => s with
            { Phases = [s.Phases[0], new(s.Phases[1].Milliseconds, "unsupported", null), s.Phases[2]] }).ToArray()
        };
        vm.GraDefinitions = Save(dir, "unsupported-catalog.json", example.Catalog);
        vm.GraPath = Save(dir, "unsupported-phases.json", unsupported);
        Run(vm.GraImportCommand);
        check(vm.HasGraTracks && vm.GraRows.All(r => r.During == "n. unterst." && r.State == "unvollständig"),
            "unsupported-phase-is-not-timeout-or-off", vm.GraStatus);
        vm.GraDefinitions = "";
        vm.GraResponder = "invalid";
        vm.GraVersion = "1";
        vm.GraPart = "demo";
        vm.GraSoftware = "demo";
        Run(vm.GraIdentifyCommand);
        check(!vm.HasGra && !vm.HasGraTracks, "reject-invalid-identity", vm.GraStatus);
        vm.GraPath = Path.Combine(dir, "absent.json");
        Run(vm.GraImportCommand);
        check(!vm.HasGra && vm.GraStatus.StartsWith("Keine Auswertung"), "no-stale-gra", vm.GraStatus);
        for (int i = 0; i < vm.CycleExamples.Length; i++)
        {
            vm.CycleDemo = i;
            Run(vm.SimulateCyclesCommand);
            vm.AttentionOnly = false;
            var expected = vm.MonitorRows.Count(row => row.Attention);
            vm.AttentionOnly = true;
            check(vm.MonitorPair && vm.MonitorRows.Length == expected && vm.MonitorDetail.Length > 0,
                "comparison-filter-" + i, vm.MonitorStatus);
        }
        vm.CycleA = Save(dir, "a.json", GraCycleLab.Example("set", "A"));
        vm.CycleB = Save(dir, "b.json", GraCycleLab.Example("set", "B"));
        Run(vm.LoadCyclesCommand);
        check(vm.MonitorComparison != null && vm.MonitorPair, "compare-cycle-files", vm.MonitorStatus);
        vm.CycleB = vm.CycleA;
        Run(vm.LoadCyclesCommand);
        check(!vm.HasMonitor && vm.MonitorComparison == null, "reject-duplicate-cycle", vm.MonitorStatus);
        vm.ConfirmCycle = true;
        vm.CycleId = "changed";
        check(!vm.ConfirmCycle, "cycle-revocation", "");
    }

    private static void StationaryLog(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        for (int i = 0; i < vm.StandExamples.Length; i++)
        {
            vm.StandIndex = i;
            Run(vm.StandDemoCommand);
            check(vm.HasStandResult && !vm.CanQueryRoute && !vm.HasSupply, "stand-demo-" + i, vm.StandResult);
        }
        Run(vm.ClearSupplyCommand);
        check(!vm.HasStandResult && !vm.CanConfirmStationary, "stand-clear", "");
        Run(vm.DemoArchiveCommand);
        check(vm.HasArchive && vm.ArchiveSummary.Length > 0 && vm.ArchiveRows.Length > 0, "supply-archive", vm.ArchiveStatus);
        vm.ArchivePath = Save(dir, "supply.json", SupplyReplay.Example());
        Run(vm.ReadArchiveCommand);
        check(vm.HasArchive && vm.SupplyArchiveLabel.Contains("SIMULATION") && vm.ArchiveLimit.Length > 0
            && vm.ArchiveNext.Length > 0 && !vm.HasSupply, "supply-archive-offline", vm.ArchiveStatus);
        vm.ArchivePath = Save(dir, "invalid.json", new { volts = 0 });
        Run(vm.ReadArchiveCommand);
        check(!vm.HasArchive && vm.ArchiveRows.Length == 0, "supply-bad-file-clears", vm.ArchiveStatus);
        Run(vm.OpenStandLogCommand);
        Run(vm.LogDemoCommand);
        check(vm.HasLogReview && vm.LogOverview.Contains("B   ") && vm.CanShowLogSignals && !vm.HasLogDraft,
            "stand-comparison", vm.LogOverview);
        Run(vm.LogMonitorCommand);
        check(vm.Page == 8 && vm.MonitorPair, "log-monitor", vm.MonitorStatus);
        vm.LogA = Save(dir, "logA.json", StandSessions.Example("A"));
        vm.LogB = Save(dir, "logB.json", StandSessions.Example("B"));
        Run(vm.LogReadCommand);
        check(vm.HasLogReview && vm.LogSummary.Contains("B   ") && vm.LogFindings.Length > 0,
            "log-import", vm.LogStatus);
        vm.LogB = vm.LogA;
        Run(vm.LogReadCommand);
        check(!vm.HasLogReview && !vm.CanShowLogSignals, "log-duplicate-clears", vm.LogStatus);
        Run(vm.LogResetCommand);
        vm.VehicleLabel = "Log fixture";
        vm.VehicleYear = "2010";
        Run(vm.HistoryAddVehicleCommand);
        vm.LogEditing = true;
        vm.LogName = "offline-session";
        vm.LogLever = 1;
        vm.LogFunction = 2;
        vm.LogNote = "Synthetic note";
        Run(vm.LogNowCommand);
        Run(vm.LogPreviewCommand);
        check(vm.HasLogDraft && !vm.LogConfirmed && vm.LogOverview.Contains("Spannung offen"), "stand-preview", vm.LogStatus);
        vm.LogConfirmed = true;
        check(vm.ConfirmedLog().VehicleProfileId == vm.HistoryVehicle!.Id, "log-bound-to-profile", "");
        vm.LogStop = 1;
        try { vm.ConfirmedLog(); check(false, "unconfirmed-log-accepted", ""); }
        catch (InvalidOperationException) { check(!vm.HasLogDraft && !vm.LogConfirmed, "log-edits-revoke", ""); }
        // Missing data, a single reading and a range must remain visually distinct.
        vm.LogStop = 0;
        vm.LogIgnition = " ";
        static SupplyReview OfflineSupply(SupplyPoint[] points) => new("hardware-probe", points,
            points.Min(p => p.Volts), points.Max(p => p.Volts), "Synthetic fixture");
        foreach (var (kind, supply, expected) in new[]
        {
            ("unavailable", OfflineSupply(
                [new(null, null, "voltage-unavailable")]), "kein Messwert"),
            ("range", OfflineSupply(
                [new(null, 12.6m, "within-development-limits"), new(null, 11m, "voltage-out-of-range")]), " – "),
            ("single", OfflineSupply(
                [new(null, 12.6m, "within-development-limits")]), SupplyReplay.Voltage(12.6m))
        })
        {
            vm.LogSupply = Save(dir, "stand-" + kind + ".json", supply);
            Run(vm.LogPreviewCommand);
            check(vm.HasLogDraft && vm.LogOverview.Contains(expected) && !vm.LogConfirmed &&
                vm.LogSummary.Contains("Zeit unbekannt") && vm.LogOverview.Contains("Stopp") == (kind != "single"),
                "stand-voltage-" + kind, vm.LogStatus + vm.LogOverview);
        }
        vm.LogSupply = "";
        vm.LogSupply = vm.ArchivePath;
        Run(vm.LogPreviewCommand);
        check(!vm.HasLogDraft && vm.LogStatus.StartsWith("Keine Vorschau"), "invalid-log-supply", vm.LogStatus);
        Run(vm.LogResetCommand);
        check(!vm.HasLogReview && vm.LogStop == 0 && vm.LogNote == "", "log-reset", "");
    }
}
