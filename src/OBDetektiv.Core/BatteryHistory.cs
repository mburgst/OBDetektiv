using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Battery and start tests over weeks: only the measured voltages of real tests are kept locally,
// so a slowly weakening battery shows up before it fails on a cold morning.
public sealed record BatteryRecord(DateTimeOffset CapturedUtc, double Rest, double? CrankMin, double? Charge, double? AmbientC);

public static class BatteryHistory
{
    public const string Schema = "autodiag.battery-history.v1";
    public const int MaxRecords = 500, MaxBytes = 256 * 1024;
    private sealed record Envelope(string Schema, BatteryRecord[] Records);
    private static readonly JsonSerializerOptions Options = new(ReportJson.Options) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string V(double v) => v.ToString("0.00", De) + " V";
    private static string D(DateTimeOffset t) => t.ToLocalTime().ToString("dd.MM.yyyy", De);

    public static string PathFor(string? profileId)
    {
        if (profileId is null) return DefaultPath;
        if (!Guid.TryParseExact(profileId, "N", out var id)) throw new InvalidDataException("Ungültige Profil-ID.");
        return AppPaths.Combine("history", $"battery-history-{id:N}.json");
    }

    public static string DefaultPath => AppPaths.Combine("history", "battery-history.json");

    public static BatteryRecord? FromResult(ElmBatteryResult r, DateTimeOffset capturedUtc, double? ambientC)
    {
        if (r.Source != ElmBatteryTest.Source || ElmBatteryTest.Measure(r.Points) is not { } m || double.IsNaN(m.Rest)) return null;
        return new(capturedUtc, Math.Round(m.Rest, 2), m.Cranked ? Math.Round(m.Min, 2) : null, m.Charge is { } c ? Math.Round(c, 2) : null, ambientC);
    }

    public static IReadOnlyList<BatteryRecord> Parse(string json)
    {
        try
        {
            var e = JsonSerializer.Deserialize<Envelope>(json, Options) ?? throw new InvalidDataException("Leere Datei.");
            if (e.Schema != Schema || e.Records is null || e.Records.Length > MaxRecords ||
                e.Records.Any(x => x is null || x.Rest is < 5 or > 20 || x.CrankMin is < 3 or > 20 || x.Charge is < 5 or > 20 || x.AmbientC is < -50 or > 60))
                throw new InvalidDataException("Kein gültiger Batterie-Verlauf.");
            return e.Records.OrderBy(x => x.CapturedUtc).ToArray();
        }
        catch (JsonException ex) { throw new InvalidDataException("Kein gültiger Batterie-Verlauf.", ex); }
    }

    public static IReadOnlyList<BatteryRecord> Load(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) return [];
        if (info.Length > MaxBytes) throw new InvalidDataException("Batterie-Verlauf zu groß.");
        return Parse(File.ReadAllText(path));
    }

    // Appends one record; the oldest drop out beyond MaxRecords. Written to a temporary file first.
    public static IReadOnlyList<BatteryRecord> Append(string path, BatteryRecord record)
    {
        var list = Load(path).Append(record).OrderBy(x => x.CapturedUtc).TakeLast(MaxRecords).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new Envelope(Schema, list), Options), new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
        return list;
    }

    // Invented series for the "try without car" button and the checks: a battery weakening over autumn.
    public static IReadOnlyList<BatteryRecord> Example()
    {
        var t = new DateTimeOffset(2026, 9, 1, 7, 30, 0, TimeSpan.Zero);
        (double rest, double crank, double charge, double amb)[] v = [(12.62, 10.55, 14.2, 16), (12.55, 10.41, 14.1, 12), (12.41, 10.22, 14.2, 9), (12.18, 9.98, 14.0, 7), (12.12, 9.81, 14.1, 6)];
        return v.Select((x, i) => new BatteryRecord(t.AddDays(21 * i), x.rest, x.crank, x.charge, x.amb)).ToArray();
    }

    public static IReadOnlyList<LiveFinding> Analyze(IReadOnlyList<BatteryRecord> records)
    {
        var r = records.OrderBy(x => x.CapturedUtc).ToArray();
        if (r.Length < 2)
            return [new("Batterie-Verlauf", FindingLevel.NotAssessable, $"{r.Length} Test(s) gespeichert.", "Ab zwei Tests wird verglichen.", "Den Starttest alle paar Wochen wiederholen, besonders vor dem Winter.")];
        var list = new List<LiveFinding> { new("Batterie-Verlauf", FindingLevel.Normal, $"{r.Length} Tests vom {D(r[0].CapturedUtc)} bis {D(r[^1].CapturedUtc)}.", "—", "—") };

        var crank = r.Where(x => x.CrankMin is not null).ToArray();
        if (crank.Length >= 2)
        {
            var first = crank.Take(Math.Min(3, crank.Length - 1)).Average(x => x.CrankMin!.Value);
            double last = crank[^1].CrankMin!.Value, drop = first - last;
            string series = string.Join(" → ", crank.TakeLast(6).Select(x => V(x.CrankMin!.Value)));
            bool coldLast = crank[^1].AmbientC is < 5 && crank.Take(crank.Length - 1).All(x => x.AmbientC is null or >= 5);
            list.Add(drop >= 0.5 && last < 10.2
                ? new("Startspannung im Verlauf", FindingLevel.Notice, $"Tiefster Wert beim Anlassen: {series}.",
                    coldLast ? "Die Spannung beim Start sinkt; der letzte Test war allerdings bei Kälte, das allein senkt den Wert." : "Die Spannung beim Start sinkt über die Tests. Typisch für eine alternde Batterie.",
                    "Batterie in der Werkstatt testen lassen, bevor es richtig kalt wird. Polklemmen prüfen.")
                : new("Startspannung im Verlauf", FindingLevel.Normal, $"Tiefster Wert beim Anlassen: {series}.", "Keine deutliche Verschlechterung.", "—"));
        }
        var rest = r.Select(x => x.Rest).ToArray();
        int low = r.Count(x => x.Rest < 12.2);
        list.Add(low >= 2 && r[^1].Rest < 12.2
            ? new("Ladezustand im Verlauf", FindingLevel.Notice, $"{low} von {r.Length} Tests mit weniger als 12,2 V vor dem Start, zuletzt {V(r[^1].Rest)}.",
                "Die Batterie ist wiederholt nicht voll geladen. Ursache können viele Kurzstrecken, ein Ruhestromverbraucher oder eine schwache Batterie sein.",
                "Batterie laden und nach einigen Tagen Standzeit erneut testen; bei Bedarf Ruhestrom messen lassen.")
            : new("Ladezustand im Verlauf", FindingLevel.Normal, $"Vor dem Start {V(rest.Min())} bis {V(rest.Max())}.", "—", "—"));
        var charge = r.Where(x => x.Charge is not null).Select(x => x.Charge!.Value).ToArray();
        if (charge.Length >= 2)
            list.Add(charge.Count(c => c < 13.2) >= 2
                ? new("Ladespannung im Verlauf", FindingLevel.Notice, $"Mehrfach unter 13,2 V: {string.Join(", ", charge.Where(c => c < 13.2).Select(V))}.", "Die Lichtmaschine lädt wiederholt wenig. Energiemanagement kann das kurzzeitig erklären.", "Ladespannung im Leerlauf über einige Minuten messen (Live-Daten).")
                : new("Ladespannung im Verlauf", FindingLevel.Normal, $"{V(charge.Min())} bis {V(charge.Max())}.", "—", "—"));
        return list;
    }
}
