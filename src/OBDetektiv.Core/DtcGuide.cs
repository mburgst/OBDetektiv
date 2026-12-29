using System.Text.RegularExpressions;

namespace OBDetektiv.Core;

// A check in OBDetektiv that fits a fault code: what to measure next and why.
public sealed record DtcCheck(string Id, string Title, string Why, string Setup);

public sealed record DtcGuideEntry(string Code, string Title, IReadOnlyList<DtcCheck> Checks);

// From a stored fault code to the OBDetektiv check that helps to narrow it down. The mapping is
// by the generic meaning of SAE J2012 code ranges (own wording, no third-party data). It names a
// measurement, never a part to replace. Manufacturer codes get no guessed check.
public static class DtcGuide
{
    public static readonly DtcCheck Thermostat = new("thermostat-stand", "Thermostat-Prüfung (Standtest, 30 min)",
        "Zeigt, ob der Motor normal warm wird und warm bleibt, und ob der Temperaturgeber plausibel ist.",
        "Motor mindestens 6 h kalt, Heizung und Gebläse aus, Leerlauf.");
    public static readonly DtcCheck FullLoad = new("drive-full-load", "Volllastfahrt aufzeichnen (Ladedruck, Luftmasse, AGR)",
        "Ladedruck, Luftmasse und Abgasrückführung lassen sich nur unter Last bewerten.",
        "Motor warm, Start im Stand, unterwegs einmal zügig im 3. oder 4. Gang beschleunigen, nichts bedienen. Motor mit Hubraum im Fahrzeugprofil eintragen.");
    public static readonly DtcCheck IdleExtended = new("idle-extended", "Leerlauf mit erweiterten Werten (Gemisch, Raildruck)",
        "Gemischkorrektur und Raildruck im warmen Leerlauf zeigen Falschluft, Einspritz- oder Kraftstoffdruckprobleme.",
        "Motor warm, Leerlauf, Verbraucher aus.");
    public static readonly DtcCheck Battery = new("battery", "Batterie- und Starttest",
        "Ruhespannung, Einbruch beim Anlassen und Ladespannung zeigen Batterie- oder Generatorprobleme.",
        "Zündung aus, Test starten, dann innerhalb von 10 s den Motor anlassen.");
    public static readonly DtcCheck Cruise = new("cruise", "Tempomat-Prüfung",
        "Prüft Hebel, Bremslichtschalter und Abschaltbedingungen Schritt für Schritt.",
        "Zündung an, Ablauf im Reiter Tempomat.");
    public static readonly DtcCheck VehicleData = new("vehicle-data", "Fahrzeugdaten lesen (Freeze Frame, Selbsttests)",
        "Der Freeze Frame zeigt die Bedingungen beim Auftreten (Temperatur, Last, Drehzahl); die Selbsttests zeigen, was das Steuergerät noch prüfen muss.",
        "Zündung an, Motor aus.");

    private static readonly (Regex Pattern, DtcCheck[] Checks)[] Rules =
    [
        (new("^P(0125|0126|0128|2181|011[5-9]|0217|059[7-9]|0526)$"), [Thermostat, VehicleData]),
        (new("^P(0299|0234|0235|0236|0237|0238|2563|0045|0046|0047|0048|0049)$"), [FullLoad, VehicleData]),
        (new("^P(010[0-4]|0068|0069|0106|0107|0108|0112|0113)$"), [FullLoad, IdleExtended]),
        (new("^P(0171|0172|0174|0175|2187|2188|2189|2190)$"), [IdleExtended, FullLoad]),
        (new("^P(040[0-9]|2413|1403)$"), [FullLoad, VehicleData]),
        (new("^P(0087|0088|0089|0093|019[0-4]|0251|0253|2291|0201|020[2-8])$"), [IdleExtended, FullLoad]),
        (new("^P(056[0-3]|062[0-5]|0560|2503|2504)$"), [Battery]),
        (new("^P(0571|0504|056[4-9]|057[0-9]|0580)$"), [Cruise]),
        (new("^P(030[0-8]|0316)$"), [IdleExtended, VehicleData]),
        (new("^P(042[0-9]|043[0-9]|013[0-9]|014[0-1]|015[0-9]|016[0-1]|2002|2003|244[0-9A-F]|245[0-9]|246[0-9])$"), [VehicleData]),
    ];

    public static DtcGuideEntry For(string code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        var info = DtcCatalog.Describe(c);
        var checks = Rules.Where(r => r.Pattern.IsMatch(c)).SelectMany(r => r.Checks).Distinct().ToArray();
        return new(c, info.Title, checks);
    }

    // Checks for several codes, most useful first: a check needed by more codes ranks higher.
    public static IReadOnlyList<(DtcCheck Check, IReadOnlyList<string> Codes)> ForCodes(IEnumerable<string> codes)
    {
        var list = codes.Select(c => c.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).Select(For).ToArray();
        return list.SelectMany(e => e.Checks.Select((check, rank) => (check, e.Code, rank)))
            .GroupBy(x => x.check)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Min(x => x.rank))
            .Select(g => (g.Key, (IReadOnlyList<string>)g.Select(x => x.Code).Distinct().ToArray()))
            .ToArray();
    }

    public static string CheckText(string code)
    {
        var checks = For(code).Checks;
        return checks.Count == 0 ? "" : "Passende Prüfung in OBDetektiv: " + string.Join("; ", checks.Select(c => c.Title)) + ".";
    }
}
