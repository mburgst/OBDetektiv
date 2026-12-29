namespace OBDetektiv.Core;

public record UdsDtc(string RawCode,string StatusHex,IReadOnlyList<string> SupportedSetFlags,IReadOnlyList<string> SupportedUnsetFlags,string UnsupportedSetBits);
public record UdsDtcEvidence(string Source,string StatusAvailabilityMask,IReadOnlyList<UdsDtc> Records,string Raw,string Limit);
public record UdsIdentityEvidence(string Source,string Identifier,string Name,string RawData,string? PrintableAscii,string Limit);
// Pure parsers: no transport, session changes or ECU addressing.
public static class UdsEvidence
{
    // Do not trim or truncate an identifier before comparing it to the reference.
    internal static string? ExactIdentity(string? text) =>
        text is { Length: > 0 and <= 80 } && text == text.Trim() ? text : null;

    private static readonly string[] Flags=["testFailed","testFailedThisOperationCycle","pendingDtc","confirmedDtc","testNotCompletedSinceLastClear","testFailedSinceLastClear","testNotCompletedThisOperationCycle","warningIndicatorRequested"];
    private static readonly IReadOnlyDictionary<ushort,string> IdentityNames=new Dictionary<ushort,string>{{0xF187,"Manufacturer spare part number"},{0xF188,"Manufacturer ECU software number"},{0xF189,"Manufacturer ECU software version"}};
    private static byte[] Hex(string hex){if(hex.Length>16000)throw new InvalidDataException("UDS-Payload zu groß.");return Convert.FromHexString(string.Concat(hex.Where(c=>!char.IsWhiteSpace(c))));}
    public static UdsDtcEvidence Dtcs(string hex)
    {
        var b=Hex(hex);if(b.Length<3||b[0]!=0x59||b[1]!=0x02||(b.Length-3)%4!=0)throw new InvalidDataException("Erwartet: vollständiger positiver UDS-Payload 59 02, Verfügbarkeitsmaske, 4-Byte-DTC-Datensätze.");
        var list=new List<UdsDtc>();var mask=b[2];var seen=new HashSet<string>();
        for(int i=3;i<b.Length;i+=4){var code=Convert.ToHexString(b.AsSpan(i,3));if(!seen.Add(code))throw new InvalidDataException("Doppelter DTC-Datensatz.");var status=b[i+3];var set=new List<string>();var unset=new List<string>();for(int bit=0;bit<8;bit++){if((mask&(1<<bit))==0)continue;((status&(1<<bit))!=0?set:unset).Add(Flags[bit]);}list.Add(new(code,status.ToString("X2"),set,unset,(status&~mask).ToString("X2")));}
        return new("offline-unverified",mask.ToString("X2"),list,Convert.ToHexString(b),"Keine bestätigte ECU-Identität oder DTC-Formatkennung; 24-Bit-Codes bleiben hexadezimal. Nur unterstützte Statusbits interpretieren. Die ursprüngliche Abfragemaske ist unbekannt; leere Liste beweist keine Fehlerfreiheit.");
    }
    public static UdsIdentityEvidence Identity(string hex)
    {
        var b=Hex(hex);if(b.Length<4||b[0]!=0x62)throw new InvalidDataException("Erwartet: positiver Einzel-DID-Payload 62 DID-MSB DID-LSB Daten.");var did=(ushort)((b[1]<<8)|b[2]);if(!IdentityNames.TryGetValue(did,out var name))throw new InvalidDataException("Nur F187, F188 und F189 als Identitätsfelder unterstützt. Keine VIN/Seriennummern.");var bytes=b.AsSpan(3).ToArray();var ascii=bytes.All(x=>x>=32&&x<=126)?System.Text.Encoding.ASCII.GetString(bytes):null;
        return new("offline-unverified",did.ToString("X4"),name,Convert.ToHexString(bytes),ascii,"Keine automatische ECU-Abfrage; ASCII nur bei druckbaren Bytes als Vorschau. Herstellerkodierung und Feldlänge nicht verifiziert.");
    }
}
