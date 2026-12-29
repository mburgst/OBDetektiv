using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;

internal static partial class OfflineWorkflows
{
    private static void OfflineVisitEdges(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        // The list binding can feed an old selection back during a change notification.
        var previous = vm.ActiveVisit;
        var input = vm.VisitInput();
        long revision = previous.Edits;
        check(vm.IsCurrentReport(input, revision) && !vm.IsCurrentReport(input with { Context = null }, revision),
            "report-requires-current-context", vm.VisitHeading);
        vm.VisitNotes = "Demo";
        check(!vm.IsCurrentReport(input, revision), "report-changed-during-save", vm.VisitHeading);
        bool notified = false;
        void SelectOld(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName != nameof(vm.VisitChoices)) return;
            notified = true;
            vm.SelectedVisit = previous;
        }
        vm.PropertyChanged += SelectOld;
        try { Run(vm.NewVisitCommand); }
        finally { vm.PropertyChanged -= SelectOld; }
        check(notified && vm.ActiveVisit != previous, "stale-picker-during-refresh", vm.VisitHeading);
        check(!vm.IsCurrentReport(input, vm.ActiveVisit.Edits), "new-visit-during-save", vm.VisitHeading);

        var sessions = new VisitWorkspace();
        var original = sessions.Current;
        original.Origin = VisitOrigin.Example;
        var reading = new VisitFaultReading("simulation", "7E8", null, true,
            [new("03", true, ["P0562"], ""), new("07", false, [], ""), new("0A", false, [], "")]);
        var snapshot = original.Snapshot() with { Faults = new(Guid.NewGuid(), reading) };
        var store = new HistoryStore(Path.Combine(dir, "partial.db"));
        var first = store.SaveVisit(snapshot, 0);
        var saved = store.LoadVisit(first.Id, first.ProfileId);
        check(sessions.Resume(saved) == original && original.Persisted == null,
            "return-before-first-save-confirmation-preserves-current-session", original.ToString());
        var next = store.SaveVisit(snapshot with { Notes = "newer" }, first.Revision);
        var versions = new VisitVersionsViewModel(store, next, store.VisitVersions(first.Id, null)) { Selected = first };
        VisitRestartSmoke.WaitUntil(() => versions.CanRestore || versions.Preview.Contains("nicht verfügbar"), "partial fault version");
        check(versions.Preview.Contains("Teillesung") && reading.Describe().Contains("unvollständig"),
            "partial-fault-version-caption", versions.Preview);

        vm.ImportMeasurement(VirtualTelemetryLab.Create("voltage-dips"));
        vm.TriggerMetric = vm.Metrics.ToList().FindIndex(p => p.Key == "voltage");
        vm.TriggerThreshold = null!;
        check(vm.TriggerThreshold == "", "cleared-trigger-input", vm.TriggerThreshold);
        vm.TriggerThreshold = "13";
        vm.TriggerHysteresis = "0";
        vm.TriggerBefore = vm.TriggerAfter = "10";
        vm.TriggerDirection = 0;
        // A full list may already contain unrelated manually entered markers.
        for (int i = 0; i < MeasurementWorkbench.MaxMarkers; i++)
        {
            vm.MeasurementNote = "manual " + i;
            Run(vm.MeasurementAddMarkerCommand);
        }
        var before = vm.MeasurementMarkerRows.ToArray();
        Run(vm.AnalyzeTriggersCommand);
        int windows = vm.TriggerRows.Count;
        Run(vm.MarkTriggersCommand);
        check(windows > 0 && before.Length == MeasurementWorkbench.MaxMarkers &&
            vm.MeasurementMarkerRows.SequenceEqual(before) && vm.TriggerStatus.Contains($"{windows} wegen Limit ausgelassen"),
            "capacity-protects-existing-manual-markers", vm.TriggerStatus);
    }
}
