using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    // Fictional external format, responder and offsets. These samples are never sent to any ECU.
    private static GraCycle ExternalCycle(GraCycle source, string profile)
    {
        GraPhase Phase(GraPhase phase) => phase.Reply is { } reply
            ? phase with { Reply = reply with { Hex = "62ABCD" + reply.Hex[2..] } } : phase;
        var capture = source.Capture with
        {
            Source = "offline-unverified",
            Sequences = source.Capture.Sequences.Select(s => s with { Phases = s.Phases.Select(Phase).ToArray() }).ToArray()
        };
        var catalog = source.Catalog with { Signals = source.Catalog.Signals.Select(d => d with
        {
            Ecu = d.Ecu with { Protocol = "uds" }, Validation = "unverified",
            ResponsePrefixHex = "62ABCD", PayloadBytes = 4, Offset = 3
        }).ToArray() };
        return GraCycles.Create(capture, catalog, profile, source.Context.CycleId, "unknown", null);
    }

    private static void MonitorProfiles(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        var a = GraCycleLab.Example("set", "A");
        var b = GraCycleLab.Example("set", "B");
        Run(vm.ShowGraCommand);
        check(!vm.HasMonitor && !vm.CanPackCycle, "empty-review-keeps-monitor-empty", vm.MonitorStatus);
        vm.VehicleLabel = "Offline monitor fixture";
        vm.VehicleYear = "2010";
        Run(vm.HistoryAddVehicleCommand);
        var profile = vm.HistoryVehicle!;
        var first = ExternalCycle(a with { Capture = a.Capture with { CapturedUtc = null } }, profile.Id);
        var second = ExternalCycle(b, profile.Id);
        var left = Save(dir, "first.json", first);
        var right = Save(dir, "second.json", second);
        vm.CycleA = left;
        Run(vm.LoadCyclesCommand);
        check(vm.HasMonitor && !vm.MonitorPair && vm.MonitorContext.Contains("Zeit unbekannt") &&
            vm.MonitorContext.Contains("Spannung offen"), "monitor-unknown-time-and-supply", vm.MonitorStatus);
        vm.CycleA = left;
        check(vm.HasMonitor, "reselecting-same-cycle-keeps-review", vm.MonitorStatus);
        vm.ShowCycleSeries([left, right]);
        check(vm.HasSeries && !vm.HasMonitor && !vm.CanPackCycle, "monitor-same-profile-series", vm.SeriesSummary);
        vm.GraPath = Save(dir, "capture.json", first.Capture);
        vm.GraDefinitions = Save(dir, "catalog.json", first.Catalog);
        Run(vm.GraImportCommand);
        Run(vm.ShowGraCommand);
        check(vm.GraStatus.StartsWith("OFFLINE") && vm.HasGraTracks && vm.CanPackCycle &&
            vm.MonitorContext.Contains("Zeit unbekannt"), "external-capture-unverified", vm.GraStatus);
        vm.CycleId = "external-one";
        vm.ConfirmCycle = true;
        var confirmation = vm.CycleConfirmation;
        vm.ConfirmCycle = true;
        check(ReferenceEquals(confirmation, vm.CycleConfirmation) &&
            vm.PrepareCycle().Context.VehicleProfileId == profile.Id, "cycle-bound-to-selected-profile", vm.CycleTarget);
        vm.HistoryVehicle = null;
        check(!vm.ConfirmCycle, "profile-change-revokes-approval", "");
        vm.CycleA = left;
        Run(vm.LoadCyclesCommand);
        check(!vm.HasMonitor && vm.MonitorStatus.Contains("Fahrzeugprofil"), "cycle-reject-other-profile", vm.MonitorStatus);
        try { vm.ShowCycleSeries([left, right]); check(false, "foreign-series-accepted", ""); }
        catch (InvalidDataException ex)
        {
            check(ex.Message.Contains("Fahrzeugprofil") && !vm.HasSeries && !vm.HasMonitor,
                "series-reject-other-profile", ex.Message);
        }

        // A shared anomaly and an incomplete difference must both survive the attention filter.
        var odd = a with { Capture = b.Capture with { CapturedUtc = a.Capture.CapturedUtc } };
        vm.CycleA = Save(dir, "odd.json", odd);
        vm.CycleB = Save(dir, "same-odd.json", b);
        vm.AttentionOnly = true;
        Run(vm.LoadCyclesCommand);
        check(vm.MonitorRows.Any(r => r.Status == "gleich auffällig"), "same-odd-track-visible", vm.MonitorStatus);
        var sequences = b.Capture.Sequences.Select(s => s.Module == "01" && s.Bindings[0].Step == "set"
            ? s with { Phases = [s.Phases[0], s.Phases[1], new(s.Phases[2].Milliseconds, "timeout", null)] } : s).ToArray();
        vm.CycleA = Save(dir, "expected.json", a);
        vm.CycleB = Save(dir, "partial.json", b with { Capture = b.Capture with { Sequences = sequences } });
        Run(vm.LoadCyclesCommand);
        check(vm.MonitorRows.Any(r => r.Status == "Teildifferenz" && r.B[2].Text == "?") &&
            vm.MonitorComparison is { Changed: 0, Incomplete: 1 }, "partial-change-is-not-complete", vm.MonitorStatus);
    }
}
