namespace OBDetektiv.Core;

// Closed list of application-level read requests. No caller-supplied payload or DID.
public enum UdsReadOperation { PartNumber, SoftwareNumber, SoftwareVersion, FaultStatus }
public enum UdsReplyKind { Positive, Negative, Pending, Unrelated, Invalid }
public record UdsReply(UdsReplyKind Kind, string Hex, string Detail, byte? NegativeCode = null);
public record UdsReadResult(string Source, string Operation, string Route, DateTimeOffset CapturedAt,
    string Request, UdsReply Reply, UdsIdentityEvidence? Identity, UdsDtcEvidence? Faults, string Limitation);

public static class UdsRead
{
    public static byte[] Request(UdsReadOperation operation) => operation switch
    {
        UdsReadOperation.PartNumber => [0x22, 0xF1, 0x87],
        UdsReadOperation.SoftwareNumber => [0x22, 0xF1, 0x88],
        UdsReadOperation.SoftwareVersion => [0x22, 0xF1, 0x89],
        UdsReadOperation.FaultStatus => [0x19, 0x02, 0xFF],
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };
    public static UdsReadOperation ParseOperation(string name) => name switch
    {
        "part" => UdsReadOperation.PartNumber, "software" => UdsReadOperation.SoftwareNumber,
        "version" => UdsReadOperation.SoftwareVersion, "faults" => UdsReadOperation.FaultStatus,
        _ => throw new ArgumentException("Operation: part | software | version | faults")
    };
    public static UdsReply Classify(UdsReadOperation operation, ReadOnlySpan<byte> payload)
    {
        var req = Request(operation);
        if (payload.Length == 0 || payload.Length > 4095) return new(UdsReplyKind.Invalid, "", "Ungültige Nutzdatenlänge");
        var hex = Convert.ToHexString(payload);
        if (payload[0] == 0x7F)
        {
            if (payload.Length != 3) return new(UdsReplyKind.Invalid, hex, "Ungültige negative Antwort");
            if (payload[1] != req[0]) return new(UdsReplyKind.Unrelated, hex, "Andere Service-ID");
            var nrc = payload[2];
            return new(nrc == 0x78 ? UdsReplyKind.Pending : UdsReplyKind.Negative, hex, nrc switch
            {
                0x11 => "Service nicht unterstützt", 0x12 => "Subfunktion nicht unterstützt",
                0x21 => "Steuergerät beschäftigt; keine Wiederholung", 0x22 => "Bedingungen nicht erfüllt",
                0x31 => "Anfrage außerhalb des unterstützten Bereichs", 0x33 => "Zugriff verweigert; kein Security Access",
                0x78 => "Antwort steht aus; begrenzt auf finale Antwort warten", _ => $"Negative Antwort 0x{nrc:X2}"
            }, nrc);
        }
        if (payload[0] != req[0] + 0x40) return new(UdsReplyKind.Unrelated, hex, "Andere Antwort-Service-ID");
        if (payload.Length < 3) return new(UdsReplyKind.Invalid, hex, "Verkürzte Antwort");
        if (payload[1] != req[1] || (req[0] == 0x22 && payload[2] != req[2])) return new(UdsReplyKind.Unrelated, hex, "Andere DID/Subfunktion");
        try
        {
            if (operation == UdsReadOperation.FaultStatus) _ = UdsEvidence.Dtcs(hex); else _ = UdsEvidence.Identity(hex);
            return new(UdsReplyKind.Positive, hex, "Passende positive Antwort");
        }
        catch (InvalidDataException ex) { return new(UdsReplyKind.Invalid, hex, ex.Message); }
    }
    public static UdsReadResult Interpret(UdsReadOperation operation, ReadOnlySpan<byte> payload, string source, string route)
    {
        var reply = Classify(operation, payload);
        var positive = reply.Kind == UdsReplyKind.Positive;
        UdsIdentityEvidence? identity = null; UdsDtcEvidence? faults = null;
        if (positive)
        {
            if (operation == UdsReadOperation.FaultStatus) faults = UdsEvidence.Dtcs(reply.Hex) with { Source = source, Limit = "DTC-Formatkennung nicht bestätigt; Rohcode und unterstützte Statusbits. Nur die angefragte Statusmaske wird betrachtet." };
            else identity = UdsEvidence.Identity(reply.Hex) with { Source = source, Limit = "ASCII nur als Vorschau bei druckbaren Bytes; Herstellerkodierung und Feldlänge nicht verifiziert." };
        }
        return new(source, operation.ToString(), route, DateTimeOffset.UtcNow, Convert.ToHexString(Request(operation)), reply, identity, faults,
            "Nur eine Einzelabfrage im aktuellen Diagnosezustand. Keine bestätigte VAG-Modulzuordnung oder DTC-Formatkennung; negative, unvollständige oder fehlende Antwort beweist keine Fehlerfreiheit.");
    }
    public static UdsReadResult Offline(UdsReadOperation operation, string hex)
    {
        if (hex.Length > 16000) throw new InvalidDataException("Nutzdaten zu groß.");
        return Interpret(operation, Convert.FromHexString(string.Concat(hex.Where(c => !char.IsWhiteSpace(c)))), "offline-unverified", "unbekannt");
    }
    public static UdsReadResult Demo(UdsReadOperation operation, string scenario)
    {
        byte[] response = scenario switch
        {
            "positive" => operation switch {
                UdsReadOperation.PartNumber => [0x62,0xF1,0x87,0x44,0x45,0x4D,0x4F],
                UdsReadOperation.SoftwareNumber => [0x62,0xF1,0x88,0x44,0x45,0x4D,0x4F],
                UdsReadOperation.SoftwareVersion => [0x62,0xF1,0x89,0x30,0x30,0x30,0x31],
                UdsReadOperation.FaultStatus => [0x59,0x02,0x0F,0x12,0x34,0x56,0x08],
                _ => throw new ArgumentOutOfRangeException(nameof(operation)) },
            "unsupported" => [0x7F,Request(operation)[0],0x31],
            "pending" => [0x7F,Request(operation)[0],0x78],
            "truncated" => [ (byte)(Request(operation)[0]+0x40), Request(operation)[1] ],
            _ => throw new ArgumentException("Szenario: positive | unsupported | pending | truncated")
        };
        return Interpret(operation, response, "simulation", "synthetic");
    }
}
