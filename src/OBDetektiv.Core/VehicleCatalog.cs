namespace OBDetektiv.Core;

public record ModuleCandidate(string Address,string Name,string Purpose,string Status="Nicht geprüft",string? CanRoute=null);
public static class VehicleCatalog
{
    // Logical VAG addresses, never used as CAN identifiers or scan targets.
    public static IReadOnlyList<ModuleCandidate> Q5 { get; } = Array.AsReadOnly(new ModuleCandidate[] {
        new("01","Motorelektronik","GRA-Freigabe, Motorwerte, Kühlmittel"),
        new("02","Getriebeelektronik (falls vorhanden)","Getriebestatus; Ausstattung offen"),
        new("03","ABS / ESP","Bremssignale, Geschwindigkeit, Fehlerstatus"),
        new("16","Lenksäulenelektronik","GRA-Hebelsignale und Signalursprung"),
        new("19","CAN-Gateway","Verbauliste, Kommunikationsfehler, Energiemanagement"),
        new("09","Zentralelektrik","Bordnetz und elektrische Verbraucher"),
        new("08","Klima / Heizung","Temperatursensoren, Betriebszustände"),
        new("17","Kombiinstrument","Anzeigen und Fehlerhinweise"),
        new("44","Lenkhilfe (falls vorhanden)","Lenkungsbezogene Fehler"),
        new("53","Parkbremse","Fehlerstatus; keine Betätigung") });
    public static object Describe()=>new {source="documented-candidate-catalog",vehicle=Demo.Vehicle,engineCode=(string?)null,transmission=(string?)null,installedModulesVerified=false,modules=Q5,limitation="Logische Adressen, keine belegte CAN-Routing-Tabelle; keine Aussage über verbaute Steuergeräte."};
}
