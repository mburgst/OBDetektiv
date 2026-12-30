using Microsoft.Data.Sqlite;
using OBDetektiv.History;
using OBDetektiv.J2534;

internal static class CruiseGuideChecks
{
    internal static void Run(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        Recurrences(new HistoryStore(Path.Combine(root, "patterns.db")), check, reject);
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
        reject(() => StandSeries.Review([a, b with { Stop = "supply" }]).GuideSnapshot(), "No persisted flow through a stop");
        reject(() => db.SaveCruiseGuide(owner, basis, "Test", "", 4, null), "Missing head is not an update");
        check(HistoryBackup.Verify(path).SchemaVersion == 1, "Failed write rolls back migration");
        var saved = db.SaveCruiseGuide(owner, basis, "Test", first.AnswerLog(), 0, snapshot);
        check(saved.Revision == 1 && db.CruiseGuides(owner).Single() == saved && db.CruiseGuides(other).Count == 0 &&
            HistoryBackup.Verify(path).SchemaVersion == 8 && db.Get(entry.Id).Item == entry, "Cruise migration preserves prior entries");
        reject(() => db.LoadCruiseGuide(other, basis), "Different profile with same name cannot read the guide");
        reject(() => db.SaveCruiseGuide(owner, basis, "Test", "", 0, snapshot), "Duplicate first write cannot reset progress");
        reject(() => StandSeries.ResumeGuide(other, basis, snapshot, ""), "Do not relabel the embedded profile");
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
        command.CommandText = "UPDATE cruise_guides SET snapshot='wrong type'";
        command.ExecuteNonQuery();
        reject(() => db.LoadCruiseGuide(owner, basis), "Refuse non-binary cruise snapshot");
        reject(() => HistoryBackup.Verify(path), "Reject damaged cruise records during backup inspection");
    }

    private static void Recurrences(HistoryStore db, Action<bool, string> check, Action<Action, string> reject)
    {
        string Profile() => db.AddVehicle("Q5", "Test", "unknown", 2010, "unknown").Id;
        var owner = Profile();
        StandSeries Pair(string name, string lever = "on", string? profile = null)
        {
            var a = StandSessions.Create(profile ?? owner, "A" + name, null, lever, "working", "none", "privat", null, null);
            return StandSeries.Review([a, a with { CycleId = "B" + name, ReportedCruise = "failed" }]);
        }
        void Save(StandSeries series) => db.SaveCruiseGuide(series.VehicleProfileId!, series.GuideBasis!, "Prüfung",
            series.AnswerLog(), 0, series.GuideSnapshot());
        StandSeries Brake(string name, string value = "yes") =>
            Pair(name).Answer("inhibit", "unknown").Answer("brake", value);

        var current = Pair("3");
        var first = Brake("1").Answer("repeat-brake", "yes");
        Save(first);
        Save(Brake("3"));
        Save(Pair("4", "off").Answer("inhibit", "yes"));
        Save(Pair("5", profile: Profile()).Answer("inhibit", "yes"));
        var single = Pair("Test").CompareHistory(db);
        check(single.History is { Compared: 2, Skipped: 1 } && single.Guide?.Next?.Id == "brake",
            "Same vehicle and lever, one vote per distinct pair, manual repeat does not add a vote");
        check(current.CompareHistory(db).Guide!.Next!.Id == "inhibit", "No self-count or promotion from a single old pair");
        var a = StandSessions.Create(owner, "A1", null, "on", "working", "none", "correction", null, null);
        var duplicate = StandSeries.Review([a, a with { CycleId = "B6", ReportedCruise = "failed" }])
            .Answer("inhibit", "unknown").Answer("brake", "yes");
        Save(duplicate);
        var result = Pair("7").CompareHistory(db);
        check(result.History is { Compared: 2, Skipped: 2 } &&
            result.Guide!.Causes[0] is { Id: "brake", Status: "open" } && result.Guide.Next!.Id == "brake" &&
            result.Html().Contains("Wiederkehrender Hinweis") && !result.Html().Contains("privat"),
            "Reused start excluded, private notes omitted, open brake check moves ahead without claiming a fault");
        var saved = result.Answer("brake", "yes").Answer("repeat-brake", "unknown");
        Save(saved);
        var restored = StandSeries.ResumeGuide(owner, saved.GuideBasis!, saved.GuideSnapshot(), saved.AnswerLog());
        check(restored.AnswerLog() == saved.AnswerLog() && restored.CompareHistory(db).Guide!.Next!.Id == "inhibit" &&
            restored.CompareHistory(db).Undo().Undo().Guide!.Next!.Id == "brake",
            "Reordered journal replays independently of other histories and supports undo");
        reject(() => result.ReplayAnswers("*brake=yes"), "Raw file replay cannot choose a priority");
        reject(() => StandSeries.ResumeGuide(owner, result.GuideBasis!, result.GuideSnapshot(), "*repeat-brake=yes"),
            "Cannot skip the primary question");
        reject(() => StandSeries.ResumeGuide(owner, result.GuideBasis!, result.GuideSnapshot(), "*brake=yes,*transfer=yes"),
            "Tie-break cannot bypass a stronger outstanding check");
        var contrary = result.Answer("brake", "no");
        check(contrary.Guide!.Causes.Last() is { Id: "brake", Status: "counterevidence" } &&
            contrary.Guide.Next!.Id == "inhibit", "Current contrary evidence outranks old hints");
        Save(Brake("8", "no"));
        var conflict = Pair("9").CompareHistory(db);
        check(conflict.Guide!.Next!.Id == "inhibit" && conflict.Html().Contains("Gegenbefund oder Widerspruch"),
            "Contradictory past results explain why no bonus is applied");
        check(StandSeries.Review([StandSessions.Example("A"), StandSessions.Example("B")]).CompareHistory(db).History == null,
            "No historical evidence leaks into a simulation");
    }
}
