using OBDetektiv.Core;

internal static class OverallPictureChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var empty = OverallPicture.Build(new(DateTimeOffset.Now, "", "", null, false, null, null));
        check(empty.Items.Count == 0 && empty.Headline.StartsWith("Noch nichts") && empty.Missing.Count >= 3, "Empty visit: nothing claimed, missing parts named");

        var faults = new List<VisitFaultSection>
        {
            new("Bestätigt (Mode 03)", true, ["P0128"], ""),
            new("Anstehend (Mode 07)", true, ["P0401"], ""),
            new("Permanent (Mode 0A)", true, ["P0128"], ""),
        };
        var thermo = ElmLiveLab.Run("thermostat-open").Result.Recording!;
        var picture = OverallPicture.Build(new(DateTimeOffset.Now, "", "", faults, true, thermo, 8));
        var p0128 = picture.Items.Where(i => i.Topic == "P0128").ToArray();
        check(p0128.Length == 1 && p0128[0].Level == FindingLevel.Abnormal && p0128[0].Text.Contains("Permanent"), "Code stored twice appears once, as abnormal");
        check(picture.Items.Single(i => i.Topic == "P0401").Level == FindingLevel.Notice, "Pending code is a notice");
        check(picture.Items.Single(i => i.Source == "Thermostat").Level == FindingLevel.Abnormal, "Thermostat suspicion is in the picture");
        check(picture.Priorities.First().Level == FindingLevel.Abnormal && picture.Priorities.SkipWhile(i => i.Level == FindingLevel.Abnormal).All(i => i.Level == FindingLevel.Notice),
            "Priorities ordered: abnormal before notice");
        check(picture.Simulated && picture.Headline.StartsWith("SIMULATION") && picture.Covered.Contains("Fehlerspeicher") && picture.Missing.Any(m => m.StartsWith("Batterie")),
            "Simulation labelled, coverage and gaps listed");
        var html = VisitReport.Render(new(DateTimeOffset.Now, "Test", "", faults, true, thermo, 8));
        check(html.Contains("Was zuerst zu tun ist") && html.IndexOf("Was zuerst", StringComparison.Ordinal) < html.IndexOf("Fehlerspeicher Motorsteuerger", StringComparison.Ordinal),
            "Report lists priorities before the details");
    }
}
