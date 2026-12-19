using OBDetektiv.Core;
namespace OBDetektiv.J2534;

public record RouteEvidence(string Schema, string Source, string Route, DateTimeOffset CapturedAt,
    string Outcome, string? ResponseHex, IReadOnlyList<string> SupportedPids, string Detail, RouteTimeline? Timeline = null);

// A single standard PID 00 reply is evidence of this route only, not an OEM module identity.
public static class RouteCheck
{
    public static RouteEvidence Interpret(byte[]? payload, string source)
    {
        if(source is not ("offline-unverified" or "obd-route-experimental")) throw new ArgumentException("Unknown source.");
        string? hex=payload is null?null:Convert.ToHexString(payload);
        RouteEvidence Result(string outcome,string detail,IReadOnlyList<string>? pids=null)=>
            new("autodiag.route.v1",source,"11-bit ISO15765 500 kbit/s, 7E0/7E8",DateTimeOffset.UtcNow,outcome,hex,pids??[],detail);
        if(payload is null)return Result("no-final-response","Keine finale Antwort innerhalb des lokalen Zeitlimits. Kein Nachweis eines ECU-Defekts.");
        if(payload.Length==3&&payload[0]==0x7F&&payload[1]==1)
            return Result(payload[2]==0x78?"pending":"negative",$"NRC 0x{payload[2]:X2}; keine positive PID-Bitmap.");
        if(payload.Length!=6||payload[0]!=0x41||payload[1]!=0)return Result("invalid","Keine gültige PID-00-Bitmap.");
        var supported=Enumerable.Range(1,32).Where(p=>ObdMode01.Supports(0,payload,(byte)p)).Select(p=>p.ToString("X2")).ToArray();
        return Result("positive","Standard-OBD-Route antwortet. Keine Aussage über VAG-Moduladresse, GRA oder Fehlerfreiheit.",supported);
    }
    public static bool IsPositive(RouteEvidence evidence)=>evidence.Schema=="autodiag.route.v1"&&evidence.Source=="obd-route-experimental"&&evidence.Outcome=="positive"&&evidence.ResponseHex is {Length:12} hex&&hex.All(Uri.IsHexDigit)&&Interpret(Convert.FromHexString(hex),"offline-unverified").Outcome=="positive";
}
