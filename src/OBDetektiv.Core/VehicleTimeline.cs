using System.Globalization;

namespace OBDetektiv.Core;

public sealed record TimelineEvent(DateTimeOffset When, string Kind, string Title, string Detail, FindingLevel Level);

// One chronological list of everything stored about a vehicle: standard-data readings, fault-memory
// readings, battery tests and the person's own entries (maintenance notes, archived sessions).
// It only lists what was stored; it does not judge beyond the stored findings.
public static class VehicleTimeline
{
    public const int MaxEvents = 300;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(double v, string f = "#,0") => v.ToString(f, De);

    public static IReadOnlyList<TimelineEvent> Build(IEnumerable<VehicleDataSnapshot> readings, IEnumerable<FaultReading> faults,
        IEnumerable<BatteryRecord> battery, IEnumerable<TimelineEvent> own)
    {
        var list = new List<TimelineEvent>();
        foreach (var s in readings.Where(r => r.CapturedUtc is not null))
        {
            var row = VehicleHistory.Row(s);
            var parts = new List<string>();
            if (row.Odometer is { } km) parts.Add($"{N(km)} km");
            if (row.Mil is { } mil) parts.Add(mil ? "Motorleuchte an" : "Motorleuchte aus");
            if (row.ReadySupported > 0) parts.Add($"Selbsttests {row.ReadyDone}/{row.ReadySupported}");
            if (row.FreezeDtc is { } ff) parts.Add($"Freeze Frame {ff}");
            if (row.Mode06Fails > 0) parts.Add($"{row.Mode06Fails} Bordprüfung(en) außerhalb");
            list.Add(new(s.CapturedUtc!.Value, "Fahrzeugdaten", "Fahrzeugdaten gelesen", string.Join(" · ", parts),
                row.Mil == true || row.Mode06Fails > 0 ? FindingLevel.Abnormal : FindingLevel.Normal));
        }
        FaultReading? previous = null;
        foreach (var f in faults.OrderBy(f => f.CapturedUtc))
        {
            var codes = f.Sets.Where(s => s.Read).SelectMany(s => s.Codes).Distinct(StringComparer.Ordinal).ToArray();
            var before = previous?.Sets.Where(s => s.Read).SelectMany(s => s.Codes).Distinct(StringComparer.Ordinal).ToArray() ?? [];
            string detail = codes.Length == 0 ? "Keine Codes gespeichert." : string.Join(", ", codes.Select(c => $"{c} ({DtcUrgency.For(c).Label})"));
            var gone = before.Except(codes).ToArray();
            var added = previous is null ? [] : codes.Except(before).ToArray();
            if (added.Length > 0) detail += " · neu: " + string.Join(", ", added);
            if (gone.Length > 0) detail += " · nicht mehr gespeichert: " + string.Join(", ", gone);
            list.Add(new(f.CapturedUtc, "Fehlerspeicher", codes.Length == 0 ? "Fehlerspeicher gelesen: leer" : $"Fehlerspeicher gelesen: {codes.Length} Code(s)", detail,
                codes.Length == 0 ? FindingLevel.Normal : codes.Any(c => DtcUrgency.For(c).Level is UrgencyLevel.Stop or UrgencyLevel.Soon) ? FindingLevel.Abnormal : FindingLevel.Notice));
            previous = f;
        }
        foreach (var b in battery)
        {
            var parts = new List<string> { $"Ruhespannung {N(b.Rest, "0.00")} V" };
            if (b.CrankMin is { } c) parts.Add($"beim Anlassen {N(c, "0.00")} V");
            if (b.Charge is { } ch) parts.Add($"Laden {N(ch, "0.00")} V");
            list.Add(new(b.CapturedUtc, "Batterie", "Batterie- und Starttest", string.Join(" · ", parts),
                b.Rest < 12.4 || b.CrankMin is < 10.0 ? FindingLevel.Notice : FindingLevel.Normal));
        }
        list.AddRange(own);
        return list.OrderByDescending(e => e.When).Take(MaxEvents).ToArray();
    }

    public static string DateText(DateTimeOffset t) => t.ToLocalTime().ToString("dd.MM.yyyy HH:mm", De);
}
