using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OBDetektiv.Core;

// One fault-memory list of one reading: confirmed (03), pending (07) or permanent (0A).
public sealed record FaultSet(string Kind, bool Read, IReadOnlyList<string> Codes);
public sealed record FaultReading(DateTimeOffset CapturedUtc, bool Simulated, IReadOnlyList<FaultSet> Sets);

public enum FaultTrend { New, Persisting, Recurring, Escalated, Gone, Once }
public sealed record FaultCodeHistory(string Code, string Title, FaultTrend Trend, int Seen, int Readings, DateTimeOffset FirstSeen, DateTimeOffset LastSeen,
    IReadOnlyList<string> Marks, string Text, FindingLevel Level);
public sealed record FaultHistoryResult(int Readings, bool Simulated, IReadOnlyList<FaultCodeHistory> Codes, IReadOnlyList<LiveFinding> Findings, IReadOnlyList<string> Limits);

// Compares the fault memory across visits: which codes are new, which stay, which came back after
// being gone, which went from pending to confirmed, and which have disappeared. A code only counts
// as absent in a reading where that list was actually read; an unread list is never "no fault".
public static class FaultHistory
{
    public const int MaxReadings = 200;
    public static readonly IReadOnlyList<string> Limits = [
        "Nur echte Lesungen von OBDetektiv werden gespeichert, keine Simulationen.",
        "Verschwunden heißt: gelöscht oder vom Steuergerät nach fehlerfreien Fahrten selbst entfernt. Was davon, sagt der Verlauf nicht; der Zähler „Strecke seit Löschen“ in den Fahrzeugdaten hilft.",
        "Nur Motorsteuergerät über Standard-OBD. Andere Steuergeräte sind nicht enthalten."
    ];
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly Regex CodePattern = new("^[PCBU][0-3][0-9A-F]{3}$", RegexOptions.CultureInvariant);

    public static FaultReading? FromElm(ElmFaultResult fault, bool simulated)
    {
        if (fault.Report is null || fault.CapturedUtc is not { } at) return null;
        var sets = new List<FaultSet> { new("confirmed", true, Clean(fault.Report.Codes)) };
        foreach (var m in fault.Additional ?? [])
            if (m.Kind is "pending" or "permanent") sets.Add(new(m.Kind, m.Report is not null, m.Report is { } r ? Clean(r.Codes) : []));
        return new(at, simulated, sets);
    }

    private static string[] Clean(IEnumerable<string> codes) =>
        codes.Select(c => c.Trim().ToUpperInvariant()).Where(c => CodePattern.IsMatch(c)).Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToArray();

    private static string KindText(string kind) => kind switch { "confirmed" => "bestätigt", "pending" => "anstehend", "permanent" => "permanent", _ => kind };

    public static FaultHistoryResult Analyze(IReadOnlyList<FaultReading> input)
    {
        var readings = input.OrderBy(r => r.CapturedUtc).TakeLast(MaxReadings).ToArray();
        bool simulated = readings.Any(r => r.Simulated);
        var codes = new List<FaultCodeHistory>();
        var findings = new List<LiveFinding>();
        if (readings.Length == 0)
            return new(0, false, [], [new("Fehlercode-Verlauf", FindingLevel.NotAssessable, "Noch keine Fehlerspeicher-Lesung im Verlauf.", "—", "Fehlerspeicher mit dem GD101 lesen; jede echte Lesung wird lokal abgelegt.")], Limits);

        var last = readings[^1];
        var allCodes = readings.SelectMany(r => r.Sets.SelectMany(s => s.Codes)).Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal);
        foreach (var code in allCodes)
        {
            // Per reading: null = list not read, "" = read and absent, otherwise the strongest kind present.
            var marks = readings.Select(r => State(r, code)).ToArray();
            int seen = marks.Count(m => m is { Length: > 0 });
            int firstIdx = Array.FindIndex(marks, m => m is { Length: > 0 }), lastIdx = Array.FindLastIndex(marks, m => m is { Length: > 0 });
            string? now = marks[^1];
            bool inLast = now is { Length: > 0 };
            bool gapBefore = inLast && Enumerable.Range(firstIdx, lastIdx - firstIdx).Any(i => marks[i] == "");
            bool escalated = inLast && now is "confirmed" or "permanent" && marks.Take(marks.Length - 1).Any(m => m == "pending");
            var info = DtcCatalog.Describe(code);
            FaultTrend trend; FindingLevel level; string text;
            if (readings.Length == 1)
            {
                trend = FaultTrend.Once; level = now is "pending" ? FindingLevel.Notice : FindingLevel.Abnormal;
                text = $"Erste Lesung im Verlauf ({KindText(now!)}). Ein Verlauf entsteht ab der zweiten Lesung.";
            }
            else if (!inLast)
            {
                trend = FaultTrend.Gone; level = FindingLevel.Normal;
                text = now is null ? $"Zuletzt nicht lesbar; vorher {seen}× gespeichert." : $"Nicht mehr gespeichert (vorher {seen}×, zuletzt am {Date(readings[lastIdx].CapturedUtc)}). Gelöscht oder vom Steuergerät nach fehlerfreien Fahrten selbst entfernt.";
                if (now is null) level = FindingLevel.NotAssessable;
            }
            else if (escalated)
            {
                trend = FaultTrend.Escalated; level = FindingLevel.Abnormal;
                text = "Erst anstehend, jetzt bestätigt: Der Fehler ist wiederholt aufgetreten und hat sich verfestigt.";
            }
            else if (gapBefore)
            {
                trend = FaultTrend.Recurring; level = FindingLevel.Abnormal;
                text = $"Wiedergekommen: war zwischendurch weg (gelöscht oder selbst entfernt) und ist jetzt wieder {KindText(now!)} gespeichert. Die Ursache ist nicht behoben.";
            }
            else if (seen >= 2)
            {
                trend = FaultTrend.Persisting; level = now is "pending" ? FindingLevel.Notice : FindingLevel.Abnormal;
                text = $"Bleibt: in {seen} von {readings.Length} Lesungen gespeichert, seit {Date(readings[firstIdx].CapturedUtc)}.";
            }
            else
            {
                trend = FaultTrend.New; level = now is "pending" ? FindingLevel.Notice : FindingLevel.Abnormal;
                text = $"Neu seit der letzten Lesung ({KindText(now!)}).";
            }
            codes.Add(new(code, info.Title, trend, seen, readings.Length, readings[firstIdx].CapturedUtc, readings[lastIdx].CapturedUtc,
                marks.Select(m => m switch { null => "?", "" => "–", "confirmed" => "B", "pending" => "A", "permanent" => "P", _ => m }).ToArray(), text, level));
        }

        var ordered = codes.OrderBy(c => c.Trend switch { FaultTrend.Recurring => 0, FaultTrend.Escalated => 1, FaultTrend.New => 2, FaultTrend.Persisting => 3, FaultTrend.Once => 4, _ => 5 }).ThenBy(c => c.Code, StringComparer.Ordinal).ToArray();
        foreach (var c in ordered.Where(c => c.Trend != FaultTrend.Once))
            findings.Add(new($"Verlauf {c.Code}", c.Level, $"{c.Code} {c.Title}: {c.Text}",
                c.Trend switch
                {
                    FaultTrend.Recurring => "Löschen hat nicht geholfen; der Fehler tritt unter denselben Bedingungen wieder auf.",
                    FaultTrend.Escalated => "Das Steuergerät hat den Fehler in mehreren Fahrzyklen gesehen.",
                    FaultTrend.Gone => "Kein Hinweis auf eine aktive Störung zu diesem Code.",
                    _ => "—"
                },
                c.Trend == FaultTrend.Gone ? "Bei der nächsten Lesung prüfen, ob er wegbleibt." : (DtcGuide.CheckText(c.Code) is { Length: > 0 } g ? g : "Fehler eingrenzen lassen.")));
        if (readings.Length >= 2 && codes.Count == 0)
            findings.Add(new("Fehlercode-Verlauf", FindingLevel.Normal, $"In {readings.Length} Lesungen kein Code gespeichert.", "—", "—"));
        if (readings.Length == 1)
            findings.Add(new("Fehlercode-Verlauf", FindingLevel.NotAssessable, "Erst eine Lesung im Verlauf.", "Neu, wiederkehrend oder verschwunden lässt sich ab der zweiten Lesung sagen.", "Beim nächsten Termin wieder lesen."));
        return new(readings.Length, simulated, ordered, findings, Limits);
    }

    private static string? State(FaultReading r, string code)
    {
        bool anyRead = false; string? best = null;
        foreach (var s in r.Sets)
        {
            if (!s.Read) continue;
            anyRead = true;
            if (!s.Codes.Contains(code)) continue;
            int Rank(string? k) => k switch { "permanent" => 3, "confirmed" => 2, "pending" => 1, _ => 0 };
            if (Rank(s.Kind) > Rank(best)) best = s.Kind;
        }
        // Absent only counts if the confirmed list (the main one) was read.
        if (best != null) return best;
        return anyRead && r.Sets.Any(s => s.Kind == "confirmed" && s.Read) ? "" : null;
    }

    private static string Date(DateTimeOffset t) => t.ToLocalTime().ToString("dd.MM.yyyy", De);

    public static string Legend => "B bestätigt · A anstehend · P permanent · – nicht gespeichert · ? nicht lesbar";

    // One line for a fault card: how this code behaved across the saved readings of the vehicle.
    public static string CardText(FaultHistoryResult? r, string code) =>
        r is { Readings: >= 2 } && r.Codes.FirstOrDefault(c => c.Code == code) is { Trend: not (FaultTrend.Gone or FaultTrend.Once) } h ? "Verlauf: " + h.Text : "";

    public static string SectionHtml(FaultHistoryResult r)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var h = new StringBuilder("<section><h2>Fehlercode-Verlauf</h2>");
        h.Append("<p>").Append(E($"{r.Readings} Lesung(en). {Legend}.")).Append("</p>");
        if (r.Codes.Count > 0)
        {
            h.Append("<table><tr><th>Code</th><th>Verlauf</th><th>Einordnung</th></tr>");
            foreach (var c in r.Codes)
                h.Append("<tr><td>").Append(E(c.Code + " " + c.Title)).Append("</td><td>").Append(E(string.Join(" ", c.Marks))).Append("</td><td>").Append(E(c.Text)).Append("</td></tr>");
            h.Append("</table>");
        }
        h.Append("</section>");
        return h.ToString();
    }
}

// Local store of real fault-memory readings under %LocalAppData%\OBDetektiv\history\faults (per profile).
public sealed class FaultHistoryStore(string directory)
{
    public const string Schema = "obdetektiv.fault-history.v1";
    private sealed record Envelope(string Schema, FaultReading Reading);
    private static readonly JsonSerializerOptions Options = new(ReportJson.Options) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public string Directory { get; } = directory;
    public static string Root => AppPaths.Combine("history", "faults");
    public static FaultHistoryStore ForProfile(string root, string? profileId) =>
        profileId is null ? new(root)
        : VehicleHistoryStore.IsProfileFolder(profileId) ? new(Path.Combine(root, profileId)) : throw new ArgumentException("Ungültige Profil-ID.");

    public static string Serialize(FaultReading r) => JsonSerializer.Serialize(new Envelope(Schema, r), Options);
    public static FaultReading Parse(string json)
    {
        Envelope? e;
        try { e = JsonSerializer.Deserialize<Envelope>(json, Options); }
        catch (JsonException ex) { throw new InvalidDataException("Keine gültige Fehlerspeicher-Lesung.", ex); }
        if (e is null || e.Schema != Schema || e.Reading?.Sets is null || e.Reading.Sets.Any(s => s?.Codes is null || s.Kind is not ("confirmed" or "pending" or "permanent")))
            throw new InvalidDataException("Keine gültige Fehlerspeicher-Lesung.");
        return e.Reading;
    }

    public string Add(FaultReading r)
    {
        if (r.Simulated) throw new ArgumentException("Simulationen werden nicht im Verlauf gespeichert.");
        System.IO.Directory.CreateDirectory(Directory);
        var t = r.CapturedUtc.UtcDateTime;
        for (int n = 0; ; n++)
        {
            string path = Path.Combine(Directory, $"{t:yyyyMMdd-HHmmss}{(n > 0 ? "-" + n.ToString(CultureInfo.InvariantCulture) : "")}.json");
            try
            {
                using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                f.Write(new UTF8Encoding(false).GetBytes(Serialize(r)));
                return path;
            }
            catch (IOException) when (File.Exists(path) && n < 50) { }
        }
    }

    public int Count => System.IO.Directory.Exists(Directory) ? System.IO.Directory.EnumerateFiles(Directory, "*.json").Count() : 0;

    public (IReadOnlyList<FaultReading> Readings, int Skipped) LoadAll()
    {
        if (!System.IO.Directory.Exists(Directory)) return ([], 0);
        var files = System.IO.Directory.EnumerateFiles(Directory, "*.json").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Take(FaultHistory.MaxReadings).ToArray();
        var list = new List<FaultReading>(); int skipped = 0;
        foreach (var f in files)
        {
            try { list.Add(Parse(File.ReadAllText(f))); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { skipped++; }
        }
        list.Reverse();
        return (list, skipped);
    }
}

// Invented series to try the display without a car. Never stored.
public static class FaultHistoryLab
{
    public static IReadOnlyList<FaultReading> Series()
    {
        var t0 = new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero);
        FaultReading R(int days, string[] confirmed, string[] pending, string[]? permanent = null) =>
            new(t0.AddDays(days), true, [new("confirmed", true, confirmed), new("pending", true, pending), new("permanent", permanent is not null, permanent ?? [])]);
        return [
            R(0, ["P0128"], ["P0171"], []),
            R(30, [], [], []),                       // cleared
            R(60, ["P0128", "P0171"], [], ["P0128"]), // P0128 back, P0171 pending -> confirmed
            R(90, ["P0128", "P0171", "P0401"], [], null)
        ];
    }
}
