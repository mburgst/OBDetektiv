using System.Globalization;

namespace OBDetektiv.Core;

public sealed record LiveTile(string Id, string Label, string Value, string Unit, string State, FindingLevel Level);

// The latest value of each measured quantity as a tile, like the gauges of a trip computer.
// Missing values stay visibly missing ("—" with the reason); a value is never shown as 0 when absent.
public static class LiveTiles
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    // Most useful first for the questions of this tool (temperature, charging, engine state).
    private static readonly string[] Order = ["coolant", "speed", "rpm", "voltage", "load", "map", "maf", "iat", "oil", "fuel-rate", "ltft1", "stft1", "ambient", "rail", "baro"];

    public static string Format(double value, string unit) => unit switch
    {
        "V" => value.ToString("0.00", De),
        "l/h" => value.ToString("0.0", De),
        "%" or "g/s" => value.ToString("0.0", De),
        _ => Math.Abs(value) >= 100 || unit is "°C" or "km/h" or "1/min" or "kPa" ? value.ToString("0", De) : value.ToString("0.#", De)
    };

    public static string StateText(string quality) => quality switch
    {
        "ok" or "synthetic" => "",
        "unsupported" => "nicht unterstützt",
        "no-response" => "keine Antwort",
        "invalid-response" => "ungültige Antwort",
        "external-unverified" => "importiert",
        "external-missing" => "fehlt im Import",
        _ => quality
    };

    public static IReadOnlyList<LiveTile> From(TelemetryFrame? frame)
    {
        if (frame is null) return [];
        int Rank(string id) { int i = Array.IndexOf(Order, id); return i < 0 ? Order.Length : i; }
        return frame.Values.OrderBy(v => Rank(v.Id)).ThenBy(v => v.Label, StringComparer.Ordinal)
            .Select(v => new LiveTile(v.Id, v.Label, v.Value is { } x ? Format(x, v.Unit) : "—", v.Unit, StateText(v.Quality), Level(v)))
            .ToArray();
    }

    // Only plain, generic ranges that the analysis also uses; everything else stays neutral.
    private static FindingLevel Level(Measurement m) => m.Value is not { } v ? FindingLevel.NotAssessable : m.Id switch
    {
        "coolant" => v >= 110 ? FindingLevel.Abnormal : v >= 80 ? FindingLevel.Normal : FindingLevel.Notice,
        "voltage" => v < 11.8 || v > 15.0 ? FindingLevel.Abnormal : FindingLevel.Normal,
        _ => FindingLevel.Normal
    };
}
