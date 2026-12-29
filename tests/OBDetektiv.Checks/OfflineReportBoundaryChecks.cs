using OBDetektiv.Core;

internal static class OfflineReportBoundaryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var a = GraCycleLab.Example("same", "A");
        var b = GraCycleLab.Example("same", "B");
        var pair = GraCycles.Compare(a, b);
        var original = pair.Rows.Single(row => row.Module == "16" && row.Step == "set");
        var absent = original with { State = "incomplete", A = null, UnknownPhases = ["before", "during", "after"] };
        var incomplete = pair with { Rows = pair.Rows.Select(row => row == original ? absent : row).ToArray() };
        check(incomplete.Investigation.Quality!.Gaps.Any(gap => gap.Contains("vorher, während, danach")),
            "Preserve the exact missing phases on an explicitly incomplete row");
        foreach (var missing in new[] { original with { A = null }, original with { B = null, State = "changed" } })
        {
            var rows = pair.Rows.Select(row => row == original ? missing : row).ToArray();
            var plan = GraFollowUp.Build(rows, GraCycles.Review(a), GraCycles.Review(b), a.Context, b.Context);
            var partial = pair with { Rows = rows, Plan = plan };
            check(plan.Complete == 11 && plan.Contrasts.Length == 0 &&
                plan.Open.Any(item => item.Contains("16 SET") && item.Contains("Spur")),
                "A one-sided SET row is not a complete comparison");
            var next = partial.Investigation;
            check(next.Alternatives.Count == 0 && next.Quality is { Complete: 3 } q &&
                q.Gaps.Any(gap => gap.Contains("16 SET")), "A missing side blocks hypotheses about signal propagation");
            string sheet = System.Net.WebUtility.HtmlDecode(OfflineTestSheet.Cruise(partial));
            check(sheet.Contains("Lücke") && sheet.Contains("fehlt"), "Worksheet marks a missing track as a gap");
        }

        var gateway = new ReferencePlanItem("19", "Gateway", "reference-response", "", "", true);
        var focus = new ReferencePlanResult("demo", "simulation", "cruise", DateTimeOffset.UnixEpoch, [gateway], "");
        check(focus.Focus.Single().Contains("Identität lückenhaft"), "A response alone is not a complete identity");

        var input = new VisitReportInput(DateTimeOffset.UnixEpoch, "Demo", "", null, false,
            ElmLiveLab.Run("warm-idle").Result.Recording!, null, ElmDataLab.Run("mil-on").Result.Data);
        var result = VisitAnalysis.Evaluate(input);
        var snapshotOnly = VisitReport.Render(input, result with { Live = null });
        var noThermostat = VisitReport.Render(input, result with { Thermostat = null });
        var noFindings = VisitReport.Render(input, result with { VehicleData = null });
        check(snapshotOnly.Contains("SIMULATION") && !snapshotOnly.Contains("<h2>Live-Messung") &&
            !noThermostat.Contains("<h2>Thermostat-Prüfung") && !noFindings.Contains("<h2>Fahrzeugdaten Motorsteuergerät"),
            "Partial visit analyses omit sections without a supporting result");
        var thermostat = result.Thermostat! with { Verdict = ThermostatVerdict.Borderline, Remedies = [] };
        var picture = OverallPicture.Build(input, result with { Thermostat = thermostat });
        check(picture.Items.Single(i => i.Source == "Thermostat").NextStep == "—",
            "A missing recommendation does not supply a repair step");
    }
}
