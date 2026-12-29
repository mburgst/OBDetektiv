using System.Text;

namespace OBDetektiv.Core;

// Inspect a recorded, isolated dialogue. The module label is the submitter's
// claim. Even an internally consistent response cannot prove the physical ECU.
public sealed record Tp20Observation(string Source, string VehicleAlias, DateTimeOffset CapturedAt,
    string ClaimedAddress, string? Origin, int? DeclaredDestination, string State, string? ObservedTarget,
    string? SetupAnswer, string? Service, string? PartCandidate, string? VersionCandidate, Tp20Report? Dialogue)
{
    public bool LiveAllowed => false;
    public string Limit => "Beobachtung aus einer Datei. Ziel und Kennung sind keine bestätigte Zuordnung zum Q5.";
    public static Tp20Observation Load(string path) => Parse(ReferenceScans.ReadText(path));
    public static Tp20Observation Parse(string text) => Inspect(Gd101Identity.ReadCapture<Tp20Capture>(text));

    public static Tp20Observation Inspect(Tp20Capture c)
    {
        Gd101Tp20.Validate(c);
        Tp20Observation Result(string state, Tp20Report? r=null, string? target=null, string? answer=null,
            string? service=null, string? part=null, string? version=null) =>
            new(c.Source,c.VehicleAlias,c.CapturedAt,c.Address,c.RouteEvidence,c.Destination,state,
                target,answer,service,part,version,r);
        if (c.Frames.Length == 0 || c.Frames[0].Direction != "tx" || c.Frames[0].CanId != 0x200)
            return Result("missing-setup");
        var setup = DiagnosticHex.Parse(c.Frames[0].Hex, 8);
        if (setup.Length != 7 || setup[0] == 0 || setup[1] != 0xC0 || setup[2] != 0 || setup[3] != 0x10 ||
            setup[5] > 7 || setup[6] != 1)
            return Result("missing-setup");
        if (c.Destination != null && c.Destination != setup[0]) return Result("destination-conflict");
        // Preserve the original declaration above. Never store this local inference as a route.
        var r = Gd101Tp20.Review(c with {Destination=setup[0],RouteEvidence=c.RouteEvidence ?? "Aus Aufbau abgeleitet · ungeprüft"});
        if (!r.Disconnected || !r.Closed || r.State=="extra-frames" || r.Reply==null)
            return Result(r.State,r);
        string target = $"{setup[0]:X2}", answer = $"{r.SetupReplyId:X3}";
        if (!r.Complete) return Result(r.State,r,target,answer,"1A 9B");

        // Optional comparison with the 48-byte pattern seen in the published
        // J533 example. Never decode other formats using these offsets.
        var (number,version)=IdentityPattern(r.Reply);
        return number==null ? Result("opaque-record",r,target,answer,"1A 9B")
            : Result("pattern-unverified",r,target,answer,"1A 9B",number,version);
    }

    internal static (string? Part,string? Version) IdentityPattern(KwpEvidence reply)
    {
        var raw = Convert.FromHexString(reply.Raw);
        if (raw.Length==48 && raw[0]==0x5A && raw[1]==0x9B &&
            raw[2..14].All(b=>b is >=65 and <=90 or >=48 and <=57 or 32) &&
            raw[14..18].All(b=>b is >=48 and <=57))
        {
            var part = Encoding.ASCII.GetString(raw,2,12).TrimEnd();
            if (part.Length is >=9 and <=12 && !part.Contains(' ') && part.Any(char.IsAsciiDigit))
                return (part,Encoding.ASCII.GetString(raw,14,4));
        }
        return (null,null);
    }
}
