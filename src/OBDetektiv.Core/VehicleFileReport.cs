using System.Globalization;
using System.Text;

namespace OBDetektiv.Core;

// The "vehicle file" as one HTML page to keep or pass on: maintenance status, chronology and the
// trends of vehicle data and fault codes. No VIN, no raw traces; review before sharing.
public static class VehicleFileReport
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static string Render(string vehicle, DateTimeOffset createdLocal, IReadOnlyList<ServiceDue> service, IReadOnlyList<TimelineEvent> timeline,
        VehicleHistoryResult? vehicleHistory, FaultHistoryResult? faultHistory)
    {
        if (vehicle.Length > VisitReport.MaxVehicle) throw new ArgumentException("Fahrzeugtext zu lang.");
        static string E(string s) => VisitReport.E(s);
        string Css(FindingLevel l) => l switch { FindingLevel.Abnormal => "bad", FindingLevel.Notice => "warn", FindingLevel.Normal => "ok", _ => "na" };
        var h = new StringBuilder("<!doctype html><html lang=\"de\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>");
        h.Append(E("Fahrzeugakte " + vehicle)).Append("</title><style>").Append(VisitReport.Style).Append("</style></head><body><header><h1>Fahrzeugakte</h1><p class=\"sub\">")
         .Append(E((vehicle.Length > 0 ? vehicle : "Fahrzeug nicht angegeben") + " · erstellt " + createdLocal.ToString("dd.MM.yyyy HH:mm", De))).Append("</p>");
        if (vehicleHistory?.Rows.Any(r => r.Simulated) == true || faultHistory?.Simulated == true)
            h.Append("<p class=\"sim\">SIMULATION · Diese Akte enthält erfundene Werte und sagt nichts über ein echtes Fahrzeug aus.</p>");
        h.Append("</header>");

        h.Append("<section><h2>Wartung</h2>");
        if (service.Count == 0) h.Append("<p>Kein Wartungsplan eingetragen.</p>");
        else
        {
            h.Append("<table><tr><th>Was</th><th>Stand</th><th>Zuletzt</th></tr>");
            foreach (var d in service)
            {
                string last = string.Join(", ", new[] { d.Item.LastDate?.ToString("dd.MM.yyyy", De), d.Item.LastKm is { } km ? km.ToString("#,0", De) + " km" : null }.OfType<string>());
                string cls = d.State switch { ServiceState.Overdue => "bad", ServiceState.Soon => "warn", ServiceState.Ok => "ok", _ => "na" };
                h.Append("<tr><td>").Append(E(d.Item.Name)).Append("</td><td class=\"").Append(cls).Append("\">").Append(E(ServicePlan.Label(d.State) + ": " + d.Text))
                 .Append("</td><td>").Append(E(last.Length > 0 ? last : "—")).Append("</td></tr>");
            }
            h.Append("</table><p class=\"sub\">Intervalle sind Einträge des Halters, keine Herstellerangaben.</p>");
        }
        h.Append("</section>");

        h.Append("<section><h2>Chronik</h2>");
        if (timeline.Count == 0) h.Append("<p>Noch nichts gespeichert.</p>");
        else
        {
            h.Append("<table><tr><th>Wann</th><th>Was</th><th>Einzelheiten</th></tr>");
            foreach (var e in timeline)
                h.Append("<tr><td>").Append(E(VehicleTimeline.DateText(e.When))).Append("</td><td class=\"").Append(Css(e.Level)).Append("\">").Append(E(e.Title))
                 .Append("</td><td>").Append(E(e.Detail)).Append("</td></tr>");
            h.Append("</table>");
        }
        h.Append("</section>");
        if (faultHistory is { Readings: >= 2 } fh) h.Append(FaultHistory.SectionHtml(fh));
        if (vehicleHistory is { } vh && vh.Rows.Count >= 2) h.Append(VehicleHistory.SectionHtml(vh));
        h.Append("<footer>Erstellt mit OBDetektiv ").Append(E(AppVersion.Value)).Append(". Nur lesende Standarddiagnose des Motorsteuergeräts. Enthält keine Fahrgestellnummer; vor dem Weitergeben trotzdem prüfen.</footer></body></html>");
        return h.ToString();
    }
}
