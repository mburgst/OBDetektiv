namespace OBDetektiv.Core;

// The length used for allocation must be the same one that passed the limit.
// This detects a short read or trailing data, not same-length concurrent edits.
internal static class BoundedSnapshot
{
    internal static byte[] Read(Stream stream, int maxBytes, string sizeError, string changedError, int minBytes = 0)
    {
        long length = stream.Length;
        if (length < minBytes || length > maxBytes) throw new InvalidDataException(sizeError);
        var bytes = new byte[checked((int)length)];
        if (stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false) != bytes.Length ||
            stream.ReadByte() != -1)
            throw new InvalidDataException(changedError);
        return bytes;
    }
}
