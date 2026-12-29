using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using OBDetektiv.Core;

namespace OBDetektiv.History;

public sealed partial class HistoryStore
{
    // The visit owns the profile and start time for every revision. Never infer them from a label.
    private const string ArchivedColumns = """
        v.id, v.vehicle_id, v.started_utc, a.saved_utc, a.revision, a.origin, a.vehicle_label, a.restored_from
        """;

    public IReadOnlyList<VisitIndex> VisitVersions(Guid id, string? profileId)
    {
        if (!File.Exists(DatabasePath)) return [];
        using var connection = Open(create: false);
        int schema = HistorySchema.Version(connection);
        if (schema < HistorySchema.WithVisits) return [];
        string archive = schema < HistorySchema.WithVisitVersions ? "" : $"""
            UNION ALL
            SELECT {ArchivedColumns} FROM visit_versions a JOIN visits v ON v.id=a.id
            WHERE v.id=$id AND v.vehicle_id IS $profile AND a.revision < v.revision
            """;
        using var query = Command(connection, $"""
            SELECT {CurrentColumns(schema)} FROM visits WHERE id=$id AND vehicle_id IS $profile
            {archive}
            ORDER BY revision DESC
            """, ("$id", id.ToString("N")), ("$profile", profileId == null ? null : Key(profileId)));
        return ReadIndices(query);
    }

    public IReadOnlyList<VisitChange> CompareVisitVersions(Guid id, string? profileId, long earlier, long later) =>
        InspectVisitVersions(id, profileId, earlier, later).Summary;

    private (ManeuverRecurrence Report, VisitIndex Anchor) AnalyzeManeuvers(Guid id, string? profileId, bool acrossProfile,
        long? expectedRevision, CancellationToken cancellation, Action<VisitSnapshot> onRecording)
    {
        if (acrossProfile && profileId == null)
            throw new InvalidOperationException("Bitte zuerst ein Fahrzeugprofil wählen.");
        var anchor = LoadVisit(id, profileId, expectedRevision);
        var indices = acrossProfile ? Visits(profileId) : VisitVersions(id, profileId);
        var others = indices.Where(v => v.Id != id || !acrossProfile && v.Revision < anchor.Index.Revision)
            .OrderByDescending(v => v.SavedUtc).ThenByDescending(v => v.Revision).ThenBy(v => v.Id).ToArray();
        var selected = others.Take(ManeuverRecurrence.WindowSize - 1).Append(anchor.Index)
            .OrderBy(v => v.SavedUtc).ThenBy(v => v.Revision).ThenBy(v => v.Id).ToArray();
        int unreadable = 0;
        var report = ManeuverRecurrence.Analyze(anchor.Snapshot, acrossProfile,
            Math.Max(0, others.Length + 1 - ManeuverRecurrence.WindowSize),
            SelectedRecordings(anchor, selected, cancellation), cancellation, onRecording,
            OtherRecordings(anchor.Index, selected, cancellation, () => unreadable++));
        return (report with { UnreadableProfileVersions = unreadable }, anchor.Index);
    }

    // Both streams are scoped to the loaded visit, including when a revision is read lazily.
    internal IEnumerable<(long, VisitSnapshot)> OtherRecordings(VisitIndex anchor,
        IReadOnlyList<VisitIndex> selected, CancellationToken cancellation, Action onUnreadable)
    {
        var used = selected.Select(v => (v.Id, v.Revision)).ToHashSet();
        foreach (var index in ProfileWindow(anchor))
        {
            if (used.Contains((index.Id, index.Revision))) continue;
            cancellation.ThrowIfCancellationRequested();
            StoredVisit stored;
            try { stored = LoadVisit(index.Id, anchor.ProfileId, index.Revision); }
            catch (InvalidDataException)
            {
                // Optional history must not prevent reviewing an intact visit.
                onUnreadable();
                continue;
            }
            yield return (index.Revision, stored.Snapshot);
        }
    }

    internal IEnumerable<(long, VisitSnapshot)> SelectedRecordings(StoredVisit anchor,
        IReadOnlyList<VisitIndex> selected, CancellationToken cancellation)
    {
        foreach (var index in selected)
        {
            cancellation.ThrowIfCancellationRequested();
            var stored = index == anchor.Index ? anchor : LoadVisit(index.Id, anchor.Index.ProfileId, index.Revision);
            yield return (index.Revision, stored.Snapshot);
        }
    }

    private IReadOnlyList<VisitIndex> ProfileWindow(VisitIndex anchor)
    {
        using var connection = Open(create: false);
        int schema = HistorySchema.Version(connection);
        string archive = schema < HistorySchema.WithVisitVersions ? "" : $"""
            UNION ALL
            SELECT {ArchivedColumns} FROM visit_versions a JOIN visits v ON v.id=a.id
            WHERE v.vehicle_id=$profile AND a.origin=$origin AND a.vehicle_label=$vehicle AND a.revision < v.revision
            """;
        using var query = Command(connection, $"""
            SELECT {CurrentColumns(schema)} FROM visits
            WHERE vehicle_id=$profile AND origin=$origin AND vehicle_label=$vehicle
            {archive}
            ORDER BY saved_utc DESC, revision DESC, id LIMIT $limit
            """, ("$profile", anchor.ProfileId), ("$origin", anchor.Origin.ToString()),
            ("$vehicle", anchor.Vehicle), ("$limit", ManeuverRecurrence.WindowSize));
        return ReadIndices(query);
    }

    public VisitComparison InspectVisitVersions(Guid id, string? profileId, long earlier, long later,
        VisitTimeBasis basis = VisitTimeBasis.Elapsed)
    {
        if (earlier < 1 || earlier >= later)
            throw new InvalidOperationException("Bitte zwei unterschiedliche Stände in aufsteigender Reihenfolge auswählen.");
        // Exact revision numbers stay valid even if another window appends a new version.
        var left = LoadVisit(id, profileId, earlier);
        var right = LoadVisit(id, profileId, later);
        return VisitComparison.Inspect(left.Snapshot, right.Snapshot, basis);
    }

    // Only an archived, validated snapshot of this exact visit can become the new current state.
    public StoredVisit RestoreVisitVersion(Guid id, string? profileId, long revision, long expectedRevision)
    {
        if (revision < 1 || revision >= expectedRevision)
            throw new InvalidOperationException("Bitte einen früheren Speicherstand auswählen.");
        using var connection = Open(create: false);
        using var transaction = connection.BeginTransaction();
        if (HistorySchema.Version(connection, transaction) < HistorySchema.WithVisitVersions)
            throw new InvalidDataException("Noch keine früheren Speicherstände vorhanden.");
        var source = ReadVersion(transaction, id, profileId, revision);
        var snapshot = DecodeVisit(source.Index, source.Payload).Snapshot;
        var index = WriteVisit(transaction, snapshot, source.Payload, expectedRevision, revision);
        transaction.Commit();
        return new(index, snapshot);
    }

    private static (VisitIndex Index, byte[] Payload) ReadVersion(SqliteTransaction transaction, Guid id, string? profileId, long revision)
    {
        string key = id.ToString("N");
        using var query = Command(transaction.Connection!, $"""
            SELECT {ArchivedColumns}, a.size, a.digest, a.blocks
            FROM visit_versions a JOIN visits v ON v.id=a.id
            WHERE v.id=$id AND v.vehicle_id IS $profile AND a.revision=$revision AND a.revision < v.revision
              AND a.size BETWEEN 1 AND $limit AND typeof(a.digest)='blob' AND length(a.digest)=32
              AND typeof(a.blocks)='blob' AND length(a.blocks) BETWEEN 32 AND $maxBytes
            """, ("$id", key), ("$profile", profileId == null ? null : Key(profileId)), ("$revision", revision),
            ("$limit", VisitCodec.MaxBytes), ("$maxBytes", VisitBlocks.MaxIndexBytes));
        query.Transaction = transaction;
        using var reader = query.ExecuteReader();
        if (!reader.Read()) throw new InvalidDataException("Kein lesbarer Speicherstand für diesen Termin gefunden.");
        var index = ReadIndex(reader);
        int size = reader.GetInt32(8);
        var digest = reader.GetFieldValue<byte[]>(9);
        var blocks = reader.GetFieldValue<byte[]>(10);
        reader.Close();
        return (index, VisitBlocks.Read(transaction, key, size, digest, blocks));
    }

    private static void ArchiveCurrent(SqliteTransaction transaction, Guid id, string? profileId, long expectedRevision)
    {
        var (index, bytes) = ReadCurrent(transaction, HistorySchema.WithVisitVersions, id, profileId, expectedRevision)
            ?? throw VisitConflict();
        string key = id.ToString("N");
        byte[] blocks = VisitBlocks.Store(transaction, key, bytes);
        using var insert = Command(transaction.Connection!, """
            INSERT INTO visit_versions(id, revision, saved_utc, origin, vehicle_label, restored_from, size, digest, blocks)
            VALUES($id, $revision, $saved, $origin, $label, $source, $size, $digest, $blocks)
            """, ("$id", key), ("$revision", index.Revision), ("$saved", Utc(index.SavedUtc)),
            ("$origin", index.Origin.ToString()), ("$label", index.Vehicle), ("$source", index.RestoredFrom),
            ("$size", bytes.Length), ("$digest", SHA256.HashData(bytes)), ("$blocks", blocks));
        insert.Transaction = transaction;
        insert.ExecuteNonQuery();
    }
}
