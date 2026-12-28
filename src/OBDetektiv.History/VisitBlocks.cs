using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using OBDetektiv.Core;

namespace OBDetektiv.History;

// Only the archive uses blocks. The current visit stays independently readable.
// Repeated note edits and growing recordings share unchanged bytes within one visit.
internal static class VisitBlocks
{
    private const int BlockSize = 32 * 1024;
    private const int HashSize = SHA256.HashSizeInBytes;
    internal const int MaxIndexBytes = (1 + VisitCodec.MaxBytes / BlockSize) * HashSize;

    public static byte[] Store(SqliteTransaction transaction, string id, ReadOnlySpan<byte> payload)
    {
        using var insert = transaction.Connection!.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO visit_blocks(id, digest, data) VALUES($id, $digest, $data)
            ON CONFLICT(id, digest) DO UPDATE SET data=excluded.data WHERE data <> excluded.data
            """;
        insert.Parameters.AddWithValue("$id", id);
        var digest = insert.Parameters.Add("$digest", SqliteType.Blob);
        var data = insert.Parameters.Add("$data", SqliteType.Blob);

        // Align the first observation after the editable text when possible. This is
        // just a storage optimization. Decoding never depends on JSON field order.
        int prefix = payload.IndexOf(",\"faults\":"u8);
        int next = prefix > 0 ? (prefix - 1) % BlockSize + 1 : BlockSize;
        using var hashes = new MemoryStream();
        while (!payload.IsEmpty)
        {
            var block = payload[..Math.Min(next, payload.Length)];
            byte[] hash = SHA256.HashData(block);
            digest.Value = hash;
            data.Value = block.ToArray();
            insert.ExecuteNonQuery();
            hashes.Write(hash);
            payload = payload[block.Length..];
            next = BlockSize;
        }
        return hashes.ToArray();
    }

    public static byte[] Read(SqliteTransaction transaction, string id, int size, byte[] digest, ReadOnlySpan<byte> hashes)
    {
        if (size is < 1 or > VisitCodec.MaxBytes || hashes.Length is 0 or > MaxIndexBytes ||
            hashes.Length % HashSize != 0) throw Corrupt();

        using var query = transaction.Connection!.CreateCommand();
        query.Transaction = transaction;
        query.CommandText = """
            SELECT data FROM visit_blocks WHERE id=$id AND digest=$digest
            AND typeof(data)='blob' AND length(data) BETWEEN 1 AND $limit
            """;
        query.Parameters.AddWithValue("$id", id);
        query.Parameters.AddWithValue("$limit", BlockSize);
        var key = query.Parameters.Add("$digest", SqliteType.Blob);
        byte[] payload = new byte[size];
        int offset = 0;
        while (!hashes.IsEmpty)
        {
            key.Value = hashes[..HashSize].ToArray();
            if (query.ExecuteScalar() is not byte[] block || block.Length > size - offset) throw Corrupt();
            block.CopyTo(payload, offset);
            offset += block.Length;
            hashes = hashes[HashSize..];
        }
        if (offset != size || !SHA256.HashData(payload).AsSpan().SequenceEqual(digest)) throw Corrupt();
        return payload;
    }

    private static InvalidDataException Corrupt() => new("Der Speicherstand ist beschädigt oder unvollständig.");
}
