namespace OBDetektiv.Core;

// Own German plain-language texts for frequent generic (SAE J2012, P0xxx/P2xxx/U0xxx) codes.
// Written for this project; manufacturer codes (P1xxx, P3xxx, ...) are only classified, never guessed.
public sealed record DtcInfo(string Code, string Title, string Hint);

public static class DtcCatalog
{
    private static readonly Dictionary<string, (string Title, string Hint)> Known = new(StringComparer.Ordinal)
    {
        ["P0010"] = ("Nockenwellenverstellung Bank 1: Stromkreis", "Stecker und Magnetventil der Verstellung prüfen."),
        ["P0016"] = ("Kurbelwelle und Nockenwelle passen nicht zueinander", "Steuerkette/Zahnriemen, Geber und Verstellung prüfen lassen."),
        ["P0087"] = ("Raildruck zu niedrig", "Kraftstofffilter, Vorförderpumpe, Hochdruckpumpe und Druckregelung prüfen lassen."),
        ["P0088"] = ("Raildruck zu hoch", "Druckregelventil und Raildrucksensor prüfen lassen."),
        ["P0089"] = ("Kraftstoffdruckregler: Funktion", "Regelventil und Kraftstoffversorgung prüfen lassen."),
        ["P0093"] = ("Großes Kraftstoffleck erkannt", "Sofort auf Kraftstoffgeruch und Undichtigkeiten prüfen. Nicht weiterfahren, wenn Kraftstoff austritt."),
        ["P0100"] = ("Luftmassenmesser: Stromkreis", "Stecker und Leitung zum Luftmassenmesser prüfen."),
        ["P0101"] = ("Luftmassenmesser: Bereich/Funktion", "Falschluft, Luftfilter und Luftmassenmesser prüfen."),
        ["P0102"] = ("Luftmassenmesser: Signal zu klein", "Stecker, Leitung und Luftmassenmesser prüfen."),
        ["P0103"] = ("Luftmassenmesser: Signal zu groß", "Stecker, Leitung und Luftmassenmesser prüfen."),
        ["P0106"] = ("Saugrohr-/Ladedrucksensor: Bereich/Funktion", "Sensor, Schläuche und Ladeluftstrecke prüfen."),
        ["P0107"] = ("Saugrohr-/Ladedrucksensor: Signal zu klein", "Stecker und Sensor prüfen."),
        ["P0108"] = ("Saugrohr-/Ladedrucksensor: Signal zu groß", "Stecker und Sensor prüfen."),
        ["P0110"] = ("Ansauglufttemperaturgeber: Stromkreis", "Stecker und Geber prüfen."),
        ["P0112"] = ("Ansauglufttemperaturgeber: Signal zu klein", "Stecker und Geber prüfen."),
        ["P0113"] = ("Ansauglufttemperaturgeber: Signal zu groß", "Stecker und Geber prüfen."),
        ["P0115"] = ("Kühlmitteltemperaturgeber: Stromkreis", "Stecker und Geber prüfen."),
        ["P0116"] = ("Kühlmitteltemperaturgeber: Bereich/Funktion", "Geber, Stecker und Thermostat prüfen."),
        ["P0117"] = ("Kühlmitteltemperaturgeber: Signal zu klein", "Stecker und Geber prüfen."),
        ["P0118"] = ("Kühlmitteltemperaturgeber: Signal zu groß", "Stecker und Geber prüfen."),
        ["P0119"] = ("Kühlmitteltemperaturgeber: Signal unterbrochen", "Stecker auf Wackelkontakt und Geber prüfen."),
        ["P0120"] = ("Pedal-/Drosselklappengeber A: Stromkreis", "Stecker und Geber prüfen lassen."),
        ["P0125"] = ("Kühlmitteltemperatur für geregelten Betrieb zu spät erreicht", "Thermostat und Kühlmitteltemperaturgeber prüfen. Thermostat-Prüfung in OBDetektiv nutzen."),
        ["P0126"] = ("Kühlmitteltemperatur für stabilen Betrieb nicht ausreichend", "Thermostat prüfen. Thermostat-Prüfung in OBDetektiv nutzen."),
        ["P0128"] = ("Kühlmitteltemperatur unter Thermostat-Regeltemperatur", "Meist hängt das Thermostat offen. Thermostat-Prüfung in OBDetektiv nutzen."),
        ["P0130"] = ("Lambdasonde Bank 1 Sonde 1: Stromkreis", "Stecker und Sonde prüfen."),
        ["P0133"] = ("Lambdasonde Bank 1 Sonde 1: zu langsame Reaktion", "Sonde gealtert oder Falschluft vor der Sonde."),
        ["P0135"] = ("Lambdasonde Bank 1 Sonde 1: Heizung", "Heizung der Sonde, Sicherung und Stecker prüfen."),
        ["P0141"] = ("Lambdasonde Bank 1 Sonde 2: Heizung", "Heizung der Sonde, Sicherung und Stecker prüfen."),
        ["P0171"] = ("Gemisch zu mager, Bank 1", "Falschluft, Luftmassenmesser und Kraftstoffdruck prüfen."),
        ["P0172"] = ("Gemisch zu fett, Bank 1", "Einspritzventile, Kraftstoffdruck und Luftmassenmesser prüfen."),
        ["P0174"] = ("Gemisch zu mager, Bank 2", "Falschluft, Luftmassenmesser und Kraftstoffdruck prüfen."),
        ["P0175"] = ("Gemisch zu fett, Bank 2", "Einspritzventile, Kraftstoffdruck und Luftmassenmesser prüfen."),
        ["P0190"] = ("Raildrucksensor: Stromkreis", "Stecker und Raildrucksensor prüfen lassen."),
        ["P0191"] = ("Raildrucksensor: Bereich/Funktion", "Raildrucksensor und Druckregelung prüfen lassen."),
        ["P0201"] = ("Einspritzventil Zylinder 1: Stromkreis", "Stecker und Leitung des Einspritzventils prüfen lassen."),
        ["P0234"] = ("Ladedruck zu hoch (Overboost)", "Ladedruckregelung, Unterdruckdose bzw. Steller des Turboladers prüfen lassen."),
        ["P0236"] = ("Ladedrucksensor: Bereich/Funktion", "Sensor und Ladeluftschläuche prüfen."),
        ["P0237"] = ("Ladedrucksensor: Signal zu klein", "Stecker und Sensor prüfen."),
        ["P0238"] = ("Ladedrucksensor: Signal zu groß", "Stecker und Sensor prüfen."),
        ["P0299"] = ("Ladedruck zu niedrig (Underboost)", "Ladeluftschläuche auf Risse, Turbolader und Ladedruckregelung prüfen lassen."),
        ["P0300"] = ("Verbrennungsaussetzer, mehrere Zylinder", "Zündung bzw. Einspritzung, Kompression und Falschluft prüfen lassen."),
        ["P0301"] = ("Verbrennungsaussetzer Zylinder 1", "Zündkerze/Zündspule bzw. Einspritzventil dieses Zylinders prüfen."),
        ["P0302"] = ("Verbrennungsaussetzer Zylinder 2", "Zündkerze/Zündspule bzw. Einspritzventil dieses Zylinders prüfen."),
        ["P0303"] = ("Verbrennungsaussetzer Zylinder 3", "Zündkerze/Zündspule bzw. Einspritzventil dieses Zylinders prüfen."),
        ["P0304"] = ("Verbrennungsaussetzer Zylinder 4", "Zündkerze/Zündspule bzw. Einspritzventil dieses Zylinders prüfen."),
        ["P0335"] = ("Kurbelwellengeber: Stromkreis", "Geber und Stecker prüfen lassen. Kann zu Startproblemen führen."),
        ["P0340"] = ("Nockenwellengeber: Stromkreis", "Geber und Stecker prüfen lassen."),
        ["P0380"] = ("Glühkerzen: Stromkreis", "Glühkerzen und Glühzeitsteuergerät prüfen lassen."),
        ["P0381"] = ("Glühkontrollleuchte: Stromkreis", "Leuchte und Leitung prüfen lassen."),
        ["P0400"] = ("Abgasrückführung: Durchfluss", "AGR-Ventil und Leitungen auf Verkokung prüfen lassen."),
        ["P0401"] = ("Abgasrückführung: Durchfluss zu gering", "AGR-Ventil und -Kühler auf Verkokung prüfen lassen."),
        ["P0402"] = ("Abgasrückführung: Durchfluss zu hoch", "AGR-Ventil auf Klemmen prüfen lassen."),
        ["P0403"] = ("AGR-Ventil: Stromkreis", "Stecker und Ventil prüfen lassen."),
        ["P0404"] = ("AGR-Ventil: Bereich/Funktion", "AGR-Ventil prüfen lassen."),
        ["P0420"] = ("Katalysator Bank 1: Wirkung zu gering", "Katalysator und Lambdasonden prüfen lassen."),
        ["P0430"] = ("Katalysator Bank 2: Wirkung zu gering", "Katalysator und Lambdasonden prüfen lassen."),
        ["P0440"] = ("Tankentlüftung: Funktion", "Tankdeckel, Aktivkohlefilter und Leitungen prüfen."),
        ["P0455"] = ("Tankentlüftung: großes Leck", "Tankdeckel richtig schließen, Leitungen prüfen."),
        ["P0470"] = ("Abgasdrucksensor: Stromkreis", "Sensor und Schläuche prüfen lassen."),
        ["P0480"] = ("Kühlerlüfter 1: Ansteuerung", "Lüfter, Relais und Sicherung prüfen lassen."),
        ["P0500"] = ("Geschwindigkeitssignal: Funktion", "Raddrehzahl- bzw. Geschwindigkeitssignal prüfen lassen. Kann den Tempomat abschalten."),
        ["P0501"] = ("Geschwindigkeitssignal: Bereich/Funktion", "Geschwindigkeitssignal prüfen lassen. Kann den Tempomat abschalten."),
        ["P0504"] = ("Bremslichtschalter: Signale A/B unplausibel", "Bremslichtschalter prüfen. Häufige Ursache für einen ausfallenden Tempomaten."),
        ["P0505"] = ("Leerlaufregelung: Funktion", "Drosselklappe und Falschluft prüfen."),
        ["P0560"] = ("Bordnetzspannung: Funktion", "Batterie und Ladung prüfen. Batterie- und Starttest in OBDetektiv nutzen."),
        ["P0562"] = ("Bordnetzspannung zu niedrig", "Batterie und Lichtmaschine prüfen. Batterie- und Starttest in OBDetektiv nutzen."),
        ["P0563"] = ("Bordnetzspannung zu hoch", "Laderegler der Lichtmaschine prüfen lassen."),
        ["P0571"] = ("Bremslichtschalter A: Stromkreis", "Bremslichtschalter prüfen. Kann den Tempomat abschalten."),
        ["P0575"] = ("Tempomat-Eingangssignal: Stromkreis", "Tempomathebel, Lenkstockschalter und Leitung prüfen."),
        ["P0600"] = ("Kommunikation zwischen Steuergeräten", "Datenbus und Steuergeräte prüfen lassen."),
        ["P0605"] = ("Motorsteuergerät: interner Speicherfehler", "Steuergerät prüfen lassen."),
        ["P0606"] = ("Motorsteuergerät: Prozessorfehler", "Steuergerät prüfen lassen."),
        ["P0670"] = ("Glühzeitsteuergerät: Stromkreis", "Glühzeitsteuergerät und Leitungen prüfen lassen."),
        ["P0700"] = ("Getriebesteuerung meldet einen Fehler", "Fehlerspeicher des Getriebes in der Werkstatt lesen lassen."),
        ["P2002"] = ("Partikelfilter Bank 1: Wirkung zu gering", "Partikelfilter und Differenzdrucksensor prüfen lassen."),
        ["P2015"] = ("Saugrohrklappen-Geber: Bereich/Funktion", "Saugrohrklappen und Gestänge prüfen lassen."),
        ["P2263"] = ("Ladedrucksystem: Funktion", "Turbolader, Ladeluftschläuche und Ladedruckregelung prüfen lassen."),
        ["P2279"] = ("Falschluft im Ansaugsystem", "Ansaugtrakt auf Undichtigkeiten prüfen."),
        ["P242F"] = ("Partikelfilter: zu viel Asche", "Partikelfilter prüfen lassen, meist Austausch oder Reinigung nötig."),
        ["P2452"] = ("Differenzdrucksensor Partikelfilter: Stromkreis", "Sensor und Schläuche prüfen lassen."),
        ["P2453"] = ("Differenzdrucksensor Partikelfilter: Bereich/Funktion", "Sensor und Schläuche auf Risse prüfen lassen."),
        ["P2458"] = ("Partikelfilter: Regenerationsdauer", "Längere Fahrt mit gleichmäßiger Geschwindigkeit; bei Wiederholung prüfen lassen."),
        ["P2459"] = ("Partikelfilter: Regenerationen zu häufig", "Kurzstreckenbetrieb, Sensoren und Motor prüfen lassen."),
        ["P2463"] = ("Partikelfilter: zu viel Ruß", "Längere Autobahnfahrt kann helfen; sonst Regeneration in der Werkstatt."),
        ["P2563"] = ("Ladedruckregelung: Positionsgeber Bereich/Funktion", "Steller des Turboladers prüfen lassen."),
        ["U0001"] = ("Antriebs-CAN: Kommunikation", "Datenbus und Steuergeräte prüfen lassen."),
        ["U0100"] = ("Keine Kommunikation mit dem Motorsteuergerät", "Versorgung und Datenbus prüfen lassen."),
        ["U0101"] = ("Keine Kommunikation mit dem Getriebesteuergerät", "Versorgung und Datenbus prüfen lassen."),
        ["U0121"] = ("Keine Kommunikation mit dem ABS-Steuergerät", "Versorgung und Datenbus prüfen lassen. Kann den Tempomat abschalten."),
        ["U0155"] = ("Keine Kommunikation mit dem Kombiinstrument", "Versorgung und Datenbus prüfen lassen.")
    };

    public static int Count => Known.Count;

    public static DtcInfo Describe(string code)
    {
        if (Known.TryGetValue(code, out var k)) return new(code, k.Title, k.Hint);
        string system = code.Length == 5 ? code[0] switch { 'P' => "Antrieb", 'C' => "Fahrwerk", 'B' => "Karosserie", 'U' => "Datenbus", _ => "unbekannt" } : "unbekannt";
        bool generic = code.Length == 5 && (code[1] == '0' || code[1] == '2' && code[0] == 'P');
        return new(code, generic ? $"Allgemeiner {system}-Code" : $"Herstellerspezifischer {system}-Code",
            generic ? "Noch kein Text in OBDetektiv. Bedeutung in der Norm SAE J2012 nachschlagen." : "Bedeutung nur mit Herstellerunterlagen eindeutig. Keine Vermutung.");
    }

    public static string Text(string code) { var d = Describe(code); return $"{code} · {d.Title}"; }
}
