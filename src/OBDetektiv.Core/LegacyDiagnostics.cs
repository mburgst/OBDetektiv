namespace OBDetektiv.Core;

// Offline evidence only. No transport, route discovery or request generation.
public static class DiagnosticHex
{
    public static byte[] Parse(string hex, int maxBytes)
    {
        if (hex is null || hex.Length > maxBytes * 3 + 32) throw new InvalidDataException("Hex-Eingabe zu groß oder fehlt.");
        var compact = string.Concat(hex.Where(c => !char.IsWhiteSpace(c)));
        if (compact.Length == 0 || compact.Length > maxBytes * 2 || compact.Length % 2 != 0 || !compact.All(Uri.IsHexDigit))
            throw new InvalidDataException("Ungültige Hex-Nutzdaten.");
        return Convert.FromHexString(compact);
    }
}
public record KwpEvidence(string Source, string Outcome, string Service, int Identifier, string Raw, string? RecordHex, int? NegativeCode, string Limitation);
public static class KwpOffline
{
    public static KwpEvidence Decode(string service, int identifier, string hex)
    {
        byte sid = service switch { "local" => 0x21, "identity" => 0x1A, _ => throw new ArgumentException("Service: local | identity") };
        if (identifier is < 0 or > 255) throw new ArgumentOutOfRangeException(nameof(identifier));
        var payload = DiagnosticHex.Parse(hex, 4095);
        KwpEvidence Result(string outcome, string? record = null, int? nrc = null) => new("offline-unverified", outcome, service, identifier,
            Convert.ToHexString(payload), record, nrc, "Nur Anwendungsdaten; ECU, Transport und herstellerspezifische Record-Kodierung nicht bestätigt. Keine Live-Anfrage.");
        if (payload[0] == 0x7F)
        {
            if (payload.Length != 3) return Result("invalid");
            if (payload[1] != sid) return Result("unrelated");
            return Result(payload[2] == 0x78 ? "pending" : "negative", nrc: payload[2]);
        }
        if (payload[0] != sid + 0x40) return Result("unrelated");
        if (payload.Length < 2) return Result("invalid");
        // Unlike 0x21, generic 0x1A need not echo the requested option.
        if (sid == 0x1A) return Result("positive-option-unverified", Convert.ToHexString(payload.AsSpan(1)));
        if (payload[1] != identifier) return Result("unrelated");
        if (payload.Length < 3) return Result("invalid");
        return Result("positive", Convert.ToHexString(payload.AsSpan(2)));
    }
}

public record Tp20Evidence(string Source, string Outcome, int FrameCount, int? DeclaredLength, int? NextSequence, string? PayloadHex, string Detail);
public static class Tp20Offline
{
    // One manually selected directional message, starting with its first data frame.
    // No CAN IDs, channel setup, ACK handling, timing or transmission are inferred.
    public static Tp20Evidence Decode(string lines)
    {
        if (lines is null || lines.Length > 32768) throw new InvalidDataException("TP2.0-Eingabe zu groß oder fehlt.");
        var frames = lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (frames.Length is < 1 or > 1024) throw new InvalidDataException("Ungültige Anzahl Datenframes.");
        var bytes = new List<byte>(); int? length = null; int? next = null;
        Tp20Evidence Result(string outcome, int count, string detail, string? payload = null) => new("offline-unverified", outcome, count, length, next, payload, detail);
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = DiagnosticHex.Parse(frames[i], 8);
            int opcode = frame[0] >> 4, seq = frame[0] & 15;
            if (opcode > 3) return Result("unsupported-control-frame", i + 1, "Nur Datenframes einer Richtung, keine ACK-/Steuerframes.");
            if (next is int expected && seq != expected) return Result("sequence-error", i + 1, "Sequenzlücke, Wiederholung oder falsche Reihenfolge.");
            next = (seq + 1) & 15;
            int offset = 1;
            if (i == 0)
            {
                if (frame.Length < 4) return Result("invalid", i + 1, "Erster Frame ohne Längenfeld oder Nutzdaten.");
                length = (frame[1] << 8) | frame[2]; offset = 3;
                if (length is < 1 or > 4095) return Result("invalid", i + 1, "Länge außerhalb des unterstützten Offline-Bereichs.");
            }
            if (frame.Length <= offset) return Result("invalid", i + 1, "Leeres Datensegment.");
            bytes.AddRange(frame[offset..]);
            if (bytes.Count > length.GetValueOrDefault()) return Result("length-error", i + 1, "Mehr Nutzdaten als angekündigt.");
            bool last = (opcode & 1) != 0;
            if (last)
            {
                if (bytes.Count != length || i != frames.Length - 1) return Result("length-error", i + 1, "Abschluss vor Soll-Länge oder weitere Frames nach Ende.");
                return Result("assembled", i + 1, "Nutzdaten rekonstruiert; ACK, Zeitverhalten, Kanalzuordnung und Echtheit nicht geprüft.", Convert.ToHexString(bytes.ToArray()));
            }
            if (bytes.Count == length) return Result("length-error", i + 1, "Soll-Länge erreicht, aber Abschluss fehlt.");
        }
        return Result("incomplete", frames.Length, "Aufzeichnung endet vor dem Abschluss.");
    }
    public static Tp20Evidence Load(string path)
    {
        if (new FileInfo(path).Length > 32768) throw new InvalidDataException("Datei zu groß.");
        return Decode(File.ReadAllText(path));
    }
}

public record FreezeFrameEvidence(string Source, string Outcome, int Pid, int Frame, string Raw, string? TriggerCode, Measurement? Measurement, int? NegativeCode, string Limitation);
public static class FreezeFrameOffline
{
    // Accept exactly one reassembled Mode-02 response, for one expected PID/frame.
    public static FreezeFrameEvidence Decode(int pid, int frame, string hex)
    {
        if (pid is < 0 or > 255 || frame is < 0 or > 255) throw new ArgumentOutOfRangeException(nameof(pid));
        var definition = ObdMode01.Pids.SingleOrDefault(p => p.Id == pid);
        if (pid != 2 && definition is null) throw new ArgumentException("PID nicht im Offline-Katalog.");
        var payload = DiagnosticHex.Parse(hex, 64);
        FreezeFrameEvidence Result(string outcome, string? code = null, Measurement? value = null, int? nrc = null) => new("offline-unverified", outcome, pid, frame,
            Convert.ToHexString(payload), code, value, nrc, "Ein gespeicherter Momentwert, kein Live-Wert; Herkunft, Erfassungszeit und gemeinsame Zuordnung mehrerer Antworten nicht verifiziert.");
        if (payload[0] == 0x7F)
        {
            if (payload.Length != 3) return Result("invalid");
            if (payload[1] != 2) return Result("unrelated");
            return Result(payload[2] == 0x78 ? "pending" : "negative", nrc: payload[2]);
        }
        if (payload[0] != 0x42) return Result("unrelated");
        if (payload.Length < 3) return Result("invalid");
        if (payload[1] != pid || payload[2] != frame) return Result("unrelated");
        if (payload.Length != 3 + (pid == 2 ? 2 : definition!.Bytes)) return Result("invalid");
        if (pid == 2) return payload[3] == 0 && payload[4] == 0 ? Result("no-stored-frame-indicated") : Result("positive", ObdFaults.Decode(payload[3], payload[4]));
        var normalized = new byte[payload.Length - 1]; normalized[0] = 0x41; normalized[1] = (byte)pid;
        payload.AsSpan(3).CopyTo(normalized.AsSpan(2));
        return Result("positive", value: ObdMode01.Decode(definition!, normalized) with { Quality = "offline-unverified", Raw = Convert.ToHexString(payload) });
    }
}
