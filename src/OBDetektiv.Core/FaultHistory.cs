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

public enum FaultTrend { New, Persisting, Recurring, Escalated, Gone, Once, Unknown }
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
        "Ein fehlender Code in den verglichenen Listen belegt weder eine Löschung noch eine erfolgreiche Reparatur.",
        "Nur Motorsteuergerät über Standard-OBD. Andere Steuergeräte sind nicht enthalten."
    ];
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly Regex CodePattern = new(@"\A[PCBU][0-3][0-9A-F]{3}\z", RegexOptions.CultureInvariant);
    internal static bool ValidCode(string? code) => code is not null and not "P0000" && CodePattern.IsMatch(code);

    public static FaultReading? FromElm(ElmFaultResult fault, bool simulated)
    {
        if (fault.Report is null || fault.CapturedUtc is not { } at) return null;
        var sets = new List<FaultSet> { new("confirmed", true, Clean(fault.Report.Codes)) };
        foreach (var m in fault.Additional ?? [])
            if (m.Kind is "pending" or "permanent") sets.Add(new(m.Kind, m.Report is not null, m.Report is { } r ? Clean(r.Codes) : []));
        return new(at, simulated || fault.Report.Source == "simulation" ||
            fault.Additional?.Any(m => m.Report?.Source == "simulation") == true, sets);
    }

    private static string[] Clean(IEnumerable<string> codes) =>
        codes.Select(c => c.Trim().ToUpperInvariant()).Where(ValidCode).Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToArray();

    private static string KindText(string kind) => kind switch { "confirmed" => "bestätigt", "pending" => "anstehend", "permanent" => "permanent", _ => kind };

    internal static string MarkText(string? mark)
    {
        if (mark == null) return "?";
        if (mark.Length == 0) return "–";
        return mark switch { "confirmed" => "B", "pending" => "A", "permanent" => "P", _ => mark };
    }

    public static FaultHistoryResult Analyze(IReadOnlyList<FaultReading> input)
    {
        var readings = input.OrderBy(r => r.CapturedUtc).TakeLast(MaxReadings).ToArray();
        bool simulated = readings.Any(r => r.Simulated);
        var codes = new List<FaultCodeHistory>();
        var findings = new List<LiveFinding>();
        if (readings.Length == 0)
            return new(0, false, [], [new("Fehlercode-Verlauf", FindingLevel.NotAssessable, "Noch keine Fehlerspeicher-Lesung im Verlauf.", "—", "Fehlerspeicher mit dem GD101 lesen; jede echte Lesung wird lokal abgelegt.")], Limits);

        if (simulated && readings.Any(r => !r.Simulated))
            throw new InvalidDataException("Simulationen und Fahrzeuglesungen getrennt auswerten.");
        var observations = FaultObservation.Index(readings);
        var allCodes = observations.SelectMany(r => r.Codes).Distinct(StringComparer.Ordinal);
        foreach (var code in allCodes)
        {
            // Per reading: null = list not read, "" = read and absent, otherwise the strongest kind present.
            var marks = observations.Select(r => r.Mark(code)).ToArray();
            int seen = marks.Count(m => m is { Length: > 0 });
            int firstIdx = Array.FindIndex(marks, m => m is { Length: > 0 }), lastIdx = Array.FindLastIndex(marks, m => m is { Length: > 0 });
            string? now = marks[^1];
            bool inLast = now is { Length: > 0 };
            bool gapBefore = inLast && Enumerable.Range(firstIdx, lastIdx - firstIdx).Any(i => marks[i] == "");
            bool escalated = (observations[^1].ListsFor(code) & FaultLists.Confirmed) != 0 &&
                marks[firstIdx] == "pending" && observations[firstIdx].Covers(FaultLists.Confirmed);
            var info = DtcCatalog.Describe(code);
            FaultTrend trend; FindingLevel level; string text;
            if (readings.Length == 1)
            {
                trend = FaultTrend.Once; level = now is "pending" ? FindingLevel.Notice : FindingLevel.Abnormal;
                text = $"Erste Lesung im Verlauf ({KindText(now!)}). Ein Verlauf entsteht ab der zweiten Lesung.";
            }
            else if (now is null)
            {
                trend = FaultTrend.Unknown; level = FindingLevel.NotAssessable;
                text = $"Zuletzt fehlen vergleichbare Fehlercodelisten. Zuvor {seen}× erfasst, zuletzt am {Date(readings[lastIdx].CapturedUtc)}.";
            }
            else if (!inLast)
            {
                trend = FaultTrend.Gone; level = FindingLevel.Normal;
                text = $"In den verglichenen Listen nicht mehr enthalten (vorher {seen}×, zuletzt am {Date(readings[lastIdx].CapturedUtc)}).";
            }
            else if (escalated)
            {
                trend = FaultTrend.Escalated; level = FindingLevel.Abnormal;
                text = "Zuerst nur anstehend, jetzt auch in der Liste der bestätigten Codes.";
            }
            else if (gapBefore)
            {
                trend = FaultTrend.Recurring; level = FindingLevel.Abnormal;
                text = $"Wieder {KindText(now)} erfasst. Dazwischen fehlte der Code in den verglichenen Listen.";
            }
            else if (seen >= 2)
            {
                trend = FaultTrend.Persisting; level = now is "pending" ? FindingLevel.Notice : FindingLevel.Abnormal;
                text = $"In {seen} von {readings.Length} Lesungen erfasst, erstmals am {Date(readings[firstIdx].CapturedUtc)}.";
            }
            else if (marks[^2] is null)
            {
                trend = FaultTrend.Once; level = now is "pending" ? FindingLevel.Notice : FindingLevel.Abnormal;
                text = $"Erstmals {KindText(now)} erfasst. Für die vorige Lesung fehlt der Vergleich.";
            }
            else
            {
                trend = FaultTrend.New; level = now is "pending" ? FindingLevel.Notice : FindingLevel.Abnormal;
                text = $"Neu seit der letzten Lesung ({KindText(now!)}).";
            }
            codes.Add(new(code, info.Title, trend, seen, readings.Length, readings[firstIdx].CapturedUtc, readings[lastIdx].CapturedUtc,
                marks.Select(MarkText).ToArray(), text, level));
        }

        var ordered = codes.OrderBy(c => c.Trend switch { FaultTrend.Recurring => 0, FaultTrend.Escalated => 1, FaultTrend.New => 2, FaultTrend.Persisting => 3, FaultTrend.Once => 4, _ => 5 }).ThenBy(c => c.Code, StringComparer.Ordinal).ToArray();
        foreach (var c in ordered.Where(c => c.Trend != FaultTrend.Once))
            findings.Add(new($"Verlauf {c.Code}", c.Level, $"{c.Code} {c.Title}: {c.Text}",
                c.Trend switch
                {
                    FaultTrend.Recurring => "Die Ursache und die Bedingungen des erneuten Auftretens sind offen.",
                    FaultTrend.Escalated => "Der Listenwechsel allein belegt keinen aktuellen Bauteilfehler.",
                    FaultTrend.Gone => "Das Ausbleiben des Codes belegt keine Reparatur.",
                    FaultTrend.Unknown => "Ob der Code noch gespeichert ist, bleibt offen.",
                    _ => "—"
                },
                c.Trend switch
                {
                    FaultTrend.Unknown => "Beim nächsten Termin die fehlenden Listen abgleichen.",
                    FaultTrend.Gone => "Bei der nächsten Lesung prüfen, ob er wegbleibt.",
                    _ => DtcGuide.CheckText(c.Code) is { Length: > 0 } g ? g : "Fehler eingrenzen lassen."
                }));
        if (readings.Length >= 2 && codes.Count == 0)
            findings.Add(observations.All(r => r.Read != FaultLists.None) && readings.All(r => r.Sets.All(s => s.Read))
                ? new("Fehlercode-Verlauf", FindingLevel.Normal, $"In den gelesenen Listen von {readings.Length} Lesungen kein Code.", "—", "—")
                : new("Fehlercode-Verlauf", FindingLevel.NotAssessable, "Kein Code erfasst. Fehlercodelisten fehlen.", "—", "Lesungen auf Vollständigkeit prüfen."));
        if (readings.Length == 1)
            findings.Add(new("Fehlercode-Verlauf", FindingLevel.NotAssessable, "Erst eine Lesung im Verlauf.", "Neu, wiederkehrend oder verschwunden lässt sich ab der zweiten Lesung sagen.", "Beim nächsten Termin wieder lesen."));
        return new(readings.Length, simulated, ordered, findings, Limits);
    }

    private static string Date(DateTimeOffset t) => t.ToLocalTime().ToString("dd.MM.yyyy", De);

    public static string Legend => "B bestätigt · A anstehend · P permanent · – in den verglichenen Listen nicht enthalten · ? Vergleich unvollständig";

    // One line for a fault card: how this code behaved across the saved readings of the vehicle.
    public static string CardText(FaultHistoryResult? r, string code) =>
        r is { Readings: >= 2 } && r.Codes.FirstOrDefault(c => c.Code == code) is { Trend: not (FaultTrend.Gone or FaultTrend.Once or FaultTrend.Unknown) } h ? "Verlauf: " + h.Text : "";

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
    public const int MaxBytes = 64 * 1024;
    private sealed record Envelope(string Schema, FaultReading Reading);
    private static readonly JsonSerializerOptions Options = new(ReportJson.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };

    public string Directory { get; } = directory;
    public static string Root => AppPaths.Combine("history", "faults");
    public static FaultHistoryStore ForProfile(string root, string? profileId) =>
        profileId is null ? new(root)
        : VehicleHistoryStore.IsProfileFolder(profileId) ? new(Path.Combine(root, profileId)) : throw new ArgumentException("Ungültige Profil-ID.");

    public static string Serialize(FaultReading r) => JsonSerializer.Serialize(new Envelope(Schema, r), Options);
    public static FaultReading Parse(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes) throw new InvalidDataException("Fehlerspeicher-Datei zu groß.");
        return Parse(Encoding.UTF8.GetBytes(json));
    }

    private static FaultReading Parse(byte[] bytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = Options.MaxDepth });
            var e = doc.RootElement.Deserialize<Envelope>(Options);
            if (e?.Schema != Schema) throw new InvalidDataException("Unbekanntes Format für den Fehlercode-Verlauf.");
            var stamp = doc.RootElement.GetProperty("reading").GetProperty("capturedUtc").GetString();
            if (stamp is null || !(stamp.EndsWith('Z') || stamp.Length >= 6 && stamp[^6] is '+' or '-' && stamp[^3] == ':'))
                throw new InvalidDataException("Messzeit mit Zeitzone erforderlich.");
            Validate(e.Reading);
            return e.Reading;
        }
        catch (JsonException ex) { throw new InvalidDataException("Keine gültige Fehlerspeicher-Lesung.", ex); }
    }

    private static void Validate(FaultReading reading)
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        if (reading.CapturedUtc == default || reading.Sets is not { Count: >= 1 and <= 3 })
            throw new InvalidDataException("Keine gültige Fehlerspeicher-Lesung.");
        foreach (var set in reading.Sets)
        {
            if (set?.Codes is null || set.Kind is not ("confirmed" or "pending" or "permanent") || !kinds.Add(set.Kind))
                throw new InvalidDataException("Unbekannte oder doppelte Fehlercodeliste.");
            if (set.Codes.Count > byte.MaxValue || !set.Read && set.Codes.Count > 0 ||
                set.Codes.Any(c => !FaultHistory.ValidCode(c)) || set.Codes.Distinct(StringComparer.Ordinal).Count() != set.Codes.Count)
                throw new InvalidDataException("Inkonsistente Fehlercodes.");
        }
        if (!reading.Sets.Any(s => s.Kind == "confirmed" && s.Read))
            throw new InvalidDataException("Die Mode-03-Lesung fehlt.");
    }

    public string Add(FaultReading r)
    {
        if (r.Simulated) throw new ArgumentException("Simulationen werden nicht im Verlauf gespeichert.");
        Validate(r);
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
            try
            {
                var reading = Parse(OfflineEvidenceFiles.ReadJson(f, MaxBytes));
                if (reading.Simulated) skipped++;
                else list.Add(reading);
            }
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
