using OBDetektiv.Core;

namespace OBDetektiv.J2534;

// Historical observations only. Order describes review priority, never a sequence of live requests.
public sealed record StandStopCheck(string Slot,string Kind,int[] Probes,string Action)
{
    public string Summary=>Slot+(Probes.Length==0?"":" · Probe "+string.Join(", ",Probes))+" · "+Action;
}

internal static class StandStopPlan
{
    private static readonly (string Kind,string Action)[] Priorities=[
        ("release","Adapterfreigabe ungeklärt. Abschluss und Schließbefund im Originalprotokoll prüfen. Anschluss nicht erneut öffnen."),
        ("supply","Versorgung separat klären. Grenzwerte und Zeitpunkt der Angabe prüfen. Einzelwerte belegen keine Stabilität."),
        ("api","API-Version und registrierte Treiberzuordnung anhand der gespeicherten Angaben prüfen."),
        ("open-timeout","Timeout beim Öffnen. Letzte bestätigte Phase und Fehlercode im Protokoll prüfen. Daraus folgt kein ECU-Befund."),
        ("port","Portzuordnung und mögliche Belegung zum Testzeitpunkt klären. Keine Adapterkennung ableiten."),
        ("input","Vorhandene Empfangsdaten vor der Identifikation prüfen. Keine Antwort zuordnen."),
        ("identity","ATI-Antwort und Abschlusszeichen im Einzelbefund prüfen. Adapterkennung bleibt offen."),
        ("voltage","Spannungsantwort und Fehlerstatus prüfen. Fehlender Wert bleibt unbekannt."),
        ("communication","Letzte bestätigte Antwort und Abbruchphase im Originalprotokoll prüfen. Keine fehlende Antwort als Messwert werten.")
    ];

    private static string? Category(string state)=>state switch
    {
        "within-development-limits" or "voltage-out-of-range"=>null,
        "close-failed"=>"release",
        "api-mismatch"=>"api",
        "port-unavailable"=>"port",
        "unexpected-input"=>"input",
        "identity-timeout" or "identity-invalid"=>"identity",
        "voltage-timeout" or "voltage-invalid" or "voltage-unsupported" or "voltage-unavailable"=>"voltage",
        _=>"communication"
    };

    internal static StandStopCheck[] Build(StandObservation a,StandObservation? b) =>
        Build([("A", a), ("B", b)]);

    internal static StandStopCheck[] Build((string Slot, StandObservation? Entry)[] entries)
    {
        var result=new List<StandStopCheck>();
        foreach(var (kind,action) in Priorities)
        foreach(var (slot,entry) in entries)
        {
            if(entry==null || !entry.HasStop)continue;
            // A failed close or API mismatch can coexist with an out-of-range reading.
            var probes=(entry.Supply?.Points??[]).Where(p=>Category(p.State)==kind ||
                kind=="supply" && GraFollowUp.OutsideSupplyRange(p.Volts)).Select(p=>p.Number).ToArray();
            if(probes.Length>0 || entry.Stop==kind || kind=="supply" && entry.ManualVoltageStop)
                result.Add(new(slot,kind,probes,action));
        }
        return result.ToArray();
    }
}
