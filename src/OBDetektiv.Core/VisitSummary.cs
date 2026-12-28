using System.Globalization;
using System.Text;

namespace OBDetektiv.Core;

// The whole visit as short plain text to paste into a message or e-mail: what needs doing first,
// what was unremarkable, what was not checked, and due maintenance. Built only from the overall
// picture, so it says nothing the analyses did not say. Typed VINs are hidden.
public static class VisitSummary
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static string Text(VisitReportInput input) => Text(input, OverallPicture.Build(input));

    internal static string Text(VisitReportInput input, OverallPictureResult p)
    {
        var s = new StringBuilder();
        s.AppendLine($"OBDetektiv – Kurzbericht vom {input.CreatedLocal.ToString("dd.MM.yyyy HH:mm", De)}");
        if (input.Vehicle.Trim().Length > 0) s.AppendLine("Fahrzeug: " + input.Vehicle.Trim());
        if (p.Simulated && !p.Headline.StartsWith("SIMULATION", StringComparison.Ordinal)) s.AppendLine("SIMULATION – enthält erfundene Werte, kein Befund über ein echtes Fahrzeug.");
        if (input.Context is { } context) s.AppendLine(context.Summary);
        s.AppendLine(p.Headline);

        var first = p.Priorities;
        if (first.Count > 0)
        {
            s.AppendLine().AppendLine("Zuerst:");
            int n = 1;
            foreach (var i in first)
            {
                s.AppendLine($"{n++}. " + (i.Text.StartsWith(i.Topic, StringComparison.Ordinal) ? i.Text : $"{i.Topic}: {i.Text}"));
                if (i.NextStep is { Length: > 0 } next && next != "—") s.AppendLine("   Nächster Schritt: " + next);
            }
        }
        if (p.Items.FirstOrDefault(i => i.Topic == "Fahrtübersicht") is { } trip) s.AppendLine().AppendLine("Fahrt: " + trip.Text);
        var fine = p.Items.Where(i => i.Level == FindingLevel.Normal && i.Topic != "Fahrtübersicht").Select(i => i.Topic).Distinct().ToArray();
        if (fine.Length > 0) s.AppendLine().AppendLine("Unauffällig: " + string.Join(", ", fine) + ".");
        if (input.Service is { } service)
        {
            var due = service.Where(d => d.State is ServiceState.Overdue or ServiceState.Soon).ToArray();
            if (due.Length > 0)
            {
                s.AppendLine().AppendLine("Wartung:");
                foreach (var d in due) s.AppendLine($"- {d.Item.Name}: {ServicePlan.Label(d.State)}, {d.Text}");
            }
        }
        s.AppendLine();
        if (p.Covered.Count > 0) s.AppendLine("Geprüft: " + string.Join(", ", p.Covered) + ".");
        if (p.Missing.Count > 0) s.AppendLine("Nicht gemacht: " + string.Join("; ", p.Missing) + ".");
        if (input.Notes.Trim().Length > 0) s.AppendLine().AppendLine("Notizen: " + input.Notes.Trim());
        s.AppendLine().AppendLine("Nur lesende Standarddiagnose des Motorsteuergeräts. Grobe Orientierung, keine Reparaturentscheidung.");
        return VinMask.Apply(s.ToString());
    }
}
