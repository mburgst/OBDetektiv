using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using OBDetektiv.Core;

namespace OBDetektiv.History;

public sealed partial class HistoryStore
{
    private readonly record struct CheckKey(int Frame, string Metric, bool Higher, string Cause);
    private sealed record CheckEdit(string ReviewId, int Number, string Cause, ManeuverCheckResult? Result,
        TelemetryRecording? Control);

    public ManeuverRecurrence ReviewVisitManeuvers(Guid id, string? profileId, bool acrossProfile = false,
        long? expectedRevision = null, CancellationToken cancellation = default) =>
        Review(id, profileId, acrossProfile, expectedRevision, null, cancellation);

    public ManeuverRecurrence SetManeuverCheck(Guid id, string? profileId, bool acrossProfile,
        string reviewId, int number, string cause, CheckOutcome? outcome, string note = "",
        CancellationToken cancellation = default, TelemetryRecording? control = null)
    {
        if (outcome == null && control != null)
            throw new InvalidDataException("Beim Zurücksetzen ist keine Kontrollmessung möglich.");
        if (outcome == null && note.Length != 0)
            throw new InvalidDataException("Beim Zurücksetzen ist keine Notiz möglich.");
        var result = outcome is { } value ? new ManeuverCheckResult(value, note.Trim(), DateTimeOffset.UtcNow) : null;
        result?.Validate();
        return Review(id, profileId, acrossProfile, null, new(reviewId, number, cause, result, control), cancellation);
    }

    private ManeuverRecurrence Review(Guid id, string? profileId, bool acrossProfile, long? revision,
        CheckEdit? edit, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var connection = Open(create: false);
        var version = new ReviewVersion(connection);
        // Keep only digests of the recordings actually used. Note-only revisions should not
        // invalidate a check, but a different reference, vehicle, acquisition or sample must.
        var recordings = new List<string>();
        var (report, anchor) = AnalyzeManeuvers(id, profileId, acrossProfile, revision, cancellation,
            v => recordings.Add(Digest(new { v.Id, v.ProfileId, v.Vehicle, v.Origin, v.Recording })));
        if (report.Findings.Count == 0 && edit == null) return report;
        if (report.Findings.Count == 0) throw ReviewChanged();
        var reference = report.Recordings[0].VisitId.ToString("N");
        string basis = Digest(new { Rules = 1, acrossProfile, recordings });

        // Acquire the write lock only after analysis. Reject a concurrent commit during the read.
        using var transaction = connection.BeginTransaction(deferred: edit == null);
        version.Verify(transaction);
        var resources = ReadResources(transaction, profileId);
        ReadControls(transaction, anchor, report);
        var results = ReadChecks(transaction, reference, basis);
        MeasurementReassessment? reassessment = null;
        string Token() => Digest(new { basis, results = results.Select(p => new { p.Key, p.Value }) });
        string token = Token();
        if (edit != null)
        {
            if (token != edit.ReviewId) throw ReviewChanged();
            if (edit.Number < 1 || edit.Number > report.Findings.Count)
                throw new ArgumentOutOfRangeException(nameof(edit.Number));
            var finding = report.Findings[edit.Number - 1];
            if (!finding.Hypotheses.Any(h => h.Id == edit.Cause))
                throw new InvalidDataException("Unbekannte Ursache für diesen Vergleich.");
            var key = KeyFor(finding, edit.Cause);
            cancellation.ThrowIfCancellationRequested();
            if (edit.Control != null)
                reassessment = SaveControl(transaction, anchor, WithResults(), edit.Number, edit.Cause, edit.Control);
            cancellation.ThrowIfCancellationRequested();
            HistorySchema.EnableManeuverChecks(connection, transaction);
            WriteCheck(transaction, reference, basis, key, edit.Result);
            results = ReadChecks(transaction, reference, basis);
            token = Token();
        }
        var updated = WithResults();
        transaction.Commit();
        return updated;

        ManeuverRecurrence WithResults() => report with
        {
            ReviewId = token,
            Reassessment = reassessment,
            DetectedSources = report.Findings[0].Measurements?.Sources(),
            Findings = report.Findings.Select(f => f with
            {
                Resources = resources,
                Hypotheses = results.Count == 0 ? f.Hypotheses : ManeuverHypothesis.RankBySupport(f.Hypotheses.Select(h =>
                    h.WithResult(results.GetValueOrDefault(KeyFor(f, h.Id)))))
            }).ToArray()
        };
    }

    private static CheckKey KeyFor(RecurringManeuverFinding finding, string cause) =>
        new(finding.Reference.FirstFrame, finding.MetricId, finding.Higher, cause);

    private static string Digest<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static InvalidOperationException ReviewChanged() =>
        new("Vergleich oder Prüfergebnisse wurden geändert. Bitte die Versionshistorie erneut öffnen.");

    // PRAGMA data_version can only be compared on the same connection, across the analysis.
    internal readonly struct ReviewVersion(SqliteConnection connection)
    {
        private readonly long _initial = DataVersion(connection, null);

        internal void Verify(SqliteTransaction transaction)
        {
            if (DataVersion(connection, transaction) != _initial) throw ReviewChanged();
        }
    }

    private static long DataVersion(SqliteConnection connection, SqliteTransaction? transaction)
    {
        using var query = Command(connection, "PRAGMA data_version");
        query.Transaction = transaction;
        return (long)query.ExecuteScalar()!;
    }

    private static Dictionary<CheckKey, ManeuverCheckResult> ReadChecks(SqliteTransaction transaction,
        string reference, string basis)
    {
        var connection = transaction.Connection!;
        if (HistorySchema.Version(connection, transaction) < HistorySchema.WithManeuverChecks) return [];
        using var query = Command(connection, """
            SELECT first_frame, metric, higher, cause, outcome, note, saved_utc
            FROM maneuver_checks WHERE reference_id=$id AND basis=$basis
            ORDER BY first_frame, metric, higher, cause
            """, ("$id", reference), ("$basis", basis));
        query.Transaction = transaction;
        using var reader = query.ExecuteReader();
        var results = new Dictionary<CheckKey, ManeuverCheckResult>();
        while (reader.Read())
        {
            var key = new CheckKey(reader.GetInt32(0), reader.GetString(1), reader.GetBoolean(2), reader.GetString(3));
            var outcome = Enum.Parse<CheckOutcome>(reader.GetString(4));
            var value = new ManeuverCheckResult(outcome, reader.GetString(5), Date(reader.GetString(6)));
            value.Validate();
            results.Add(key, value);
        }
        return results;
    }

    private static void WriteCheck(SqliteTransaction transaction, string reference, string basis,
        CheckKey key, ManeuverCheckResult? result)
    {
        string sql = result == null ? """
            DELETE FROM maneuver_checks WHERE reference_id=$id AND basis=$basis AND first_frame=$frame
              AND metric=$metric AND higher=$higher AND cause=$cause
            """ : """
            INSERT INTO maneuver_checks(reference_id,basis,first_frame,metric,higher,cause,outcome,note,saved_utc)
            VALUES($id,$basis,$frame,$metric,$higher,$cause,$outcome,$note,$saved)
            ON CONFLICT(reference_id,basis,first_frame,metric,higher,cause) DO UPDATE SET
                outcome=excluded.outcome, note=excluded.note, saved_utc=excluded.saved_utc
            """;
        using var command = Command(transaction.Connection!, sql, ("$id", reference), ("$basis", basis),
            ("$frame", key.Frame), ("$metric", key.Metric), ("$higher", key.Higher), ("$cause", key.Cause));
        command.Transaction = transaction;
        if (result != null)
        {
            command.Parameters.AddWithValue("$outcome", result.Outcome.ToString());
            command.Parameters.AddWithValue("$note", result.Note);
            command.Parameters.AddWithValue("$saved", Utc(result.SavedUtc));
        }
        if (command.ExecuteNonQuery() != 1) throw ReviewChanged();
    }
}
