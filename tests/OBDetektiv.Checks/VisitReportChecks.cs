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

        bool rejected = false; try { VisitReport.Render(new(now, new string('x', 200), "", null, false, null, null)); } catch (ArgumentException) { rejected = true; }
        check(rejected, "Over-long vehicle text rejected");
        rejected = false; try { VisitReport.Save(Path.Combine(Path.GetTempPath(), "x.txt"), new(now, "", "", null, false, null, null)); } catch (ArgumentException) { rejected = true; }
        check(rejected, "Report requires .html extension");
    }
}
