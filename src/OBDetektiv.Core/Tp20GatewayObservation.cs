namespace OBDetektiv.Core;

// A previously assembled application response only. No acquisition path for 1A 9F.
// Layout hypothesis restricted to the one observed size and record framing.
public sealed record Tp20GatewayCapture(string Schema,string Source,string VehicleAlias,
    DateTimeOffset CapturedAt,string Origin,string ResponseHex);
public sealed record Tp20Pair(string Label,string CandidateHex,int Offset);
public sealed record Tp20GatewayObservation(string Source,string VehicleAlias,DateTimeOffset CapturedAt,
    string Origin,string State,Tp20Pair[] Pairs)
{
    public const string Schema="autodiag.tp20-gateway-record.v1";
    public bool LiveAllowed => false;
    public string Limit => "Unbestätigtes Vergleichsmuster. Kein Nachweis für Verbau, Erreichbarkeit, Status oder Identität.";
    public static Tp20GatewayObservation Load(string path)=>Parse(ReferenceScans.ReadText(path));

    public static Tp20GatewayObservation Parse(string text)
    {
        var c=Gd101Identity.ReadCapture<Tp20GatewayCapture>(text);
        static bool Label(string? s,int max)=>!string.IsNullOrWhiteSpace(s) && s.Length<=max &&
            s==s.Trim() && !s.Any(char.IsControl);
        if (c.Schema!=Schema || c.Source is not ("simulation" or "manual-unverified") ||
            !Label(c.VehicleAlias,64) || !Label(c.Origin,160) || c.CapturedAt==default ||
            c.CapturedAt>DateTimeOffset.UtcNow.AddMinutes(5))
            throw new InvalidDataException("Ungültige Quelle oder Zeitangabe für Gateway-Vergleich.");
        var kwp=KwpOffline.Decode("identity",0x9F,c.ResponseHex);
        var (state,pairs)=Decode(kwp);
        return new(c.Source,c.VehicleAlias,c.CapturedAt,c.Origin,state,pairs);
    }

    internal static (string State,Tp20Pair[] Pairs) Decode(KwpEvidence kwp)
    {
        static (string,Tp20Pair[]) Result(string state,params Tp20Pair[] pairs)=>(state,pairs);
        if (kwp.Outcome!="positive-option-unverified") return Result(kwp.Outcome);
        var payload=Convert.FromHexString(kwp.Raw);
        if (payload.Length!=152 || payload[0]!=0x5A || payload[1]!=0x9F || payload[2]!=0x91 || payload[^1]!=0xFF)
            return Result("unsupported-format");

        var labels=new HashSet<byte>();
        var candidates=new HashSet<byte>();
        var pairs=new List<Tp20Pair>();
        for (int i=3;i<payload.Length-1;i+=4)
        {
            byte label=payload[i], candidate=payload[i+1];
            if (!labels.Add(label) || !candidates.Add(candidate)) return Result("ambiguous-record");
            if (label is not (0x19 or 0x03 or 0x16)) continue;
            if (candidate is 0 or 0xFF) return Result("unknown-target");
            pairs.Add(new($"{label:X2}",$"{candidate:X2}",i));
        }
        return Result(pairs.Count==3 ? "pattern-unverified" : "partial-pattern",pairs.ToArray());
    }
}
