using OBDetektiv.Core;

internal static class VisitReportChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var now = DateTimeOffset.Parse("2026-12-20T10:00:00+01:00");
        var open = ElmLiveLab.Run("thermostat-open").Result.Recording!;
        var faults = VisitReport.FromElm(ElmFaultLab.Run("pending-codes").Result);
        check(faults.Count == 3 && faults[1].Codes.SequenceEqual(["P0133"]), "ELM fault result maps to confirmed, pending and permanent sections");

        var html = VisitReport.Render(new(now, "Q5 <b>", "Anzeige <script>x</script>", faults, true, open, 7));
        check(html.Contains("SIMULATION") && html.Contains("Verdacht: Thermostat") && html.Contains("P0133"), "Report includes simulation label, thermostat verdict and codes");
        check(!html.Contains("<script>") && !html.Contains("<b>") && html.Contains("&lt;script&gt;"), "User text is HTML-escaped");
        check(html.Contains("<svg") && html.Contains("Was jetzt zu tun ist"), "Report includes chart and remedies");

        var empty = VisitReport.Render(new(now, "", "", null, false, null, null));
        check(empty.Contains("nicht gelesen") && empty.Contains("Keine Live-Messung") && !empty.Contains("SIMULATION"), "Empty report states what is missing");

        var p0128 = VisitReport.Render(new(now, "Q5", "", VisitReport.FromCodes(["P0128"]), false, null, null));
        check(p0128.Contains("P0128") && p0128.Contains("unter Thermostat-Regeltemperatur"), "Known cooling codes get a description");

        // Real codes are not mixed into the thermostat rating of a simulated recording.
        var mixed = VisitReport.Render(new(now, "Q5", "", VisitReport.FromCodes(["P0128"]), false, ElmLiveLab.Run("thermostat-ok").Result.Recording!, null));
        check(mixed.Contains("Kein Hinweis auf einen Thermostatfehler"), "Real codes do not change the rating of a simulated recording");

        var partial = VisitReport.FromElm(ElmFaultLab.Run("pending-timeout").Result);
        var partialInput = new VisitReportInput(now, "Q5", "", partial, true, null, null);
        check(partial is [{ Read: true }, { Read: false }, { Read: false }] &&
              VisitReport.Render(partialInput).Contains("Fehlerspeicher unvollst") &&
              VisitSummary.Text(partialInput).Contains("Mode 0A") && VisitSummary.Text(partialInput).Contains("Mode 07"),
            "A pending timeout and an unqueried permanent list stay open in both reports");
        check(VisitReport.AllCodes([new("A", true, ["P0128"], ""), new("B", false, ["P0401"], "")]).SequenceEqual(["P0128"]),
            "Unread lists cannot contribute codes");
        var warm = ElmLiveLab.Run("thermostat-ok").Result.Recording!;
        var syntheticFixture = warm with { Source = ElmLive.Source };
        var codes = VisitReport.FromCodes(["P0128"]);
        check(VisitReport.CodesForRecording(syntheticFixture, partial, false) is null &&
              VisitReport.CodesForRecording(syntheticFixture, VisitReport.FromElm(ElmFaultLab.Run("empty").Result), false) is { Count: 0 },
            "Thermostat distinguishes an incomplete reading from an empty one");
        check(VisitReport.CodesForRecording(syntheticFixture, codes, true) is null &&
              VisitReport.CodesForRecording(warm, codes, true) is null &&
              VisitReport.CodesForRecording(syntheticFixture with { Source = ExternalMeasurements.Source }, codes, false) is null,
            "Independent simulations and external imports are not automatically paired with the current codes");
        var imported = new VisitReportInput(now, "Test", "", codes, false, syntheticFixture, null, RecordingImported: true);
        check(VisitReport.Render(imported).Contains("Kein Hinweis auf einen Thermostatfehler") &&
              OverallPicture.Build(imported).Items.Single(i => i.Source == "Thermostat").Level == FindingLevel.Normal &&
              VisitReport.CodesForRecording(syntheticFixture, codes, false) is ["P0128"],
            "Reopened ELM files are distinct from the current visit in both overview and HTML");
        var data = ElmDataLab.Run("mil-on").Result.Data!;
        check(!WorkshopNote.Build(codes, false, data, now, "Test").Contains("Freeze Frame:") &&
              !WorkshopNote.Build(codes, true, data with { Source = ElmVehicleData.Source }, now, "Test").Contains("Freeze Frame:"),
            "Workshop note cannot attach a freeze frame from the other source");

        bool rejected = false; try { VisitReport.Render(new(now, new string('x', 200), "", null, false, null, null)); } catch (ArgumentException) { rejected = true; }
        check(rejected, "Over-long vehicle text rejected");
        rejected = false; try { VisitReport.Save(Path.Combine(Path.GetTempPath(), "x.txt"), new(now, "", "", null, false, null, null)); } catch (ArgumentException) { rejected = true; }
        check(rejected, "Report requires .html extension");
    }
}
