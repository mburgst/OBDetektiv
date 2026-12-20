using System.Globalization;

namespace OBDetektiv.Core;

// Drive-cycle helper for open self-tests (readiness monitors). Generic, own guidance for passenger
// cars; the exact enabling conditions are manufacturer-specific. Read-only: nothing is reset or forced.
public sealed record ReadinessStep(string Monitor, string Condition);
public sealed record ReadinessGuideResult(FindingLevel Level, string Headline, IReadOnlyList<ReadinessStep> Open, IReadOnlyList<string> DrivePlan,
    string Inspection, IReadOnlyList<string> Limits)
{
    public string Text => Headline + (Open.Count > 0
        ? "\n\nOffen:\n" + string.Join("\n", Open.Select(o => $"• {o.Monitor}: {o.Condition}")) + "\n\nFahrprogramm:\n" + string.Join("\n", DrivePlan.Select((p, i) => $"{i + 1}. {p}"))
        : "") + "\n\n" + Inspection;
}

public static class ReadinessGuide
{
    private static readonly Dictionary<string, string> Conditions = new(StringComparer.Ordinal)
    {
        ["misfire"] = "läuft ständig mit; ist meist nach wenigen Minuten Fahrt fertig.",
        ["fuel"] = "läuft ständig mit; braucht warmen Motor und einige Minuten gleichmäßige Fahrt.",
        ["components"] = "läuft ständig mit; ist meist sofort fertig.",
        ["catalyst"] = "warmer Motor, mehrere Minuten gleichmäßig 60–90 km/h, danach ohne Bremse ausrollen lassen.",
        ["heated-catalyst"] = "wie der Katalysator: warm, gleichmäßige Fahrt, Ausrollen.",
        ["evap"] = "Kaltstart nach mindestens 8 Stunden Standzeit, Tank zwischen einem Viertel und drei Vierteln voll, mildes Wetter. Kann mehrere Tage dauern.",
        ["secondary-air"] = "Kaltstart und die ersten 1–2 Minuten im Leerlauf laufen lassen.",
        ["oxygen"] = "warmer Motor, gleichmäßig 60–90 km/h, dann mehrmals ohne Gas und ohne Bremse ausrollen.",
        ["oxygen-heater"] = "Kaltstart und etwa 10 Minuten Fahrt.",
        ["egr-vvt"] = "warmer Motor, mehrmals aus etwa 80 km/h ohne Bremse ausrollen; dazu gleichmäßige Teillast.",
        ["nmhc"] = "warmer Motor, längere gleichmäßige Fahrt auf Landstraße oder Autobahn.",
        ["nox"] = "warmer Motor, AdBlue ausreichend, mindestens 20 Minuten Autobahn mit gleichmäßiger Last.",
        ["boost"] = "warmer Motor, mehrmals aus niedriger Drehzahl zügig beschleunigen (im erlaubten Rahmen).",
        ["exhaust-sensor"] = "warmer Motor, wechselnde Last und mehrmals Ausrollen.",
        ["pm"] = "20–30 Minuten Autobahn mit konstanter Geschwindigkeit; der Partikelfilter muss eventuell erst regenerieren."
    };

    public static readonly IReadOnlyList<string> Limits = [
        "Allgemeine Hinweise. Die genauen Bedingungen legt jeder Hersteller selbst fest; manche Selbsttests brauchen mehrere Fahrten.",
        "Nur im erlaubten Straßenverkehr und mit angepasster Geschwindigkeit fahren. OBDetektiv wird während der Fahrt nicht bedient.",
        "OBDetektiv setzt keine Selbsttests zurück und erzwingt keine. Ob ein Selbsttest fertig ist, zeigt nur eine neue Lesung."
    ];

    public static ReadinessGuideResult Build(VehicleDataSnapshot data)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        if (data.Readiness is not { } r)
            return new(FindingLevel.NotAssessable, "Bereitschaft nicht gelesen.", [], [], "Für den Vorcheck zur Abgasuntersuchung zuerst die Fahrzeugdaten lesen.", Limits);
        var sup = r.Monitors.Where(m => m.Supported).ToArray();
        var open = sup.Where(m => m.State != "complete").Select(m => new ReadinessStep(m.Name, Conditions.GetValueOrDefault(m.Id, "mit warmem Motor gemischt fahren (Stadt, Landstraße, Autobahn)."))).ToArray();
        double? clearKm = data.Values.FirstOrDefault(v => v.Key == "clear-distance")?.Value;
        double? warm = data.Values.FirstOrDefault(v => v.Key == "warmups")?.Value;
        string since = clearKm is { } km ? $" Seit dem letzten Löschen {km.ToString("#,0", de)} km" + (warm is { } w ? $" und {w.ToString("0", de)} Warmläufe." : ".") : "";

        string inspection = r.MilRequested
            ? "Vorcheck Abgasuntersuchung: Die Motorkontrollleuchte ist an. Damit besteht das Fahrzeug die AU nicht; zuerst den Fehler beheben lassen."
            : open.Length == 0
                ? "Vorcheck Abgasuntersuchung: Leuchte aus und alle unterstützten Selbsttests abgeschlossen. Aus Sicht der Standarddiagnose bereit."
                : $"Vorcheck Abgasuntersuchung: {open.Length} Selbsttest(s) offen. Prüfstellen erwarten meist abgeschlossene Selbsttests; sonst kann die AU scheitern oder muss wiederholt werden. Vorher fahren und erneut lesen.";

        if (open.Length == 0)
            return new(r.MilRequested ? FindingLevel.Abnormal : FindingLevel.Normal, $"Alle {sup.Length} unterstützten Selbsttests sind abgeschlossen.{since}", [], [], inspection, Limits);

        bool diesel = r.IgnitionType == "compression";
        var ids = sup.Where(m => m.State != "complete").Select(m => m.Id).ToHashSet();
        var plan = new List<string>();
        if (ids.Overlaps(["evap", "secondary-air", "oxygen-heater"]))
            plan.Add("Fahrzeug mindestens 8 Stunden stehen lassen, dann kalt starten" + (ids.Contains("secondary-air") ? " und 1–2 Minuten im Leerlauf laufen lassen." : "."));
        else plan.Add("Starten; ein Kaltstart schadet nicht.");
        plan.Add("10 Minuten Stadtverkehr, bis der Motor warm ist (Kühlmittel über 80 °C).");
        plan.Add(diesel ? "20–30 Minuten Autobahn oder Landstraße mit gleichmäßiger Geschwindigkeit." : "10–15 Minuten Landstraße mit gleichmäßig 60–90 km/h.");
        if (ids.Overlaps(["catalyst", "heated-catalyst", "oxygen", "egr-vvt", "exhaust-sensor"]))
            plan.Add("Mehrmals aus etwa 80–90 km/h ohne Gas und ohne Bremse ausrollen lassen, wo das gefahrlos geht.");
        if (ids.Contains("boost")) plan.Add("Einige Male aus niedriger Drehzahl zügig beschleunigen.");
        plan.Add("Anhalten, 1 Minute im Leerlauf laufen lassen, Motor aus. Danach die Fahrzeugdaten erneut lesen.");
        if (ids.Contains("evap")) plan.Add("Tankentlüftung: das Programm an mehreren Tagen mit Kaltstart wiederholen, Tank nicht ganz voll oder ganz leer.");

        string head = $"{open.Length} von {sup.Length} Selbsttests noch offen.{since}" +
            (clearKm is < 200 ? " Der Fehlerspeicher wurde vor kurzem gelöscht; das erklärt offene Selbsttests." : "");
        return new(r.MilRequested ? FindingLevel.Abnormal : FindingLevel.Notice, head, open, plan, inspection, Limits);
    }
}
