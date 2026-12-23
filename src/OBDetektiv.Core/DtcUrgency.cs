using System.Text.RegularExpressions;

namespace OBDetektiv.Core;

public enum UrgencyLevel { Stop, Soon, Emission, Plan, Unknown }
public sealed record DtcUrgencyInfo(string Code, UrgencyLevel Level, string Label, string Advice);

// How urgent a stored code is, in plain words: stop now, soon to the workshop, relevant for the
// emission test, or can wait. Classified by the generic meaning of SAE J2012 code ranges (own
// wording). Manufacturer codes and unlisted ranges are "unknown", never guessed. This is a rough
// guide for the driver, not a repair decision; warning lamps in the cluster always take precedence.
public static class DtcUrgency
{
    private static readonly (Regex Pattern, UrgencyLevel Level, string Advice)[] Rules =
    [
        (new("^P(0217|052[0-4])$"), UrgencyLevel.Stop,
            "Überhitzung oder Öldruck: Motor abstellen, sobald es sicher geht. Nicht weiterfahren, bevor die Ursache bekannt ist."),
        (new("^P(030[0-8]|0316)$"), UrgencyLevel.Soon,
            "Aussetzer können den Katalysator beschädigen. Blinkt die Motorleuchte, sofort Last wegnehmen und langsam weiterfahren."),
        (new("^P(0234|0299|2563|004[5-9]|0087|0088|0089|0093|019[0-4]|0251|0253|2291|020[1-8]|2463)$"), UrgencyLevel.Soon,
            "Kann Notlauf oder Folgeschäden auslösen. Bald prüfen lassen, bis dahin keine hohe Last."),
        (new("^P(010[0-4]|0068|0069|010[6-8]|011[2-3]|011[5-9]|0526|0171|0172|0174|0175|218[7-9]|2190|056[2-3]|062[0-5]|048[0-5])$"), UrgencyLevel.Soon,
            "Kein akuter Schaden zu erwarten, aber Motorlauf, Kühlung oder Laden sind betroffen. In den nächsten Tagen prüfen lassen."),
        (new("^P(04[2-3][0-9]|013[0-9]|014[0-1]|015[0-9]|016[0-1]|2002|2003|040[0-9]|2413|244[0-9A-F]|245[0-9])$"), UrgencyLevel.Emission,
            "Abgasrelevant: Die Abgasuntersuchung (AU) ist so nicht zu bestehen. Fahren ist meist möglich; vor dem nächsten HU/AU-Termin klären."),
        (new("^P(0125|0126|0128|2181|059[7-9]|044[0-9]|045[0-7]|003[0-8]|005[0-8]|0560|0561|2503|2504|0504|056[4-9]|057[0-9]|0580)$"), UrgencyLevel.Plan,
            "Kein akutes Risiko. Bei Gelegenheit klären; Verbrauch, Heizung oder Komfort können leiden."),
    ];

    public static DtcUrgencyInfo For(string code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        foreach (var (pattern, level, advice) in Rules)
            if (pattern.IsMatch(c)) return new(c, level, Label(level), advice);
        return new(c, UrgencyLevel.Unknown, Label(UrgencyLevel.Unknown),
            "Für diesen Code hinterlegt OBDetektiv keine Einstufung. Warnleuchten im Kombiinstrument beachten und den Code prüfen lassen.");
    }

    public static string Label(UrgencyLevel level) => level switch
    {
        UrgencyLevel.Stop => "Sofort anhalten",
        UrgencyLevel.Soon => "Bald in die Werkstatt",
        UrgencyLevel.Emission => "AU-relevant",
        UrgencyLevel.Plan => "Kann warten",
        _ => "Dringlichkeit unbekannt"
    };

    public static string Text(string code) { var u = For(code); return $"{u.Label}: {u.Advice}"; }

    // The most urgent level among several codes; Unknown only if nothing is classified.
    public static UrgencyLevel Worst(IEnumerable<string> codes)
    {
        var levels = codes.Select(c => For(c).Level).ToArray();
        return levels.Length == 0 ? UrgencyLevel.Unknown : levels.Where(l => l != UrgencyLevel.Unknown).DefaultIfEmpty(UrgencyLevel.Unknown).Min();
    }
}
