namespace OBDetektiv.Core;

public sealed record NavigationEntry(int Index,string GroupDe,string GroupEn,string NameDe,string NameEn,string Keywords);
public static class NavigationCatalog
{
    public static IReadOnlyList<NavigationEntry> Pages{get;}=Array.AsReadOnly(new NavigationEntry[]{
        new(0,"Start","Home","Übersicht","Overview","dashboard start"),
        new(1,"Verbindung","Connection","Steuergeräte","Control units","ecu gateway 01 16 19 abs inventar steuergerätehistorie module history"),
        new(4,"Verbindung","Connection","Hardware","Hardware","godiag gd101 j2534 treiber obd-adapter dongle verbinden anschließen anschliessen usb driver elm327 com port seriell serial atrv versorgungsspannung voltage standtest spannungsverlauf"),
        new(9,"Verbindung","Connection","UDS / OEM","UDS / OEM","did identity identifikation teilenummer softwarestand bremspedal bremslicht gra-aufnahme"),
        new(12,"Verbindung","Connection","Protokollanalyse","Protocol analysis","kwp tp2.0 freeze frame trace"),
        new(17,"Diagnose","Diagnosis","Diagnoseakte","Diagnostic dossier","hypothese workflow evidenz prüfjournal investigation session cockpit"),
        new(2,"Diagnose","Diagnosis","Tempomat","Cruise control","gra resume set cancel hebel bremse starts vergleichen ausfall gegenprobe"),
        new(3,"Diagnose","Diagnosis","Fehlerspeicher","Fault memory","dtc fehler codes obd"),
        new(7,"Diagnose","Diagnosis","Prüfpläne","Test plans","thermostat batterie motor"),
        new(11,"Diagnose","Diagnosis","Adaptive Diagnose","Adaptive diagnosis","agent empfehlung nächste prüfung"),
        new(8,"Messwerte","Measurements","Signalvergleich","Signal comparison","gra lenksäule motorsteuergerät signalmonitor tempomat zündzyklus zündzyklen zuendzyklen ignition cycle"),
        new(13,"Messwerte","Measurements","Digitalsignale","Digital signals","logic analyzer schalter timeline"),
        new(6,"Messwerte","Measurements","Live-Daten","Live data","telemetry replay aufzeichnung"),
        new(15,"Messwerte","Measurements","Messwert-Workbench","Measurement workbench","csv import diagramm cursor korrelation correlation instrument thermostat kühlmittel"),
        new(16,"Dokumentation","Records","Werkstattbefund","Workshop findings","freeze frame fehlervergleich"),
        new(5,"Dokumentation","Records","Berichte","Reports","export json html Spannungsreihe Spannungsarchiv Einzelproben supply replay Standprotokoll Gegenprobe Zündzeit"),
        new(10,"Dokumentation","Records","Fahrzeughistorie","Vehicle history","sqlite backup wartung reparatur"),
        new(18,"Entwicklung","Development","Virtuelles ECU-Labor","Virtual ECU lab","simulator simulation test bordnetz kühlung"),
        new(14,"System","System","Einstellungen","Settings","theme sprache language dark light")});
    public static IReadOnlyList<NavigationEntry> Search(string? query)
    {
        var terms=(query??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        return Pages.Where(p=>terms.All(t=>$"{p.GroupDe} {p.GroupEn} {p.NameDe} {p.NameEn} {p.Keywords}".Contains(t,StringComparison.OrdinalIgnoreCase))).ToArray();
    }
}
