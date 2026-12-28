using Avalonia.Media;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;

internal static partial class OfflineWorkflows
{
    internal static void LogUnavailable(string dataRoot, Action<bool, string> check)
    {
        if (!AppPaths.IsOverridden || AppPaths.Root != dataRoot)
            throw new InvalidOperationException("Temporary profile required.");
        const string variable = "OBDETEKTIV_OPERATION_LOG";
        var prior = Environment.GetEnvironmentVariable(variable);
        var path = OperationalLog.DefaultDirectory;
        // A regular file in place of the log directory simulates an inaccessible destination.
        using (File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        try
        {
            Environment.SetEnvironmentVariable(variable, "1");
            check(OperationalLog.Enabled &&
                !OperationalLog.Record(OperationCategory.OtherWorker, OperationOutcome.Completed, 1) &&
                new FileInfo(path).Length == 0, "logging-failure-does-not-block-or-overwrite");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, prior);
            File.Delete(path);
        }
    }

    private static void GarageFiles(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        if (!AppPaths.IsOverridden) throw new InvalidOperationException("Temporary profile required.");
        vm.HistoryVehicle = null;
        check(vm.ProfileEngine == EngineKind.Unknown && vm.VehicleHistoryRows.Count == 0 &&
            vm.VehicleHistoryTrends.Count == 0 && vm.VehicleHistoryAccent == Brushes.SlateGray,
            "no-vehicle-no-engine-assumption",vm.VehicleHistoryProfileText);
        var profile = new VehicleProfile(Guid.NewGuid().ToString("N"), "Synthetic", "Example", "TDI", 2010,
            "unknown", DateTimeOffset.UtcNow);
        vm.HistoryVehicle = profile;
        check(vm.ProfileEngine == EngineKind.Diesel && vm.ServiceKm == "" && vm.ServiceKmHint.Contains("Tacho"),
            "profile-without-mileage",vm.ServiceKmHint);
        // Trace fixtures take the same storage path as worker data, in a per-test folder only.
        foreach (var (name,accent) in new[] {
            ("stable",Brushes.SeaGreen), ("cleared",Brushes.DarkOrange), ("mode06-drift",Brushes.Goldenrod) })
        {
            vm.VehicleHistoryRoot = () => Path.Combine(dir, name);
            var store = vm.VehicleHistoryStoreFactory();
            foreach (var snapshot in VehicleHistoryLab.Series(name))
                store.Add(snapshot with { Source = ElmVehicleData.Source });
            File.WriteAllText(Path.Combine(store.Directory,"bad.json"),"{broken");
            vm.EvaluateVehicleHistory();
            check(vm.VehicleHistoryRows.Count == 4 && vm.VehicleHistoryStatus.Contains("1 ungeeignete") &&
                vm.VehicleHistoryAccent == accent, "garage-history-"+name,vm.VehicleHistoryStatus+" "+vm.VehicleHistoryVerdict);
            if (name == "mode06-drift")
                check(vm.VehicleHistoryTrends.Any(t=>t.Contains("%")), "garage-margin-trend",vm.VehicleHistoryVerdict);
            vm.RefreshGarage();
            check(vm.HasTimeline && vm.ServiceKm == "88500" && vm.ServiceKmHint.Contains("Aus der letzten") &&
                vm.GarageLines.Any(t => t.Contains("km")),"last-recorded-odometer-"+name,vm.ServiceKmHint);
        }
        var planPath = vm.ServicePlanPathForSmoke();
        var batteryPath = vm.BatteryHistoryPath();
        foreach (var file in new[] { planPath, batteryPath })
        {
            if (!Path.GetFullPath(file).StartsWith(AppPaths.Root+Path.DirectorySeparatorChar) || File.Exists(file))
                throw new InvalidOperationException("Fresh profile required");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        }
        var untouched = vm.ServiceRows.ToArray();
        Run(vm.ServiceRemoveCommand, null);
        Run(vm.ServiceDoneCommand, "not a service");
        check(vm.ServiceRows.SequenceEqual(untouched) && !vm.ServiceDirty, "service-needs-row", vm.ServiceStatus);
        vm.ServiceKm = null!;
        check(vm.ServiceKm == "", "service-no-odometer", vm.ServiceKm);
        var row = vm.ServiceRows.First();
        row.Name = "Edited locally";
        vm.RefreshGarage();
        check(vm.ServiceDirty && vm.ServiceRows.First()==row && vm.ServiceStatus.Contains("Nicht gespeicherte"),
            "refresh-retains-unsaved-service",vm.ServiceStatus);
        Run(vm.ServiceDoneCommand, row);
        check(!vm.ServiceDirty && row.LastKm=="88500" && File.Exists(planPath) &&
            vm.GarageServiceLines.Any(line=>line.Contains("Nichts überfällig")), "service-uses-history-odometer",vm.ServiceStatus);
        // A directory cannot be replaced with a file, even on systems that allow renaming open files.
        var normalPath = vm.ServicePlanPath;
        var blocked = Directory.CreateDirectory(planPath + ".blocked");
        vm.ServicePlanPath = _ => blocked.FullName;
        try
        {
            vm.ServiceKm = "";
            row.Name = "Pending edit";
            Run(vm.ServiceDoneCommand, row);
            check(vm.ServiceDirty && row.LastKm == "88500" && vm.ServiceStatus.Contains("nicht", StringComparison.OrdinalIgnoreCase),
                "service-unavailable-file-keeps-edit-and-km", vm.ServiceStatus);
        }
        finally { vm.ServicePlanPath = normalPath; }
        check(!File.ReadAllText(planPath).Contains("Pending edit"), "old-plan-survives-failed-replace", "");
        row.Name = "Other unsaved change";
        vm.HistoryVehicle = null;
        check(!vm.ServiceDirty && !vm.ServiceRows.Contains(row), "switch-does-not-transfer-service-edits",vm.ServiceStatus);
        File.WriteAllText(planPath, "{broken");
        File.WriteAllText(batteryPath, "{broken");
        vm.HistoryVehicle = profile;
        check(vm.ServiceRows.Count==0 && vm.ServiceStatus.Contains("nicht lesbar") &&
            File.ReadAllText(planPath)=="{broken", "corrupt-service-is-not-a-fresh-plan",vm.ServiceStatus);
        check(vm.BatteryHistoryStatus.Contains("nicht lesbar") && vm.BatteryCurve.Count==0 && vm.BatterySummary=="",
            "corrupt-battery-history-remains-empty",vm.BatteryHistoryStatus);
        var rowsVm = new MainViewModel();
        // Use the fixture store to distinguish unsupported fields, unknown times and interrupted monitor series.
        rowsVm.VehicleHistoryRoot = () => Path.Combine(dir, "gaps");
        var sparseStore = rowsVm.VehicleHistoryStoreFactory();
        var samples = VehicleHistoryLab.Series("mode06-drift");
        var incomplete = samples[1] with { Source = ElmVehicleData.Source, Readiness = null, Values = [], Tests = [] };
        sparseStore.Add(incomplete);
        rowsVm.EvaluateVehicleHistory();
        check(rowsVm.VehicleHistoryRows.Single().Contains("Leuchte —") && rowsVm.VehicleHistoryRows.Single().Contains("— · — seit") &&
            rowsVm.VehicleHistoryAccent == Brushes.SlateGray, "missing-lamp-is-not-off", string.Join(" / ", rowsVm.VehicleHistoryRows));
        sparseStore.Add(samples[0] with { Source = ElmVehicleData.Source });
        sparseStore.Add(samples[2] with { Source = ElmVehicleData.Source });
        rowsVm.EvaluateVehicleHistory();
        check(rowsVm.VehicleHistoryTrends.Any(t => t.Contains("→ — →")), "history-trend-visible-gap",
            string.Join(" / ", rowsVm.VehicleHistoryTrends));
        rowsVm.VehicleHistoryRoot = () => Path.Combine(dir, "undated");
        rowsVm.VehicleHistoryStoreFactory().Add(incomplete with { CapturedUtc = null });
        rowsVm.EvaluateVehicleHistory();
        check(rowsVm.VehicleHistoryRows.Single().StartsWith("ohne Datum"), "unknown-date-does-not-use-file-time",
            rowsVm.VehicleHistoryRows.Single());
        Run(rowsVm.VehicleHistorySimulateCommand);
        check(rowsVm.VehicleHistoryRows.Count > 0 && rowsVm.VehicleHistoryRows.All(r => r.Contains("(Simulation)")),
            "all-example-rows-labelled", rowsVm.VehicleHistoryStatus);

        vm.VehicleHistoryRoot = () => throw new IOException("Synthetic read failure");
        vm.VehicleHistoryProfileChanged();
        check(!vm.HasVehicleHistory && vm.VehicleHistoryStatus.Contains("nicht lesbar"),
            "count-failed-no-old-history",vm.VehicleHistoryStatus);
        vm.EvaluateVehicleHistory();
        check(vm.VehicleHistoryStatus.Contains("nicht auswertbar") && !vm.HasVehicleHistory,
            "history-read-error",vm.VehicleHistoryStatus);

        vm.DtcLookup = null!;
        check(vm.DtcLookupResult.Contains("allgemeine Codes"), "dtc-empty-query",vm.DtcLookupResult);
        vm.DtcLookup = "P1999";
        check(vm.DtcLookupResult.StartsWith("P1999"), "manufacturer-code-preserved",vm.DtcLookupResult);
        vm.DtcLookup = "P0128";
        check(vm.DtcLookupResult.Contains(DtcCatalog.Lookup("P0128").Title), "generic-code-found",vm.DtcLookupResult);
        vm.DtcLookup = "xyz123456xyz";
        check(vm.DtcLookupResult.Contains("Kein Code"), "unknown-search-is-not-a-code",vm.DtcLookupResult);
    }
}
