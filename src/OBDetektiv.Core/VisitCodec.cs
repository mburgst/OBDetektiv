using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

public static class VisitCodec
{
    public const int MaxBytes = 16 * 1024 * 1024;
    private sealed record Envelope(string Schema, VisitSnapshot Visit);
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 20,
        Converters = { new JsonStringEnumConverter<VisitOrigin>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static byte[] Encode(VisitSnapshot visit)
    {
        var clean = WithoutRawData(visit);
        Validate(clean);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Envelope(VisitSnapshot.Schema, clean), Options);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Termin überschreitet 16 MiB.");
        return bytes;
    }

    public static VisitSnapshot Decode(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new InvalidDataException("Ungültige Termingröße.");
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = Options.MaxDepth });
            var envelope = json.Deserialize<Envelope>(Options);
            if (envelope is not { Schema: VisitSnapshot.Schema, Visit: { } visit })
                throw new InvalidDataException("Unbekanntes Terminformat.");
            if (visit.Recording != null)
                Telemetry.ValidateJsonShape(json.RootElement.GetProperty("visit").GetProperty("recording").GetProperty("value"));
            Validate(visit);
            return visit;
        }
        catch (JsonException ex) { throw new InvalidDataException("Gespeicherter Termin ist beschädigt.", ex); }
    }

    private static VisitSnapshot WithoutRawData(VisitSnapshot input)
    {
        static DataValue Clean(DataValue v) => v with
        {
            Raw = null,
            Text = v.Quality == "raw" ? "Unterstützt, nur als Rohwert verfügbar" : v.Text
        };
        if (input.Recording is { Value: var recording } r)
        {
            var frames = recording.Frames.Select(f => f with
            {
                Values = f.Values.Select(v => v with { Raw = null }).ToArray()
            }).ToArray();
            input = input with { Recording = r with { Value = recording with { Frames = frames } } };
        }
        if (input.Data is { Value: var data } d)
        {
            var clean = data with
            {
                Values = data.Values.Select(Clean).ToArray(),
                FreezeFrame = data.FreezeFrame.Select(Clean).ToArray(),
                Readiness = data.Readiness is { } readiness ? readiness with { Raw = "" } : null
            };
            input = input with { Data = d with { Value = clean } };
        }
        return input;
    }

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("Termin enthält unvollständige oder widersprüchliche Daten.");
    }

    private static bool ValidCode(string code) => code is { Length: 5 } && "PCBU".Contains(code[0]) &&
        code[1] is >= '0' and <= '3' && code.Skip(2).All(char.IsAsciiHexDigitUpper);

    private static void Validate(VisitSnapshot v)
    {
        Require(v.Id != Guid.Empty && v.Started != default && Enum.IsDefined(v.Origin));
        Require(v.ProfileId == null || Guid.TryParseExact(v.ProfileId, "N", out var id) && id != Guid.Empty && id.ToString("N") == v.ProfileId);
        Require(v.Vehicle.Length <= VisitReport.MaxVehicle && v.Notes.Length <= VisitReport.MaxNotes &&
            v.Ambient.Length <= 64 && v.Conditions.Length <= 240 && v.Reason.Length <= 240 && v.LastAttempt.Length <= 1024);
        static bool Valid<T>(VisitObservation<T>? observation) where T : class =>
            observation == null || observation.Acquisition != Guid.Empty && observation.Value != null;
        Require(Valid(v.Faults) && Valid(v.Recording) && Valid(v.Data) && Valid(v.Battery));

        bool example = v.Origin == VisitOrigin.Example;
        if (v.Origin is VisitOrigin.Empty or VisitOrigin.Import)
        {
            Require(v.Faults == null && v.Battery == null && v.Data == null && v.LastAttempt.Length == 0);
            Require((v.Recording != null) == (v.Origin == VisitOrigin.Import));
        }
        if (v.Faults?.Value is { } f)
        {
            Require(f.Simulated == example && f.Responder == "7E8" && f.Source == (example ? "simulation" : "elm-mode03-experimental"));
            Require(f.Sections is [{ Read: true }, _, _] && f.Sections.All(s => s != null && s.Label.Length <= 128 &&
                s.Note.Length <= 1024 && s.Codes.Count <= 255 && (s.Read || s.Codes.Count == 0) && s.Codes.All(ValidCode)));
        }
        if (v.Recording?.Value is { } rec)
        {
            MeasurementWorkbench.ValidateRecording(rec);
            Require(rec.Frames.All(f => f.Values.All(m => m.Raw == null)));
            Require(v.Origin == VisitOrigin.Import || (example
                ? rec.Source is "simulation" or ElmLive.SimulationSource
                : rec.Source is ElmLive.Source or "obd-mode01-experimental"));
        }
        if (v.ScenarioCodes is { } codes)
            Require(example && v.Recording?.Value.Source == ElmLive.SimulationSource && codes.Count <= 32 && codes.All(ValidCode));
        if (v.Data?.Value is { } data)
        {
            Require(data.Source == (example ? ElmVehicleData.SimulationSource : ElmVehicleData.Source));
            VehicleDataFile.Validate(data);
            Require(JsonSerializer.SerializeToUtf8Bytes(data, Options).Length <= VehicleDataFile.MaxBytes);
            Require(data.Readiness is null || data.Readiness.Raw.Length == 0 && data.Readiness.Source == data.Source);
            Require(data.Values.Concat(data.FreezeFrame).All(x => x.Raw == null && (x.Text != null || x.Value != null)));
        }
        if (v.Battery?.Value is { } battery)
        {
            Require(battery.Source == (example ? ElmBatteryTest.SimulationSource : ElmBatteryTest.Source) &&
                battery.Points.Count is >= 1 and <= ElmBatteryTest.MaxSamples && battery.Message.Length <= 1024 && battery.State.Length <= 64);
            double previous = 0;
            foreach (var point in battery.Points)
            {
                Require(point != null && point.Seconds >= previous && point.Seconds <= ElmBatteryTest.MaxSeconds + 5 &&
                    point.Volts is >= 0 and <= 100);
                previous = point!.Seconds;
            }
        }
    }
}
