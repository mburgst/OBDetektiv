using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.J2534;

internal static partial class OfflineWorkflows
{
    private static void LabFailureDisplays(Action<bool, string, string> check)
    {
        void Failure(string text, string expected, string label) =>
            check(text.StartsWith("SIMULATION") && text.Contains(expected), label, text);

        var adapter = VirtualAdapterLab.Run("positive");
        var failed = adapter with { MatchesExpectation = false, Outcome = "unexpected" };
        Failure(LabText.Adapter(failed), "Abweichung", "adapter-mismatch");
        Failure(LabText.Adapters([adapter, failed]), "FAIL · positive · unexpected", "adapter-mixed-suite");
        var probe = VirtualProbeLab.Suite()[0];
        Failure(LabText.Probes([probe, probe with { MatchesExpectation = false }]), "Abweichung · ", "probe-mixed-suite");
        var lifecycle = VirtualLifecycleLab.Suite()[0];
        Failure(LabText.Lifecycle([lifecycle with { MatchesExpectation = false }]), "FAIL · ", "lifecycle-mismatch");
        var ecu = VirtualEcuLab.Run("part", "healthy");
        var bad = ecu with { MatchesExpectation = false, Outcome = "unexpected" };
        Failure(LabText.Ecu(bad), "Abweichung von Erwartung!", "ecu-mismatch");
        Failure(LabText.Ecus([bad, ecu]), "FAIL · part / healthy · unexpected", "ecu-mixed-suite");

        var vm = new MainViewModel();
        var seen = new List<string>();
        vm.SimulateFirstId(address =>
        {
            seen.Add(address);
            return Gd101IdentityLab.Run(address, address == "03" ? "close" : "ok");
        });
        check(seen.SequenceEqual(["19", "03"]) && vm.FirstIdRows.Count == 2 &&
            vm.FirstIdStatus.Contains("Stopp bei 03") && vm.FirstIdStatus.Contains(Gd101IdentityLab.Run("03", "close").Detail),
            "identity-simulation-stops-on-first-incomplete", vm.FirstIdStatus);
        seen.Clear();
        vm.SimulateCan(address =>
        {
            seen.Add(address);
            return Tp20NativeLab.Run(address, "open");
        });
        check(seen.Count == 1 && vm.FirstIdStatus.Contains("Stopp bei " + seen[0]),
            "can-simulation-stops-on-first-failure", vm.FirstIdStatus);
        var capture = Gd101Tp20Lab.Sample(Gd101Tp20.Plan().First().Address);
        var open = Gd101Tp20.Review(capture with { Closed = false });
        check(MainViewModel.TpDetail(open).Contains("Treiberabschluss offen"), "tp20-open-warning", open.Detail);
    }
}
