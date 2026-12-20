using System.Globalization;

namespace OBDetektiv.Core;

// Own catalog of SAE J1979 standard values (formulas from the public standard). Complex multi-field
// PIDs are read and shown as raw bytes until a verified decoder exists; nothing is guessed.
public sealed record ObdPidInfo(byte Id, string Key, string Label, string Unit, int Bytes, Func<byte[], double>? Formula, bool Raw = false)
{
    public string Hex => Id.ToString("X2", CultureInfo.InvariantCulture);
}

public static class ObdCatalog
{
    private static double A(byte[] d) => d[0];
    private static double AB(byte[] d) => d[0] * 256 + d[1];
    private static double Pct(byte[] d) => d[0] * 100.0 / 255;
    private static double Trim(byte[] d) => (d[0] - 128) * 100.0 / 128;
    private static double Temp(byte[] d) => d[0] - 40;

    public static IReadOnlyList<ObdPidInfo> Pids { get; } =
    [
        new(0x01, "readiness", "Bereitschaft und Motorkontrollleuchte", "", 4, null),
        new(0x02, "ff-dtc", "Fehlercode des Freeze Frames", "", 2, null),
        new(0x04, "load", "Motorlast", "%", 1, Pct),
        new(0x05, "coolant", "Kühlmittel", "°C", 1, Temp),
        new(0x06, "stft1", "Kurzzeit-Gemischkorrektur Bank 1", "%", 1, Trim),
        new(0x07, "ltft1", "Langzeit-Gemischkorrektur Bank 1", "%", 1, Trim),
        new(0x08, "stft2", "Kurzzeit-Gemischkorrektur Bank 2", "%", 1, Trim),
        new(0x09, "ltft2", "Langzeit-Gemischkorrektur Bank 2", "%", 1, Trim),
        new(0x0A, "fuel-pressure", "Kraftstoffdruck", "kPa", 1, d => 3 * A(d)),
        new(0x0B, "map", "Saugrohrdruck absolut", "kPa", 1, A),
        new(0x0C, "rpm", "Drehzahl", "1/min", 2, d => AB(d) / 4),
        new(0x0D, "speed", "Geschwindigkeit", "km/h", 1, A),
        new(0x0E, "timing", "Zündzeitpunkt", "°", 1, d => A(d) / 2 - 64),
        new(0x0F, "iat", "Ansaugluft", "°C", 1, Temp),
        new(0x10, "maf", "Luftmasse", "g/s", 2, d => AB(d) / 100),
        new(0x11, "throttle", "Drosselklappe", "%", 1, Pct),
        new(0x1C, "obd-standard", "OBD-Norm", "", 1, A),
        new(0x1F, "run-time", "Laufzeit seit Motorstart", "s", 2, AB),
        new(0x21, "mil-distance", "Strecke mit Motorkontrollleuchte", "km", 2, AB),
        new(0x22, "rail-rel", "Kraftstoffdruck relativ", "kPa", 2, d => AB(d) * 0.079),
        new(0x23, "rail", "Raildruck", "bar", 2, d => AB(d) * 0.1),
        new(0x2C, "egr-cmd", "AGR Sollwert", "%", 1, Pct),
        new(0x2D, "egr-error", "AGR Abweichung", "%", 1, Trim),
        new(0x2F, "fuel-level", "Tankfüllung", "%", 1, Pct),
        new(0x30, "warmups", "Warmläufe seit dem Löschen", "", 1, A),
        new(0x31, "clear-distance", "Strecke seit dem Löschen", "km", 2, AB),
        new(0x33, "baro", "Luftdruck", "kPa", 1, A),
        new(0x3C, "cat-temp11", "Katalysatortemperatur Bank 1 Sonde 1", "°C", 2, d => AB(d) / 10 - 40),
        new(0x3E, "cat-temp12", "Katalysatortemperatur Bank 1 Sonde 2", "°C", 2, d => AB(d) / 10 - 40),
        new(0x42, "voltage", "Steuergerätespannung", "V", 2, d => AB(d) / 1000),
        new(0x43, "abs-load", "Absolute Last", "%", 2, d => AB(d) * 100 / 255),
        new(0x44, "lambda-cmd", "Lambda Sollwert", "", 2, d => AB(d) * 2 / 65536),
        new(0x45, "rel-throttle", "Drosselklappe relativ", "%", 1, Pct),
        new(0x46, "ambient", "Außentemperatur", "°C", 1, Temp),
        new(0x49, "pedal-d", "Fahrpedal D", "%", 1, Pct),
        new(0x4A, "pedal-e", "Fahrpedal E", "%", 1, Pct),
        new(0x4C, "throttle-cmd", "Drosselklappe Sollwert", "%", 1, Pct),
        new(0x4D, "mil-time", "Zeit mit Motorkontrollleuchte", "min", 2, AB),
        new(0x4E, "clear-time", "Zeit seit dem Löschen", "min", 2, AB),
        new(0x51, "fuel-type", "Kraftstoffart", "", 1, A),
        new(0x5A, "rel-pedal", "Fahrpedal relativ", "%", 1, Pct),
        new(0x5C, "oil", "Motoröl", "°C", 1, Temp),
        new(0x5E, "fuel-rate", "Kraftstoffverbrauch", "l/h", 2, d => AB(d) / 20),
        new(0x61, "torque-demand", "Fahrerwunschmoment", "%", 1, d => A(d) - 125),
        new(0x62, "torque-actual", "Ist-Moment", "%", 1, d => A(d) - 125),
        new(0x63, "torque-ref", "Bezugsmoment", "Nm", 2, AB),
        new(0x70, "boost-raw", "Ladedruckregelung", "", 0, null, true),
        new(0x73, "exhaust-pressure-raw", "Abgasdruck", "", 0, null, true),
        new(0x77, "cac-raw", "Ladeluftkühler-Temperatur", "", 0, null, true),
        new(0x78, "egt1-raw", "Abgastemperatur Bank 1", "", 0, null, true),
        new(0x79, "egt2-raw", "Abgastemperatur Bank 2", "", 0, null, true),
        new(0x7A, "dpf1-raw", "Partikelfilter Bank 1", "", 0, null, true),
        new(0x7B, "dpf2-raw", "Partikelfilter Bank 2", "", 0, null, true),
        new(0x7C, "dpf-temp-raw", "Partikelfilter-Temperatur", "", 0, null, true),
        new(0x7F, "engine-time-raw", "Motorlaufzeit gesamt", "", 0, null, true),
        new(0x83, "nox-raw", "NOx-Sensor", "", 0, null, true),
        new(0x8B, "aftertreatment-raw", "Abgasnachbehandlung", "", 0, null, true),
        new(0xA6, "odometer", "Kilometerstand", "km", 4, d => ((long)d[0] << 24 | (long)d[1] << 16 | (long)d[2] << 8 | d[3]) / 10.0)
    ];

    public static readonly byte[] FreezeFramePids = [0x04, 0x05, 0x06, 0x07, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10, 0x11];

    public static ObdPidInfo? Find(byte id) => Pids.FirstOrDefault(p => p.Id == id);

    public static string ObdStandard(int code) => code switch
    {
        1 => "OBD-II (CARB)", 2 => "OBD (EPA)", 3 => "OBD und OBD-II", 4 => "OBD-I", 5 => "keine OBD-Norm",
        6 => "EOBD (Europa)", 7 => "EOBD und OBD-II", 8 => "EOBD und OBD", 9 => "EOBD, OBD und OBD-II",
        10 => "JOBD (Japan)", 13 => "JOBD und EOBD", 17 => "HD OBD", _ => $"Kennung {code}"
    };

    public static string FuelType(int code) => code switch
    {
        1 => "Benzin", 2 => "Methanol", 3 => "Ethanol", 4 => "Diesel", 5 => "Autogas (LPG)", 6 => "Erdgas (CNG)",
        8 => "Elektro", 9 => "Benzin, bivalent", 17 => "Hybrid Benzin", 19 => "Hybrid Diesel", 20 => "Hybrid Elektro", _ => $"Kennung {code}"
    };

    // Monitor ids of service 06 (J1979 appendix ranges), named in German.
    public static string MonitorName(byte mid) => mid switch
    {
        >= 0x01 and <= 0x10 => $"Lambdasonde Bank {(mid - 1) / 4 + 1} Sonde {(mid - 1) % 4 + 1}",
        >= 0x21 and <= 0x24 => $"Katalysator Bank {mid - 0x20}",
        >= 0x31 and <= 0x34 => "AGR / Nockenwellenverstellung",
        >= 0x35 and <= 0x38 => "Nockenwellenverstellung",
        >= 0x39 and <= 0x3D => "Tankentlüftung",
        >= 0x41 and <= 0x50 => $"Lambdasonden-Heizung Bank {(mid - 0x41) / 4 + 1} Sonde {(mid - 0x41) % 4 + 1}",
        >= 0x61 and <= 0x64 => "Katalysatorheizung",
        >= 0x71 and <= 0x74 => "Sekundärluft",
        >= 0x81 and <= 0x84 => "Kraftstoffsystem",
        >= 0x85 and <= 0x88 => "Ladedruckregelung",
        >= 0x90 and <= 0x91 => "NOx-Speicherkatalysator",
        >= 0x98 and <= 0x99 => "NOx-/SCR-Katalysator",
        0xA1 => "Verbrennungsaussetzer gesamt",
        >= 0xA2 and <= 0xAD => $"Verbrennungsaussetzer Zylinder {mid - 0xA1}",
        >= 0xB0 and <= 0xB1 => $"Partikelfilter Bank {mid - 0xAF}",
        _ => $"Bordprüfung {mid:X2}"
    };
    public static bool IsMisfire(byte mid) => mid is >= 0xA1 and <= 0xAD;
}
