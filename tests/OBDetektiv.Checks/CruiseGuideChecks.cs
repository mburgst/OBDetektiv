using Microsoft.Data.Sqlite;
using OBDetektiv.History;
using OBDetektiv.J2534;

internal static class CruiseGuideChecks
{
    internal static void Run(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        string path = Path.Combine(root, "cruise.db");
        var db = new HistoryStore(path);
        string Profile() => db.AddVehicle("Q5", "Test", "unknown", 2010, "unknown").Id;
        var owner = Profile();
        var other = Profile();
        var entry = db.Maintenance(owner, "Existing", "test", 42);
        check(db.CruiseGuides(owner).Count == 0 && HistoryBackup.Verify(path).SchemaVersion == 1,
            "Listing cruise guides leaves the original database untouched");

        var a = StandSessions.Create(owner, "Montag", null, "on", "working", "none", "privat", null, null);
        var b = a with { CycleId = "Dienstag", ReportedCruise = "failed" };
        var c = a with { CycleId = "Offen", ReportedCruise = "unknown" };
        var first = StandSeries.Review([c, b, a]).Answer("inhibit", "yes");
        var basis = first.GuideBasis!;
        var snapshot = first.GuideSnapshot();
        check(basis == StandSeries.Review([a, b, c]).GuideBasis && basis != StandSeries.Review([a, b]).GuideBasis &&
            basis != StandSeries.Review([a, b, c with { Note = "geändert" }]).GuideBasis,
            "The complete input revisions identify a guide regardless of picker order");
        reject(() => StandSeries.Review([StandSessions.Example("A"), StandSessions.Example("B")]).GuideSnapshot(),
            "Do not attach simulated evidence to vehicles");
        var stopped = StandSeries.Review([a, b with { Stop = "supply" }]);
        check(stopped.AnswerLog() == "", "A stopped comparison has no journal");
        reject(() => stopped.GuideSnapshot(), "No persisted flow through a stop");
        foreach (var partial in new[] { first with { Pair = null }, first with { Pair = StandSessions.Review(a) } })
            check(partial.GuideBasis == null, "A partial comparison cannot retain the original guide key");

        var oversized = new byte[50 * 1024 * 1024 + 1];
        var longLog = new string('x', 257);
        reject(() => db.SaveCruiseGuide(owner, basis, "Test", longLog, 0, snapshot), "Journal exceeds storage limit");
        reject(() => db.SaveCruiseGuide(owner, basis, "Test", "", -1, null), "Negative revision rejected");
        foreach (var invalid in new byte[]?[] { null, [], oversized })
            reject(() => db.SaveCruiseGuide(owner, basis, "Test", "", 0, invalid), "Initial write requires a bounded snapshot");
        foreach (string key in new[] { basis[..63], new string('a', 64) })
            reject(() => db.SaveCruiseGuide(owner, key, "Test", "", 0, snapshot), "Guide key requires 64 uppercase hex digits");
        reject(() => db.SaveCruiseGuide(owner, basis, "Test", "", 4, null), "Missing head is not an update");
        check(HistoryBackup.Verify(path).SchemaVersion == 1, "Failed write rolls back migration");
        var saved = db.SaveCruiseGuide(owner, basis, "Test", first.AnswerLog(), 0, snapshot);
        check(saved.Revision == 1 && db.CruiseGuides(owner).Single() == saved && db.CruiseGuides(other).Count == 0 &&
            HistoryBackup.Verify(path).SchemaVersion == 8 && db.Get(entry.Id).Item == entry, "Cruise migration preserves prior entries");
        reject(() => db.LoadCruiseGuide(other, basis), "Different profile with same name cannot read the guide");
        reject(() => db.SaveCruiseGuide(owner, basis, "Test", "", 0, snapshot), "Duplicate first write cannot reset progress");
        reject(() => db.SaveCruiseGuide(owner, basis, "Test", "", 1, snapshot), "Update cannot replace the original inputs");
        check(db.LoadCruiseGuide(owner, basis) is { Info.Revision: 1, Answers: "inhibit=yes" },
            "Rejected writes leave the first answer and revision intact");
        reject(() => StandSeries.ResumeGuide(other, basis, snapshot, ""), "Do not relabel the embedded profile");
        foreach (var invalid in new[] { Array.Empty<byte>(), oversized, "{}"u8.ToArray() })
            reject(() => StandSeries.ResumeGuide(owner, basis, invalid, ""), "Require a bounded array of inputs");
        byte[] noPair = [(byte)'[', .. StandSessions.Encode(a), (byte)',', .. StandSessions.Encode(c), (byte)']'];
        reject(() => StandSeries.ResumeGuide(owner, basis, noPair, ""), "Matching profile without a valid pair");
        foreach (var invalid in new[] { "inhibit", "inhibit=yes=no", "inhibit=yes,", longLog })
            reject(() => StandSeries.ResumeGuide(owner, basis, snapshot, invalid), "Reject malformed or oversized journal");
        reject(() => StandSeries.ResumeGuide(owner, new string('A', 64), snapshot, ""), "Mismatched evidence revisions rejected");
        reject(() => StandSeries.ResumeGuide(owner, basis, "[]"u8.ToArray(), ""), "Empty snapshot refused");
        reject(() => StandSeries.ResumeGuide(owner, basis, "{"u8.ToArray(), ""), "Corrupt snapshot refused");
        reject(() => StandSeries.ResumeGuide(owner, basis, snapshot, "transfer=yes"), "Refuse answers outside the selected path");

        var answered = first.Answer("repeat-inhibit", "unknown").Answer("brake", "no");
        db.SaveCruiseGuide(owner, basis, "Test", answered.AnswerLog(), 1, null);
        reject(() => db.SaveCruiseGuide(owner, basis, "Test", "", 1, null), "Stale window cannot undo another window's answer");
        var backup = HistoryBackup.Copy(path, Path.Combine(root, "cruise-backup.db"));
        var stored = new HistoryStore(backup.Path).LoadCruiseGuide(owner, basis);
        var restored = StandSeries.ResumeGuide(owner, basis, stored.Snapshot, stored.Answers);
        check(stored.Info.Revision == 2 && stored.Snapshot.SequenceEqual(snapshot) && restored.Html() == answered.Html() &&
            restored.Guide?.Next?.Id == "origin" && restored.Undo().Guide?.Next?.Id == "brake" &&
            !restored.Html().Contains("privat"), "Backup retains original series, ranking, journal, undo and private export boundary");
        db.SaveCruiseGuide(owner, basis, "Test", "", 2, null);
        check(db.LoadCruiseGuide(owner, basis).Answers == "" &&
            StandSeries.ResumeGuide(owner, basis, snapshot, "").Guide!.Next!.Id == "inhibit", "Undo to start persists an empty journal");

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        void Damage(string fields)
        {
            // Only the fixture writer may construct rows that violate the real schema.
            command.CommandText = $"PRAGMA ignore_check_constraints=ON; UPDATE cruise_guides SET {fields}; PRAGMA ignore_check_constraints=OFF;";
            command.ExecuteNonQuery();
            reject(() => db.LoadCruiseGuide(owner, basis), "Refuse damaged guide with " + fields);
        }
        foreach (var change in new[] { "revision=1.5", "revision=0" })
        {
            Damage(change);
            reject(() => db.CruiseGuides(owner), "Refuse damaged guide metadata with " + change);
        }
        Damage("revision=3, answers=x'01'");
        Damage("answers=hex(zeroblob(129))");
        Damage("answers='', snapshot=zeroblob(0)");
        Damage("snapshot=zeroblob(52428801)");
        Damage("snapshot='wrong type'");
        reject(() => HistoryBackup.Verify(path), "Reject damaged cruise records during backup inspection");
    }
}
