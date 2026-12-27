using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// One maintenance item: what, how often (km and/or months) and when it was last done.
public sealed record ServiceItem(string Name, int? IntervalKm, int? IntervalMonths, DateOnly? LastDate, int? LastKm);
public enum ServiceState { Overdue, Soon, Ok, Unknown }
public sealed record ServiceDue(ServiceItem Item, ServiceState State, string Text, int? KmLeft, int? DaysLeft);

// Local maintenance reminders per vehicle. The intervals are the person's own entries from the
// service book; OBDetektiv ships only neutral examples and never claims a manufacturer interval.
// The current mileage comes from the last real reading (PID A6, if the car reports it) or is typed in.
public static class ServicePlan
{
    public const string Schema = "obdetektiv.service-plan.v1";
    public const int SoonKm = 1500, SoonDays = 30, MaxItems = 30;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private sealed record Envelope(string Schema, IReadOnlyList<ServiceItem> Items);
    private static readonly JsonSerializerOptions Options = new(ReportJson.Options) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    // Neutral starting points; every value is meant to be replaced with the one from the service book.
    public static IReadOnlyList<ServiceItem> Examples =>
    [
        new("Ölwechsel mit Filter", 15000, 12, null, null),
        new("Hauptuntersuchung (HU/AU)", null, 24, null, null),
        new("Bremsflüssigkeit", null, 24, null, null),
        new("Luftfilter", 30000, 24, null, null),
        new("Zahnriemen / Steuerkette prüfen", null, null, null, null)
    ];

    public static IReadOnlyList<ServiceDue> Evaluate(IReadOnlyList<ServiceItem> items, int? currentKm, DateOnly today) =>
        items.Select(i => Due(i, currentKm, today)).OrderBy(d => d.State).ThenBy(d => d.DaysLeft ?? int.MaxValue).ThenBy(d => d.KmLeft ?? int.MaxValue).ToArray();

    public static ServiceDue Due(ServiceItem i, int? currentKm, DateOnly today)
    {
        int? kmLeft = i.IntervalKm is { } ik && i.LastKm is { } lk && currentKm is { } ck ? lk + ik - ck : null;
        int? daysLeft = i.IntervalMonths is { } im && i.LastDate is { } ld ? ld.AddMonths(im).DayNumber - today.DayNumber : null;
        if (i.IntervalKm is null && i.IntervalMonths is null)
            return new(i, ServiceState.Unknown, "Kein Intervall eingetragen. Wert aus dem Serviceheft übernehmen.", null, null);
        if (i.LastDate is null && i.LastKm is null)
            return new(i, ServiceState.Unknown, "Noch nicht erfasst, wann es zuletzt gemacht wurde.", null, null);
        bool overdue = kmLeft is < 0 || daysLeft is < 0;
        bool soon = !overdue && (kmLeft is <= SoonKm || daysLeft is <= SoonDays);
        var parts = new List<string>();
        if (kmLeft is { } k) parts.Add(k < 0 ? $"{Km(-k)} überfällig" : $"noch {Km(k)}");
        if (daysLeft is { } d) parts.Add(d < 0 ? $"seit {Days(-d)} überfällig" : $"fällig am {today.AddDays(d).ToString("dd.MM.yyyy", De)} (in {Days(d)})");
        if (i.IntervalKm is not null && currentKm is null) parts.Add("Kilometerstand fehlt");
        var state = overdue ? ServiceState.Overdue : soon ? ServiceState.Soon : parts.Count == 0 || kmLeft is null && daysLeft is null ? ServiceState.Unknown : ServiceState.Ok;
        return new(i, state, string.Join(", ", parts) + ".", kmLeft, daysLeft);
    }

    // Marks an item as done today at the given mileage.
    public static IReadOnlyList<ServiceItem> MarkDone(IReadOnlyList<ServiceItem> items, int index, DateOnly today, int? km)
    {
        if (index < 0 || index >= items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        return items.Select((x, n) => n == index ? x with { LastDate = today, LastKm = km ?? x.LastKm } : x).ToArray();
    }

    public static string Label(ServiceState s) => s switch { ServiceState.Overdue => "überfällig", ServiceState.Soon => "bald fällig", ServiceState.Ok => "in Ordnung", _ => "offen" };

    private static string Km(int km) => km.ToString("#,0", De) + " km";
    private static string Days(int d) => d >= 60 ? $"{d / 30} Monaten" : d == 1 ? "1 Tag" : $"{d} Tagen";

    public static string Serialize(IReadOnlyList<ServiceItem> items) => JsonSerializer.Serialize(new Envelope(Schema, Validate(items)), Options);
    public static IReadOnlyList<ServiceItem> Parse(string json)
    {
        Envelope? e;
        try { e = JsonSerializer.Deserialize<Envelope>(json, Options); }
        catch (JsonException ex) { throw new InvalidDataException("Kein gültiger Wartungsplan.", ex); }
        if (e is null || e.Schema != Schema || e.Items is null) throw new InvalidDataException("Kein gültiger Wartungsplan.");
        return Validate(e.Items);
    }

    public static IReadOnlyList<ServiceItem> Validate(IReadOnlyList<ServiceItem> items)
    {
        if (items.Count > MaxItems) throw new InvalidDataException($"Höchstens {MaxItems} Einträge.");
        foreach (var i in items)
        {
            if (i is null || string.IsNullOrWhiteSpace(i.Name) || i.Name.Length > 80) throw new InvalidDataException("Jeder Eintrag braucht einen Namen (höchstens 80 Zeichen).");
            if (i.IntervalKm is < 100 or > 500000 || i.IntervalMonths is < 1 or > 240 || i.LastKm is < 0 or > 2000000)
                throw new InvalidDataException($"{i.Name}: Intervall oder Kilometerstand außerhalb des sinnvollen Bereichs.");
            if (i.LastDate is { } last && i.IntervalMonths is { } months && last > DateOnly.MaxValue.AddMonths(-months))
                throw new InvalidDataException("Der nächste Wartungstermin liegt außerhalb des darstellbaren Datumsbereichs.");
        }
        return items;
    }

    public static string PathFor(string? profileId) => profileId is null ? AppPaths.Combine("history", "service-plan.json")
        : VehicleHistoryStore.IsProfileFolder(profileId) ? AppPaths.Combine("history", "service", profileId + ".json") : throw new ArgumentException("Ungültige Profil-ID.");

    public static IReadOnlyList<ServiceItem> Load(string path) => File.Exists(path) ? Parse(File.ReadAllText(path)) : Examples;

    public static void Save(string path, IReadOnlyList<ServiceItem> items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(items), new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }
}
