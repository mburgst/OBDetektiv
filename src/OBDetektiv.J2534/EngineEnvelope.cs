namespace OBDetektiv.J2534;

// J2534 04.04 delivery envelope, not raw CAN or an ISO-TP reassembler.
// This experiment accepts only successful, normal-addressed 11-bit engine responses.
public static class EngineEnvelope
{
    public static byte[]? Extract(uint protocol, uint rxStatus, uint dataSize, uint extraDataIndex, ReadOnlySpan<byte> data)
    {
        if(protocol!=6 || rxStatus!=0) return null; // status indications are not responses
        if(dataSize<5 || dataSize>4128 || dataSize>(uint)data.Length) return null;
        if(data[0]!=0 || data[1]!=0 || data[2]!=7 || data[3]!=0xE8) return null;
        if(extraDataIndex<5 || extraDataIndex>dataSize) throw new InvalidDataException("Ungültiger ExtraDataIndex der ECU-Antwort; GD101-ABI prüfen.");
        return data[4..(int)extraDataIndex].ToArray();
    }
}
