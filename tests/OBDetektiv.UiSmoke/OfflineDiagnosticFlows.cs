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
        vm.LogSupply = vm.ArchivePath;
        Run(vm.LogPreviewCommand);
        check(!vm.HasLogDraft && vm.LogStatus.StartsWith("Keine Vorschau"), "invalid-log-supply", vm.LogStatus);
        Run(vm.LogResetCommand);
        check(!vm.HasLogReview && vm.LogStop == 0 && vm.LogNote == "", "log-reset", "");
    }
}
