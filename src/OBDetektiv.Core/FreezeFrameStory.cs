using System.Globalization;

namespace OBDetektiv.Core;

public enum EngineTemperatureState { Unknown, Cold, WarmingUp, Warm, Hot }
public enum OperatingState { Unknown, Standstill, Idle, LowLoad, PartLoad, HighLoad }

// What the freeze frame says about the moment the fault was stored, in plain language.
public sealed record FreezeFrameReading(string Code, EngineTemperatureState Temperature, OperatingState Operation, double? SpeedKmh,
    string Situation, IReadOnlyList<string> Notes, string Reproduce, string? CheckId);

// Reads the standard freeze frame (service 02) the way a technician would: engine cold or warm,
// standing or driving, how much load, and whether the values fit the stored code. The bands are
// generic and deliberately coarse; no manufacturer limits. A missing value is never guessed.
public static class FreezeFrameStory
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(double v, string f = "0") => v.ToString(f, De);

    public static FreezeFrameReading? Read(VehicleDataSnapshot s)
    {
        if (s.FreezeFrameDtc is not { } code || !System.Text.RegularExpressions.Regex.IsMatch(code, "^[PCBU][0-3][0-9A-F]{3}$")) return null;
        double? V(string key) => s.FreezeFrame.FirstOrDefault(v => v.Key == key)?.Value;
        double? coolant = V("coolant"), rpm = V("rpm"), speed = V("speed"), load = V("load"), stft = V("stft1"), ltft = V("ltft1"), map = V("map"), iat = V("iat");

        var temp = coolant switch
        {
            null => EngineTemperatureState.Unknown,
            < 60 => EngineTemperatureState.Cold,
            < 80 => EngineTemperatureState.WarmingUp,
            <= 105 => EngineTemperatureState.Warm,
            _ => EngineTemperatureState.Hot
        };
        var op = Operation(rpm, speed, load);

        var situation = new List<string>();
        situation.Add(temp switch
        {
            EngineTemperatureState.Cold => $"Motor kalt ({N(coolant!.Value)} °C)",
            EngineTemperatureState.WarmingUp => $"Motor noch nicht warm ({N(coolant!.Value)} °C)",
            EngineTemperatureState.Warm => $"Motor warm ({N(coolant!.Value)} °C)",
            EngineTemperatureState.Hot => $"Motor sehr heiß ({N(coolant!.Value)} °C)",
            _ => "Motortemperatur nicht gespeichert"
        });
        situation.Add(op switch
        {
            OperatingState.Standstill => "Motor aus oder im Stand ohne Drehzahl",
            OperatingState.Idle => $"Leerlauf im Stand{(rpm is { } r ? $" ({N(r)} 1/min)" : "")}",
            OperatingState.LowLoad => $"Fahrt mit wenig Last{Speed(speed)}",
            OperatingState.PartLoad => $"Fahrt mit mittlerer Last{Speed(speed)}",
            OperatingState.HighLoad => $"Fahrt unter hoher Last{Speed(speed)}",
            _ => "Fahrzustand nicht gespeichert"
        });
        if (load is { } l && op is not OperatingState.Unknown) situation.Add($"Motorlast {N(l)} %");

        var notes = new List<string>();
        string group = Group(code);
        switch (group)
        {
            case "coolant":
                if (temp is EngineTemperatureState.Cold or EngineTemperatureState.WarmingUp && speed is >= 50)
                    notes.Add("Bei zügiger Fahrt nicht auf Temperatur: Das passt zu einem Thermostat, der zu früh oder dauernd offen ist, weil der Fahrtwind den Motor dann stärker kühlt.");
                else if (temp is EngineTemperatureState.Cold or EngineTemperatureState.WarmingUp)
                    notes.Add("Motor noch unter Betriebstemperatur, als der Fehler gespeichert wurde.");
                else if (temp == EngineTemperatureState.Hot) notes.Add("Motor sehr heiß: auf Kühlmittelstand, Lüfter und Wasserpumpe achten, nicht nur auf den Thermostat.");
                break;
            case "mixture":
                if (stft is { } st && ltft is { } lt)
                {
                    double sum = st + lt;
                    if (Math.Abs(sum) >= 20) notes.Add($"Gemischkorrektur zusammen {N(sum, "+0;-0")} %: Das Steuergerät hat stark {(sum > 0 ? "angefettet (Hinweis auf zu wenig Kraftstoff oder Falschluft)" : "abgemagert (Hinweis auf zu viel Kraftstoff)")}.");
                    if (op == OperatingState.Idle && sum > 10) notes.Add("Starke Anfettung im Leerlauf spricht eher für Falschluft, weil sie bei wenig Luftdurchsatz am meisten ausmacht.");
                    if (op is OperatingState.PartLoad or OperatingState.HighLoad && sum > 10) notes.Add("Anfettung unter Last spricht eher für zu wenig Kraftstoff (Druck, Förderung) oder einen falsch messenden Luftmassenmesser.");
                }
                break;
            case "boost":
                if (op is OperatingState.Idle or OperatingState.Standstill or OperatingState.LowLoad)
                    notes.Add("Ladedruckfehler bei wenig Last ist ungewöhnlich; die Werte sind nur eine Momentaufnahme. Eine Volllastfahrt zeigt mehr.");
                else if (map is { } m) notes.Add($"Saugrohrdruck beim Speichern {N(m)} kPa absolut.");
                break;
            case "misfire":
                notes.Add(op switch
                {
                    OperatingState.Idle => "Aussetzer im Leerlauf: oft Falschluft, Einspritzung oder Kompression.",
                    OperatingState.PartLoad or OperatingState.HighLoad => "Aussetzer unter Last: oft Zündung oder Kraftstoffversorgung.",
                    _ => "Aussetzer gespeichert."
                });
                if (temp is EngineTemperatureState.Cold) notes.Add("Nur beim Kaltstart? Dann bei der nächsten Messung den Kaltlauf mit aufzeichnen.");
                break;
        }
        if (iat is { } ia && coolant is { } co && temp == EngineTemperatureState.Cold && Math.Abs(co - ia) <= 5)
            notes.Add("Kühlmittel und Ansaugluft fast gleich warm: Der Fehler kam kurz nach dem Start.");

        var check = DtcGuide.For(code).Checks.FirstOrDefault();
        string reproduce = "Bei der nächsten Messung diese Bedingungen nachstellen: " + string.Join(", ", ReproduceParts(temp, op, speed)) + "." +
            (check is { } c ? $" Passende Messung: {c.Title}." : "");
        return new(code, temp, op, speed, string.Join(", ", situation) + ".", notes, reproduce, check?.Id);
    }

    private static string Speed(double? speed) => speed is { } s ? $" ({N(s)} km/h)" : "";

    private static OperatingState Operation(double? rpm, double? speed, double? load)
    {
        if (rpm is null && speed is null) return OperatingState.Unknown;
        if (rpm is 0) return OperatingState.Standstill;
        if (speed is null or < 3) return rpm is not null ? OperatingState.Idle : OperatingState.Unknown;
        return load switch
        {
            null => OperatingState.PartLoad,
            < 30 => OperatingState.LowLoad,
            < 70 => OperatingState.PartLoad,
            _ => OperatingState.HighLoad
        };
    }

    private static IEnumerable<string> ReproduceParts(EngineTemperatureState t, OperatingState o, double? speed)
    {
        yield return t switch
        {
            EngineTemperatureState.Cold => "Kaltstart aufzeichnen",
            EngineTemperatureState.WarmingUp => "Warmlaufphase aufzeichnen",
            EngineTemperatureState.Warm or EngineTemperatureState.Hot => "Motor warm",
            _ => "Temperatur unbekannt"
        };
        yield return o switch
        {
            OperatingState.Idle => "Leerlauf im Stand",
            OperatingState.LowLoad or OperatingState.PartLoad => speed is { } s ? $"gleichmäßige Fahrt um {N(Math.Round(s / 10, MidpointRounding.AwayFromZero) * 10)} km/h" : "gleichmäßige Fahrt",
            OperatingState.HighLoad => "zügige Beschleunigung unter Last",
            OperatingState.Standstill => "Zündung an, Motor aus",
            _ => "Fahrzustand unbekannt"
        };
    }

    private static string Group(string code)
    {
        if (code.Length != 5 || code[0] != 'P' || code[1] is not ('0' or '2')) return "";
        int n = int.Parse(code[1..], NumberStyles.HexNumber);
        bool In(int a, int b) => n >= a && n <= b;
        if (In(0x0115, 0x0119) || n is 0x0125 or 0x0126 or 0x0128 or 0x0217 or 0x2181) return "coolant";
        if (n is 0x0171 or 0x0172 or 0x0174 or 0x0175 || In(0x2187, 0x2190)) return "mixture";
        if (n is 0x0299 || In(0x0234, 0x0238) || In(0x0045, 0x0049) || n is 0x2563) return "boost";
        if (In(0x0300, 0x0308) || n is 0x0316) return "misfire";
        return "";
    }

    public static string Text(FreezeFrameReading r) =>
        $"Beim Speichern von {r.Code}: {r.Situation}" + (r.Notes.Count > 0 ? " " + string.Join(" ", r.Notes) : "") + " " + r.Reproduce;
}
