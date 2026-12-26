using System.Globalization;
using System.Text;

namespace OBDetektiv.Core;

// One read code with everything a driver needs at a glance.
public sealed record FaultCard(string Code, string Title, string Status, DtcUrgencyInfo Urgency, string Hint, string Check);

// Plain-text summary of the fault memory for a workshop or a forum post: codes with status and
// urgency, the freeze frame in words and the fitting checks. Contains no VIN and no raw traces.
public static class WorkshopNote
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static IReadOnlyList<FaultCard> Cards(IReadOnlyList<VisitFaultSection> faults) =>
        faults.Where(f => f.Read).SelectMany(f => f.Codes.Select(c => (Code: c.Trim().ToUpperInvariant(), f.Label)))
            .GroupBy(x => x.Code, StringComparer.Ordinal)
            .Select(g =>
            {
                var info = DtcCatalog.Describe(g.Key);
                return new FaultCard(g.Key, info.Title, string.Join(", ", g.Select(x => x.Label).Distinct()), DtcUrgency.For(g.Key), info.Hint, DtcGuide.CheckText(g.Key));
            })
            .OrderBy(c => c.Urgency.Level).ThenBy(c => c.Code, StringComparer.Ordinal).ToArray();

    public static string Build(IReadOnlyList<VisitFaultSection> faults, bool simulated, VehicleDataSnapshot? data, DateTimeOffset createdLocal, string vehicle)
    {
        var s = new StringBuilder();
        if (simulated) s.AppendLine("SIMULATION – erfundene Werte, kein echtes Fahrzeug.");
        s.AppendLine($"Fehlerspeicher Motorsteuergerät (Standard-OBD), Bericht erstellt am {createdLocal.ToString("dd.MM.yyyy HH:mm", De)}");
        if (vehicle.Trim().Length > 0) s.AppendLine("Fahrzeug: " + vehicle.Trim());
        foreach (var f in faults.Where(f => !f.Read)) s.AppendLine($"{f.Label}: nicht gelesen ({f.Note}).");
        var cards = Cards(faults);
        if (cards.Count == 0) s.AppendLine(faults.Any(f => f.Read) ? "In den gelesenen Listen kein Code." : "Kein Fehlerspeicher gelesen.");
        foreach (var c in cards)
        {
            s.AppendLine();
            s.AppendLine($"{c.Code} – {c.Title} [{c.Status}]");
            s.AppendLine($"  Dringlichkeit: {c.Urgency.Label}. {c.Urgency.Advice}");
            if (c.Hint.Length > 0) s.AppendLine("  Hinweis: " + c.Hint);
        }
        if (data is { FreezeFrameDtc: not null } &&
            data.Source == (simulated ? ElmVehicleData.SimulationSource : ElmVehicleData.Source) &&
            FreezeFrameStory.Read(data) is { } story)
        {
            s.AppendLine();
            s.AppendLine("Freeze Frame: " + FreezeFrameStory.Text(story));
        }
        var checks = DtcGuide.ForCodes(cards.Select(c => c.Code));
        if (checks.Count > 0)
        {
            s.AppendLine();
            s.AppendLine("Sinnvolle nächste Messungen:");
            foreach (var (check, codes) in checks) s.AppendLine($"  - {check.Title} (zu {string.Join(", ", codes)})");
        }
        s.AppendLine();
        s.AppendLine("Nur Motorsteuergerät, nur lesend. Andere Steuergeräte nicht geprüft. Die Einstufung ist eine grobe Orientierung, keine Reparaturentscheidung.");
        return VinMask.Apply(s.ToString());
    }
}
