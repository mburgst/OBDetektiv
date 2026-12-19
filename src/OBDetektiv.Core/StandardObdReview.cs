namespace OBDetektiv.Core;

public record MonitorObservation(string Id, string Name, bool Supported, bool IncompleteBit, string State);
public record ReadinessObservation(string Source, string IgnitionType, bool MilRequested, int ReportedDtcCount,
    IReadOnlyList<MonitorObservation> Monitors, string Raw, IReadOnlyList<string> Notes);
public record StandardDtcGroup(string Mode, string Meaning, string State, IReadOnlyList<string>? Codes, string? Raw, string? Detail);
public record StandardDtcMembership(string Code, bool? Confirmed, bool? Pending, bool? Permanent);
public record StandardObdCheck(string Code, string Area, string Evidence, string NextCheck);
public record StandardObdAssessment(string Schema, string Source, ReadinessObservation? Readiness, string ReadinessState,
    string? ReadinessDetail, IReadOnlyList<StandardDtcGroup> Groups, IReadOnlyList<StandardDtcMembership> Membership,
    IReadOnlyList<StandardObdCheck> Checks, IReadOnlyList<string> Notes);

// Only offline application payloads for a single nominal responder, no CAN headers/padding.
public static class StandardObdReview
{
    private static byte[] Hex(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096) throw new InvalidDataException("Hex-Nutzdaten fehlen oder sind zu groß.");
        try { return Convert.FromHexString(string.Concat(text.Where(c => !char.IsWhiteSpace(c)))); }
        catch (FormatException ex) { throw new InvalidDataException("Ungültige Hex-Nutzdaten.", ex); }
    }
    public static ReadinessObservation DecodeReadiness(string hex)
    {
        var p = Hex(hex);
        if (p.Length != 6 || p[0] != 0x41 || p[1] != 0x01)
            throw new InvalidDataException("Genau eine positive Mode-01/PID-01-Antwort mit vier Datenbytes erwartet.");
        int a=p[2], b=p[3], c=p[4], d=p[5];
        bool diesel=(b&8)!=0;
        var monitors=new List<MonitorObservation>();
        var notes=new List<string>();
        void Add(string id,string name,int supported,int incomplete,int bit)
        {
            bool s=(supported&(1<<bit))!=0, i=(incomplete&(1<<bit))!=0;
            monitors.Add(new(id,name,s,i,!s?(i?"inconsistent-bits":"not-supported"):i?"incomplete":"complete"));
        }
        Add("misfire","Verbrennungsaussetzer",b,b>>4,0);
        Add("fuel","Kraftstoffsystem",b,b>>4,1);
        Add("components","Komponentenüberwachung",b,b>>4,2);
        (int Bit,string Id,string Name)[] layout=diesel ?
            [(0,"nmhc","NMHC-Katalysator"),(1,"nox","NOx-Nachbehandlung"),(3,"boost","Ladedrucküberwachung"),(5,"exhaust-sensor","Abgassensor"),(6,"pm","Partikelfilterüberwachung"),(7,"egr-vvt","AGR / VVT")] :
            [(0,"catalyst","Katalysator"),(1,"heated-catalyst","Katalysatorheizung"),(2,"evap","Tankentlüftung"),(3,"secondary-air","Sekundärluft"),(5,"oxygen","Sauerstoffsensor"),(6,"oxygen-heater","Sauerstoffsensorheizung"),(7,"egr-vvt","AGR / VVT")];
        int used=0;
        foreach(var m in layout){Add(m.Id,m.Name,c,d,m.Bit);used|=1<<m.Bit;}
        // Reserved/revision-dependent bits are intentionally opaque, never claimed to be a monitor.
        if((b&128)!=0 || ((c|d)&(~used&255))!=0)notes.Add("Reservierte bzw. nicht interpretierte Bits gesetzt; Rohdaten und passende Standardrevision prüfen.");
        if(monitors.Any(m=>m.State=="inconsistent-bits"))notes.Add("Nicht unterstützter Monitor mit gesetztem Unvollständig-Bit; Zuordnung prüfen.");
        notes.Add("Nur gemeldeter Status seit dem letzten Löschen der DTCs. Kein Nachweis der mechanischen Funktion, Abgasuntersuchung oder Straßenzulässigkeit.");
        return new("offline-unverified",diesel?"compression":"spark",(a&128)!=0,a&127,monitors.AsReadOnly(),Convert.ToHexString(p),notes.AsReadOnly());
    }
    public static StandardDtcGroup DecodeGroup(string mode,string? hex)
    {
        (byte positive,byte request,string meaning)=mode switch {
            "03" => ((byte)0x43,(byte)0x03,"confirmed"),
            "07" => ((byte)0x47,(byte)0x07,"pending"),
            "0A" => ((byte)0x4A,(byte)0x0A,"permanent"),
            _=>throw new InvalidDataException("Nur 03, 07 und 0A werden offline ausgewertet.")};
        if(string.IsNullOrWhiteSpace(hex))return new(mode,meaning,"not-provided",null,null,null);
        try {
            var p=Hex(hex);string raw=Convert.ToHexString(p);
            if(p.Length==3&&p[0]==0x7F&&p[1]==request)
                return new(mode,meaning,p[2]==0x78?"pending-response":"negative-response",null,raw,$"NRC {p[2]:X2}");
            if(p.Length<2||p[0]!=positive||p.Length!=2+2*p[1])throw new InvalidDataException("Antwortdienst oder DTC-Anzahl passt nicht zur CAN-ISO-TP-Nutzdatenlänge.");
            var codes=new List<string>();var seen=new HashSet<string>(StringComparer.Ordinal);
            for(int i=2;i<p.Length;i+=2){if(p[i]==0&&p[i+1]==0)throw new InvalidDataException("Null-DTC innerhalb der angegebenen Anzahl.");var code=ObdFaults.Decode(p[i],p[i+1]);if(!seen.Add(code))throw new InvalidDataException("Doppelter DTC in einer Antwort.");codes.Add(code);}
            return new(mode,meaning,"positive-response",codes.AsReadOnly(),raw,null);
        }catch(InvalidDataException ex){return new(mode,meaning,"invalid-response",null,null,ex.Message);}
    }
    public static StandardObdAssessment Analyze(string? readiness,string? confirmed,string? pending,string? permanent)
    {
        ReadinessObservation? r=null;string state="not-provided";string? detail=null;
        if(!string.IsNullOrWhiteSpace(readiness))try{
            var p=Hex(readiness);
            if(p.Length==3&&p[0]==0x7F&&p[1]==0x01){state=p[2]==0x78?"pending-response":"negative-response";detail=$"NRC {p[2]:X2}";}
            else {r=DecodeReadiness(readiness);state="positive-response";}
        }catch(InvalidDataException ex){state="invalid-response";detail=ex.Message;}
        var groups=new[]{DecodeGroup("03",confirmed),DecodeGroup("07",pending),DecodeGroup("0A",permanent)};
        var membership=groups.Where(g=>g.Codes!=null).SelectMany(g=>g.Codes!).Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal)
            .Select(code=>new StandardDtcMembership(code,groups[0].Codes?.Contains(code),groups[1].Codes?.Contains(code),groups[2].Codes?.Contains(code))).ToArray();
        var notes=new List<string>{"Manuell zugeordnete Nutzdaten; gleicher Antwortgeber und vergleichbarer Aufnahmezeitpunkt müssen separat bestätigt werden.","Nicht gelieferte, negative oder ungültige Antworten ergeben unbekannte Mitgliedschaften, nicht fehlerfreie Gruppen.","Permanent gemeldete DTCs sind kein Beweis für einen aktuell fortbestehenden Defekt. Keine automatische Löschung, keine Reparatur- oder AU-Freigabe."};
        var checks=membership.Select(m=>{
            var hint=FaultCases.Hint(m.Code);
            string evidence=m.Confirmed==true?"confirmed-reported":m.Pending==true?"pending-reported":"permanent-reported";
            string context=evidence switch{
                "pending-reported"=>"Ausstehender DTC: Wiederholbarkeit und Bedingungen dokumentieren. ",
                "permanent-reported"=>"Permanenter DTC: aktuellen Zustand unabhängig prüfen; historische Speicherung möglich. ",
                _=>"Bestätigt gemeldeter DTC: aktueller Fehlerzustand separat prüfen. "};
            return new StandardObdCheck(m.Code,hint.Area,evidence,context+hint.Check);
        }).ToArray();
        if(r!=null&&groups[0].Codes!=null&&r.ReportedDtcCount!=groups[0].Codes!.Count)notes.Add("Gemeldete Anzahl und Mode-03-Liste weichen ab; Erfassungszeit, Antwortgeber und Vollständigkeit prüfen.");
        return new("autodiag.standard-obd-review.v1","offline-unverified",r,state,detail,groups,membership,checks,notes.AsReadOnly());
    }
}
