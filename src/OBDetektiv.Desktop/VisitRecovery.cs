using OBDetektiv.History;

namespace OBDetektiv.Desktop;

// One exclusively held file per window, independent of the database and its backups.
// A process exit releases the lock. Only a completed window close removes the marker.
internal sealed class VisitRecovery(string directory) : IDisposable
{
    private const int GuidSize = 16;
    private FileStream? _interrupted;
    private FileStream? _current;
    private Guid _tracked;

    public VisitIndex? FindInterrupted(HistoryStore history)
    {
        if (!Directory.Exists(directory)) return null;
        VisitIndex? latest = null;
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.run").OrderByDescending(f => f.LastWriteTimeUtc))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), "N", out _) ||
                file.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;

            FileStream stream;
            try { stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.None); }
            catch (IOException) { continue; } // Still in use or already removed by another window.
            try { latest ??= ReadMarker(stream, history); }
            catch
            {
                stream.Dispose(); // A transient database failure must not consume the offer.
                throw;
            }

            // Keep only the newest usable marker locked until the user decides.
            if (latest != null && _interrupted == null) _interrupted = stream;
            else Retire(stream);
        }
        return latest;
    }

    private static VisitIndex? ReadMarker(FileStream stream, HistoryStore history)
    {
        if (stream.Length != 2 * GuidSize) return null;
        Span<byte> ids = stackalloc byte[2 * GuidSize];
        stream.ReadExactly(ids);
        var visit = new Guid(ids[..GuidSize]);
        var profile = new Guid(ids[GuidSize..]);
        return history.Visits(profile == Guid.Empty ? null : profile.ToString("N")).FirstOrDefault(v => v.Id == visit);
    }

    public void Track(VisitIndex index)
    {
        if (_tracked == index.Id) return;
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{Guid.NewGuid():N}.run");
        var next = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            next.Write(index.Id.ToByteArray());
            next.Write((index.ProfileId == null ? Guid.Empty : Guid.ParseExact(index.ProfileId, "N")).ToByteArray());
            next.Flush();
        }
        catch
        {
            Retire(next);
            throw;
        }

        // Publish the new reference before retiring the previous one.
        Retire(_current);
        _current = next;
        _tracked = index.Id;
    }

    public void Dismiss()
    {
        Retire(_interrupted);
        _interrupted = null;
    }

    public void Dispose()
    {
        Dismiss();
        Retire(_current);
        _current = null;
    }

    private static void Retire(FileStream? stream)
    {
        if (stream == null) return;
        try
        {
            // Invalidate our own marker before releasing the lock, even if deletion later fails.
            using (stream)
                if (stream.CanWrite) stream.SetLength(0);
            File.Delete(stream.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
