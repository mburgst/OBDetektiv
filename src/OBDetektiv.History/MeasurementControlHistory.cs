using Microsoft.Data.Sqlite;
using OBDetektiv.Core;

namespace OBDetektiv.History;

public sealed partial class HistoryStore
{
    // Match the same vehicle, origin and recording context as ManeuverRecurrence.Analyze.
    private static string ControlContext(VisitIndex anchor, ManeuverRecurrence report) =>
        Digest(new { anchor.Vehicle, anchor.Origin, report.Source, report.RecordedVehicle });

    internal static ProfileMeasurements? ControlTarget(string? profileId, ManeuverRecurrence report) =>
        profileId == null ? null : report.Findings.FirstOrDefault()?.Measurements;

    private static void ReadControls(SqliteTransaction transaction, VisitIndex anchor, ManeuverRecurrence report)
    {
        var connection = transaction.Connection!;
        if (ControlTarget(anchor.ProfileId, report) is not { } measurements ||
            HistorySchema.Version(connection, transaction) < HistorySchema.WithMeasurementControls) return;

        using var query = Command(connection, """
            SELECT visit_id,revision,start_utc,end_utc,frame,captured_utc,channels,pressure
            FROM measurement_controls WHERE vehicle_id=$id AND context=$context
            ORDER BY end_utc DESC LIMIT $limit
            """, ("$id", anchor.ProfileId), ("$context", ControlContext(anchor, report)), ("$limit", ManeuverRecurrence.WindowSize));
        query.Transaction = transaction;
        using var reader = query.ExecuteReader();
        while (reader.Read())
        {
            if (reader[1] is not long revision || reader[4] is not long frame || reader[7] is not long pressure ||
                pressure is not (0 or 1) || reader[6] is not string { Length: > 0 and <= 512 } channels)
                throw new InvalidDataException("Ungültige Daten einer Kontrollmessung.");
            measurements.ObserveControl(Guid.ParseExact(reader.GetString(0), "N"), revision,
                new(Date(reader.GetString(2)), Date(reader.GetString(3)), checked((int)frame),
                    Date(reader.GetString(5)), channels.Split(','), pressure == 1));
        }
    }

    private static MeasurementReassessment SaveControl(SqliteTransaction transaction, VisitIndex anchor,
        ManeuverRecurrence report, int number, string cause, TelemetryRecording recording)
    {
        // Re-evaluate the exact in-memory file against the current profile under the same lock as the decision.
        var review = ManeuverCaptureReview.Inspect(report, number, recording, cause);
        if (anchor.ProfileId == null || review.Evidence is not { } evidence || review.Reassessment == null)
            throw new InvalidOperationException("Keine passende aktuelle Kontrollmessung. Bitte die Messreihe und den Prüfplan erneut prüfen.");

        var connection = transaction.Connection!;
        HistorySchema.EnableMeasurementControls(connection, transaction);
        using var write = Command(connection, """
            INSERT INTO measurement_controls(vehicle_id,context,visit_id,revision,start_utc,end_utc,frame,captured_utc,channels,pressure)
            VALUES($id,$context,$visit,$revision,$start,$end,$frame,$captured,$channels,$pressure)
            """, ("$id", anchor.ProfileId), ("$context", ControlContext(anchor, report)),
            ("$visit", anchor.Id.ToString("N")), ("$revision", anchor.Revision),
            ("$start", Utc(evidence.Start)), ("$end", Utc(evidence.End)), ("$frame", evidence.Frame),
            ("$captured", Utc(evidence.CapturedAt)), ("$channels", string.Join(',', evidence.Channels)),
            ("$pressure", evidence.Pressure ? 1 : 0));
        write.Transaction = transaction;
        write.ExecuteNonQuery();
        report.Findings[number - 1].Measurements!.ObserveControl(anchor.Id, anchor.Revision, evidence);
        return review.Reassessment;
    }
}
