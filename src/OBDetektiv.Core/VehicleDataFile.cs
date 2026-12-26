using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Private save/load of a standard-data snapshot and a before/after comparison (e.g. around a repair).
public static class VehicleDataFile
{
    public const string Schema = "autodiag.vehicle-data.v1";
    public const int MaxBytes = 512 * 1024;
    private sealed record Envelope(string Schema, VehicleDataSnapshot Data);
    private static readonly JsonSerializerOptions Options = new(ReportJson.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 10
    };

    public static string Serialize(VehicleDataSnapshot d) => JsonSerializer.Serialize(new Envelope(Schema, d), Options);

    public static void SaveNew(string path, VehicleDataSnapshot d)
    {
        if (!Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("JSON-Dateiendung erforderlich.");
        File.WriteAllText(path, Serialize(d), new UTF8Encoding(false));
    }

    public static VehicleDataSnapshot Load(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > MaxBytes) throw new InvalidDataException("Datei fehlt oder ist zu groß.");
        return Parse(File.ReadAllText(path));
    }

    public static VehicleDataSnapshot Parse(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes) throw new InvalidDataException("Fahrzeugdaten-Datei zu groß.");
        try
        {
            var e = JsonSerializer.Deserialize<Envelope>(json, Options) ?? throw new InvalidDataException("Leere Datei.");
            var data = e.Data;
            if (e.Schema != Schema || data.Source is not (ElmVehicleData.Source or ElmVehicleData.SimulationSource) ||
                data.Values.Count > 300 || data.Tests.Count > 400 || data.FreezeFrame.Count > 300 ||
                data.Values.Any(v => v is null) || data.Tests.Any(v => v is null) || data.FreezeFrame.Any(v => v is null) ||
                data.Readiness?.Monitors.Any(v => v is null) == true || data.CalibrationIds.Any(v => v is null) ||
                data.Cvns.Any(v => v is null) || data.NotAnswered.Any(v => v is null))
                throw new InvalidDataException("Keine gültige Fahrzeugdaten-Datei.");
            return data;
        }
        catch (JsonException ex) { throw new InvalidDataException("Keine gültige Fahrzeugdaten-Datei.", ex); }
    }

    public static IReadOnlyList<LiveFinding> Compare(VehicleDataSnapshot before, VehicleDataSnapshot after)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        string N(double v) => v.ToString("0.##", de);
        double? V(VehicleDataSnapshot s, string k) => s.Values.FirstOrDefault(v => v.Key == k)?.Value;
        var list = new List<LiveFinding>();
        if (before.Source != after.Source)
            list.Add(new("Herkunft", FindingLevel.Notice, "Eine der beiden Lesungen ist eine Simulation.", "Der Vergleich sagt dann nichts über das Fahrzeug.", "—"));
        if (!before.CalibrationIds.SequenceEqual(after.CalibrationIds) || !before.Cvns.SequenceEqual(after.Cvns))
            list.Add(new("Software", FindingLevel.Notice, $"Vorher {string.Join(", ", before.CalibrationIds)} / {string.Join(", ", before.Cvns)}, nachher {string.Join(", ", after.CalibrationIds)} / {string.Join(", ", after.Cvns)}.",
                "Softwarestand oder Prüfsumme haben sich geändert, zum Beispiel durch ein Update in der Werkstatt, oder die Lesungen stammen von verschiedenen Fahrzeugen.", "Werkstattrechnung prüfen."));
        if (before.Readiness is { } rb && after.Readiness is { } ra)
        {
            list.Add(rb.MilRequested == ra.MilRequested && rb.ReportedDtcCount == ra.ReportedDtcCount
                ? new("Motorkontrollleuchte", FindingLevel.Normal, $"Unverändert: {(ra.MilRequested ? "an" : "aus")}, {ra.ReportedDtcCount} Code(s).", "—", "—")
                : new("Motorkontrollleuchte", ra.MilRequested ? FindingLevel.Abnormal : FindingLevel.Normal,
                    $"Vorher {(rb.MilRequested ? "an" : "aus")} mit {rb.ReportedDtcCount} Code(s), nachher {(ra.MilRequested ? "an" : "aus")} mit {ra.ReportedDtcCount}.",
                    ra.MilRequested ? "Die Leuchte ist (wieder) an." : "Die Leuchte ist aus.", ra.MilRequested ? "Fehlerspeicher lesen." : "—"));
            int Done(ReadinessObservation r) => r.Monitors.Count(m => m.Supported && m.State == "complete");
            int sup = ra.Monitors.Count(m => m.Supported);
            list.Add(new("Bereitschaft", Done(ra) < sup ? FindingLevel.Notice : FindingLevel.Normal,
                $"Abgeschlossen vorher {Done(rb)} von {rb.Monitors.Count(m => m.Supported)}, nachher {Done(ra)} von {sup}.",
                Done(ra) < sup ? "Nach einer Reparatur mit Löschen laufen die Selbsttests erst nach einigen Fahrten wieder durch." : "Alle Selbsttests abgeschlossen.", "—"));
        }
        if (V(before, "clear-distance") is { } kb && V(after, "clear-distance") is { } ka)
            list.Add(ka < kb
                ? new("Löschen", FindingLevel.Notice, $"Strecke seit dem Löschen vorher {N(kb)} km, nachher {N(ka)} km.", "Zwischen den Lesungen wurde der Fehlerspeicher gelöscht oder die Batterie getrennt.", "—")
                : new("Löschen", FindingLevel.Normal, $"Seit der ersten Lesung {N(ka - kb)} km gefahren, nicht gelöscht.", "—", "—"));
        var pairs = after.Tests.Join(before.Tests, t => (t.Mid, t.Tid), t => (t.Mid, t.Tid), (a, b) => (a, b)).ToArray();
        var fixedTests = pairs.Where(p => p.b.Passed == false && p.a.Passed == true).Select(p => p.a.Name).Distinct().ToArray();
        var newFails = pairs.Where(p => p.b.Passed != false && p.a.Passed == false).Select(p => p.a.Name).Distinct().ToArray();
        if (pairs.Length > 0)
            list.Add(newFails.Length > 0
                ? new("Bordprüfungen", FindingLevel.Abnormal, "Neu außerhalb der Grenzen: " + string.Join(", ", newFails) + ".", "Ein Selbsttest hat sich verschlechtert.", "Betroffenen Bereich prüfen lassen.")
                : fixedTests.Length > 0
                    ? new("Bordprüfungen", FindingLevel.Normal, "Wieder innerhalb der Grenzen: " + string.Join(", ", fixedTests) + ".", "Der Selbsttest bestätigt die Reparatur.", "—")
                    : new("Bordprüfungen", FindingLevel.Normal, $"{pairs.Length} vergleichbare Ergebnisse, keine Verschlechterung.", "—", "—"));
        if (before.FreezeFrameDtc != after.FreezeFrameDtc)
            list.Add(new("Freeze Frame", FindingLevel.Notice, $"Vorher {before.FreezeFrameDtc ?? "keiner"}, nachher {after.FreezeFrameDtc ?? "keiner"}.", "Der gespeicherte Auslöser hat sich geändert.", "—"));
        return list;
    }
}
