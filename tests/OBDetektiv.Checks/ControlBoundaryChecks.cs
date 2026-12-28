using Microsoft.Data.Sqlite;
using OBDetektiv.Core;
using OBDetektiv.History;

internal static class ControlBoundaryChecks
{
    internal static void Verify(ManeuverCapturePlan pair, VisitIndex head, DateTimeOffset now,
        Action<bool, string> check)
    {
        void Reject(Guid visit, long revision, ControlEvidence evidence, string reason)
        {
            var profile = new ProfileMeasurements(now);
            try { profile.ObserveControl(visit, revision, evidence); check(false, reason); }
            catch (InvalidDataException) { check(profile.Sources().Count == 0, reason); }
        }
        ControlEvidence Pressure(DateTimeOffset t) => new(t, t, 1, t, ["map", "baro"], true);
        var time = now.AddDays(-5);
        var valid = Pressure(time);
        Reject(Guid.Empty, 1, valid, "A control needs a source visit");
        Reject(head.Id, 0, valid, "A control needs a positive revision");
        foreach (var (bad, label) in new (ControlEvidence, string)[]
        {
            (valid with { Frame = 0 }, "zero frame"),
            (valid with { Frame = Telemetry.MaxFrames + 1 }, "frame beyond recording"),
            (valid with { Start = default }, "unknown start"),
            (valid with { CapturedAt = time.AddTicks(-1) }, "before interval"),
            (valid with { CapturedAt = time.AddTicks(1) }, "after interval"),
            (valid with { Channels = ["map", "map"] }, "duplicate channel"),
            (valid with { Channels = ["unknown"] }, "unknown channel"),
            (valid with { Channels = ["map"] }, "missing barometer"),
            (valid with { Channels = ["baro", "map"] }, "reversed pressure pair"),
            (valid with { Channels = ["map", "load"] }, "wrong companion"),
            (valid with { Pressure = false }, "missing recording context")
        })
            Reject(head.Id, 1, bad, "Reject control with " + label);

        var profile = new ProfileMeasurements(now);
        profile.ObserveControl(head.Id, 1, Pressure(now.AddTicks(1)));
        check(!profile.Sources().Any(), "Future controls are invisible");
        profile.ObserveControl(head.Id, 1, valid with { Frame = Telemetry.MaxFrames, End = time.AddMinutes(2) });
        var snapshot = profile.Find(pair)!;
        check(snapshot is { FromControl: true, Reliability: MeasurementReliability.Single } &&
            snapshot.Frame == Telemetry.MaxFrames, "Last legal frame of an independent control");
        var plan = pair with { Observation = snapshot };
        check(profile.Preview(plan, Pressure(time.AddMinutes(2))) == null &&
            profile.Preview(plan, Pressure(time.AddMinutes(3))) is
                { After: MeasurementReliability.Repeated, RecordingsInWindow: 2 } repeat &&
            repeat.Summary.Contains("wiederholt belegt") && profile.Find(pair) is { RecordingsInWindow: 1 },
            "A shared endpoint is not independent and a preview cannot add a second vote");
        check(profile.Preview(plan, Pressure(now.AddDays(1))) == null &&
            new ProfileMeasurements(now).Preview(plan, Pressure(now.AddDays(1))) == null,
            "A future preview cannot reuse a previous control or supply a first one");
        check(!(pair with { Observation = null }).AcceptsRecording,
            "A control hint alone does not establish a pressure context");

        // Insert the oldest point last. The window is ordered by acquisition, not insertion.
        var window = new ProfileMeasurements(now);
        for (int i = 0; i <= ManeuverRecurrence.WindowSize; i++)
            window.ObserveControl(head.Id, i + 1, Pressure(now.AddMinutes(-i)));
        var newest = window.Find(pair)!;
        check(newest.RecordingsInWindow == ManeuverRecurrence.WindowSize && newest.CapturedAt == now &&
            newest.Revision == 1, "The latest bounded set survives a late, older control");
    }

    // Work on a private copy containing exactly one pressure control. Store invalid representations
    // deliberately, including values SQLite accepts with INTEGER or TEXT affinity.
    internal static void DamagedCopy(string path, VisitIndex head, Action<bool, string> check)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        void Apply(string assignments)
        {
            command.CommandText = "UPDATE measurement_controls SET " + assignments;
            if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("Expected one synthetic control");
        }
        command.CommandText = "PRAGMA ignore_check_constraints=ON";
        command.ExecuteNonQuery();
        foreach (var change in new[] { "revision=1.5", "frame=2.5", "pressure=0.5", "pressure=2",
            "channels=zeroblob(4)", "channels=''", "channels=hex(zeroblob(257))" })
        {
            Apply(change);
            try
            {
                try { new HistoryStore(path).ReviewVisitManeuvers(head.Id, head.ProfileId); check(false, change); }
                catch (InvalidDataException) { check(true, "Control reader refuses " + change); }
                try { HistoryBackup.Verify(path); check(false, change); }
                catch (InvalidDataException) { check(true, "Backup verification refuses " + change); }
                string destination = Path.ChangeExtension(path, "invalid.db");
                try { HistoryBackup.Copy(path, destination); check(false, change); }
                catch (InvalidDataException) { check(!File.Exists(destination), "No invalid backup for " + change); }
            }
            finally { Apply("revision=3,frame=1,pressure=1,channels='map,baro'"); }
        }
        check(HistoryBackup.Verify(path).Integrity == "ok" &&
            new HistoryStore(path).ReviewVisitManeuvers(head.Id, head.ProfileId).DetectedSources!.Any(s => s.FromControl),
            "Repairing the test row restores the same observation");
    }
}
