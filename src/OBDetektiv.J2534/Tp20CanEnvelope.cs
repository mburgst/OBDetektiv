using OBDetektiv.Core;
using System.Buffers.Binary;

namespace OBDetektiv.J2534;

// Offline receive boundary for a future dedicated CAN worker. No device API here.
// Only classical, unflagged CAN with exactly one 11-bit ID and no extra data.
public static class Tp20CanEnvelope
{
    public static Tp20Frame? Extract(uint protocol, uint rxStatus, uint size, uint extraIndex,
        ReadOnlySpan<byte> data, int elapsedUs, int expectedId)
    {
        if (protocol != 5 || rxStatus != 0 || size is < 5 or > 12 || size > data.Length ||
            extraIndex != size || expectedId is < 1 or > 0x7FF || elapsedUs < 0 ||
            BinaryPrimitives.ReadUInt32BigEndian(data) != expectedId)
            return null;
        return new(elapsedUs,"rx",expectedId,Convert.ToHexString(data[4..(int)size]));
    }
}
