using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

public sealed record ReferenceDifference(string Metric, string Unit, int Matched, double? ReferenceMean, double? CurrentMean);
public sealed record ReferenceComparisonResult(string Source, string Conditions, string Reason,
    IReadOnlyList<ReferenceDifference> Values)
{
    public string Summary => $"{Source} · eigene Einschätzung, ungeprüft · {Conditions} · Begründung: {Reason}\n" +
        string.Join("\n", Values.Select(v => v.Matched == 0 ? $"{v.Metric} · keine vergleichbaren Werte" :
            $"{v.Metric} · {v.Matched} aktuelle Werte · Referenz {v.ReferenceMean:0.##} → aktuell {v.CurrentMean:0.##} {v.Unit}")) +
        "\nNur gleiche Last-, Drehzahl- und Geschwindigkeitsbereiche. Keine bestätigte Fahrzeugidentität oder Reparatur.";
}

// A deliberately selected personal comparison, never a verified healthy vehicle or an OEM limit.
public sealed record ReferenceDrive(string Schema, string Profile, string Conditions, string Reason, TelemetryRecording Recording)
{
    private const string Format = "autodiag.reference-drive.v1";
    private const int MaxBytes = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new(ReportJson.Options)
    {
        AllowDuplicateProperties = false, RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 12
    };

    private static bool Example(TelemetryRecording r) => r.Source is "simulation" or ElmLive.SimulationSource;
    private static void ValidateProfile(string profile, TelemetryRecording recording)
    {
        if (Example(recording) ? profile != "-" : !Guid.TryParseExact(profile, "N", out var id) || id == Guid.Empty)
            throw new InvalidDataException("Reale Referenzen benötigen eine lokale Profil-ID. Simulation nur ohne Profil (-).");
    }

    private void Validate()
    {
        if (Schema != Format || Recording is null || string.IsNullOrWhiteSpace(Profile) ||
            new[] { Conditions, Reason }.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 240 || s.Any(char.IsControl) || VinMask.Contains(s)))
            throw new InvalidDataException("Bedingungen und Begründung ohne Fahrgestellnummer angeben (je 1–240 Zeichen).");
        MeasurementWorkbench.ValidateRecording(Recording);
        ValidateProfile(Profile, Recording);
        if (Recording.Frames.Any(f => f.Values.Any(v => v.Raw != null)) || VinMask.Contains(Recording.Vehicle))
            throw new InvalidDataException("Referenz darf keine Rohdaten oder Fahrgestellnummer enthalten.");
    }

    public static ReferenceDrive Create(TelemetryRecording recording, string profile, string conditions, string reason)
    {
        MeasurementWorkbench.ValidateRecording(recording);
        var clean = recording with { Frames = recording.Frames.Select(f => f with
        {
            Values = f.Values.Select(v => v with { Raw = null }).ToArray()
        }).ToArray() };
        var drive = new ReferenceDrive(Format, profile, conditions, reason, clean);
        drive.Validate();
        return drive;
    }

    public void SaveNew(string path)
    {
        Validate();
        string text = JsonSerializer.Serialize(this, Options);
        if (Encoding.UTF8.GetByteCount(text) > MaxBytes) throw new InvalidDataException("Referenz zu groß.");
        DiagnosticDossier.SaveNewText(OfflineEvidenceFiles.JsonPath(path), text);
    }

    public static ReferenceDrive Load(string path)
    {
        var bytes = OfflineEvidenceFiles.ReadJson(path, MaxBytes);
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 12 });
            if (!json.RootElement.TryGetProperty("recording", out var entry)) throw new InvalidDataException("Aufnahme fehlt.");
            Telemetry.ValidateJsonShape(entry);
            var drive = json.Deserialize<ReferenceDrive>(Options) ?? throw new InvalidDataException("Leere Referenz.");
            drive.Validate();
            return drive;
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültige Referenz.", ex); }
    }

    private static (int Load, int Rpm, int Speed)? Band(TelemetryFrame frame)
    {
        if (ObservationCoverage.Value(frame, "load") is not double load ||
            ObservationCoverage.Value(frame, "rpm") is not double rpm ||
            ObservationCoverage.Value(frame, "speed") is not double speed) return null;
        return ((int)(load / 10), (int)(rpm / 250), (int)(speed / 10));
    }

    public ReferenceComparisonResult Compare(TelemetryRecording current, string profile)
    {
        Validate();
        MeasurementWorkbench.ValidateRecording(current);
        ValidateProfile(profile, current);
        if (Profile != profile || Recording.Source != current.Source || Recording.Vehicle != current.Vehicle ||
            Recording.Frames[^1].CapturedAt >= current.Frames[0].CapturedAt)
            throw new InvalidDataException("Profil, Quelle und Fahrzeug müssen übereinstimmen. Eine spätere, getrennte Aufnahme wählen.");
        var values = new List<ReferenceDifference>();
        foreach (var metric in new[] { "coolant", "voltage", "map", "maf", "fuel-rate" })
        {
            var reference = Recording.Frames.Select(f => (Band: Band(f), Value: ObservationCoverage.Value(f, metric)))
                .Where(x => x.Band.HasValue && x.Value.HasValue).GroupBy(x => x.Band!.Value)
                .ToDictionary(g => g.Key, g => g.Average(x => x.Value!.Value));
            int count = 0;
            double sum = 0, expected = 0;
            foreach (var frame in current.Frames)
            {
                if (Band(frame) is not { } band || !reference.TryGetValue(band, out var mean) ||
                    ObservationCoverage.Value(frame, metric) is not { } value) continue;
                sum += value;
                expected += mean;
                count++;
            }
            values.Add(new(metric, ObdMode01.Find(metric)!.Unit, count, count == 0 ? null : expected / count, count == 0 ? null : sum / count));
        }
        return new(current.Source, Conditions, Reason, values);
    }
}
