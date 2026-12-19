using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace OBDetektiv.Core;

// A local data definition is not a transport route or permission to send a request.
public record EcuFingerprint(string Module, string PartNumber, string SoftwareVersion, string Protocol);
public record SignalDefinition(string Id, string Label, string Unit, EcuFingerprint Ecu,
    string ResponsePrefixHex, int PayloadBytes, int Offset, int Width, string ByteOrder,
    bool Signed, double Factor, double Bias, int? Bit, string Provenance, string Validation);
public record DefinitionCatalog(string Schema, IReadOnlyList<SignalDefinition> Signals);
public record DecodedSignal(string Source, string DefinitionId, EcuFingerprint Ecu, double? Value,
    string Unit, string Quality, string RawHex, string Provenance);

public sealed record DefinitionProfile(EcuFingerprint Ecu,string Source,IReadOnlyList<string> SignalIds);
public sealed record DefinitionProfileReview(string Schema,IReadOnlyList<DefinitionProfile> Profiles,string Limitation);

public static class MeasurementDefinitions
{
    public const int MaxBytes=256_000;
    public static DefinitionCatalog Load(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>MaxBytes)throw new InvalidDataException("Definitionsdatei zu groß.");
        var buffer=new byte[checked((int)stream.Length)+1];int n=stream.ReadAtLeast(buffer,buffer.Length,false);
        if(n!=buffer.Length-1)throw new InvalidDataException("Dateigröße während des Lesens verändert.");
        try{return Parse(new UTF8Encoding(false,true).GetString(buffer,0,n).TrimStart('\uFEFF'));}
        catch(DecoderFallbackException ex){throw new InvalidDataException("Ungültiges UTF-8.",ex);}
    }
    public static DefinitionCatalog Parse(string text)
    {
        if(text is null||Encoding.UTF8.GetByteCount(text)>MaxBytes)throw new InvalidDataException("Definitionsdatei fehlt oder ist zu groß.");
        try{
            using var doc=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=12});
            static void Fields(JsonElement item,string[] expected){
                if(item.ValueKind!=JsonValueKind.Object||!item.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(expected.Order(StringComparer.Ordinal)))
                    throw new InvalidDataException("Unbekannte, doppelte oder fehlende Definitionsfelder.");
            }
            var root=doc.RootElement;Fields(root,["schema","signals"]);
            var signals=root.GetProperty("signals");
            if(signals.ValueKind!=JsonValueKind.Array||signals.GetArrayLength() is <1 or >256)throw new InvalidDataException("Ungültige Definitionsliste.");
            foreach(var item in signals.EnumerateArray()){
                Fields(item,["id","label","unit","ecu","responsePrefixHex","payloadBytes","offset","width","byteOrder","signed","factor","bias","bit","provenance","validation"]);
                Fields(item.GetProperty("ecu"),["module","partNumber","softwareVersion","protocol"]);
            }
            var options=new JsonSerializerOptions(ReportJson.Options){PropertyNameCaseInsensitive=false,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
            var catalog=root.Deserialize<DefinitionCatalog>(options)??throw new InvalidDataException("Leere Definitionsdatei.");
            Validate(catalog);return catalog;
        }catch(JsonException ex){throw new InvalidDataException("Ungültiges Definitions-JSON.",ex);}
    }
    public static DefinitionProfileReview Profiles(DefinitionCatalog catalog,EcuFingerprint? identity=null)
    {
        Validate(catalog);
        if(identity is not null&&!Fingerprint(identity))throw new InvalidDataException("Ungültiger ECU-Fingerprint.");
        var profiles=catalog.Signals.Where(d=>identity is null||d.Ecu==identity)
            .GroupBy(d=>d.Ecu).OrderBy(g=>g.Key.Module,StringComparer.Ordinal).ThenBy(g=>g.Key.PartNumber,StringComparer.Ordinal)
            .ThenBy(g=>g.Key.SoftwareVersion,StringComparer.Ordinal).ThenBy(g=>g.Key.Protocol,StringComparer.Ordinal)
            .Select(g=>new DefinitionProfile(g.Key,g.Key.Protocol=="synthetic"?"simulation":"manual-unverified",g.Select(d=>d.Id).Order(StringComparer.Ordinal).ToArray())).ToArray();
        return new("autodiag.definition-profiles.v1",profiles,"Nur exakt passende lokale Definitionskandidaten; kein unscharfer Abgleich, keine bestätigte Identität, keine Live-Freigabe oder ECU-Anfrage.");
    }
    private static bool Text(string? s, int max=200) => !string.IsNullOrWhiteSpace(s) && s.Length<=max && !s.Any(char.IsControl);
    private static bool Fingerprint(EcuFingerprint? e) => e is not null && Text(e.Module,20) && Text(e.PartNumber) && Text(e.SoftwareVersion) && e.Protocol is "synthetic" or "uds" or "kwp2000";
    public static void Validate(DefinitionCatalog c)
    {
        if(c is null||c.Schema!="autodiag.definitions.v1" || c.Signals is null || c.Signals.Count is <1 or >256) throw new InvalidDataException("Ungültiger Definitionskatalog.");
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var d in c.Signals)
        {
            if(d is null || !Text(d.Id,80) || !ids.Add(d.Id) || !Text(d.Label) || !Text(d.Unit,30) || !Fingerprint(d.Ecu) || !Text(d.Provenance,1000)
               || d.Validation is not ("synthetic" or "unverified") || (d.Validation=="synthetic")!=(d.Ecu.Protocol=="synthetic")
               || d.PayloadBytes is <1 or >4095 || d.Width is <1 or >4 || d.Offset<0 || d.Offset>d.PayloadBytes-d.Width
               || d.ByteOrder is not ("big" or "little") || !double.IsFinite(d.Factor) || d.Factor==0 || !double.IsFinite(d.Bias)
               || (d.Bit is int bit && (bit<0 || bit>=d.Width*8 || d.Signed || d.Factor!=1 || d.Bias!=0)))
                throw new InvalidDataException("Ungültige oder doppelte Messwertdefinition.");
            var prefix=Hex(d.ResponsePrefixHex);
            if(prefix.Length>d.Offset || (d.Ecu.Protocol=="uds" && (prefix.Length!=3 || prefix[0]!=0x62)))
                throw new InvalidDataException("Antwortpräfix und Feldposition passen nicht; nur UDS 62 + DID für UDS-Definitionen.");
        }
    }
    private static byte[] Hex(string? value)
    {
        if(value is null || value.Length>16000) throw new InvalidDataException("Ungültiges Hexfeld.");
        var s=string.Concat(value.Where(c=>!char.IsWhiteSpace(c)));
        if(s.Length==0 || s.Length%2!=0 || !s.All(Uri.IsHexDigit)) throw new InvalidDataException("Ungültiges Hexfeld.");
        return Convert.FromHexString(s);
    }
    public static DecodedSignal Decode(DefinitionCatalog c, string id, EcuFingerprint identity, string response)
    {
        Validate(c);
        var d=c.Signals.SingleOrDefault(x=>x.Id==id)??throw new InvalidDataException("Messwertdefinition nicht gefunden.");
        return DecodeValidated(d,identity,Hex(response));
    }

    // For batch reviews, validate the entire catalog once before resolving any definition.
    internal static DecodedSignal DecodeValidated(SignalDefinition d, EcuFingerprint identity, byte[] bytes)
    {
        DecodedSignal Result(double? n,string q)=>new(d.Validation=="synthetic"?"simulation":"manual-unverified",d.Id,identity,n,d.Unit,q,Convert.ToHexString(bytes),d.Provenance);
        if(identity!=d.Ecu) return Result(null,"identity-mismatch");
        if(bytes.Length!=d.PayloadBytes || !bytes.AsSpan().StartsWith(Hex(d.ResponsePrefixHex))) return Result(null,"response-mismatch");
        ulong value=0;
        for(int i=0;i<d.Width;i++) value=(value<<8)|bytes[d.Offset+(d.ByteOrder=="big"?i:d.Width-1-i)];
        double number;
        if(d.Bit is int bit) number=(value>>bit)&1;
        else if(d.Signed && (value&(1UL<<(d.Width*8-1)))!=0) number=(long)value-(1L<<(d.Width*8));
        else number=value;
        number=number*d.Factor+d.Bias;
        return double.IsFinite(number)?Result(number,d.Validation=="synthetic"?"synthetic":"unverified-definition"):Result(null,"numeric-overflow");
    }
}
