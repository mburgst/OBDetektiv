using Microsoft.Data.Sqlite;
using OBDetektiv.Core;
using OBDetektiv.History;
using OBDetektiv.J2534;

internal static class CruiseGuideChecks
{
    internal static void Run(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        Recurrences(new HistoryStore(Path.Combine(root, "patterns.db")), check, reject);
        Priorities(new HistoryStore(Path.Combine(root, "priorities.db")), check);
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

    private static void Priorities(HistoryStore db, Action<bool, string> check)
    {
        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        string Profile() => db.AddVehicle("Q5", "Test", "unknown", 2010, "unknown").Id;
        var owner = Profile();
        StandSeries Pair(string name, int? days = null)
        {
            string? Stamp(int hour) => days is int age
                ? now.AddDays(-age).AddHours(hour).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)
                : null;
            var a = StandSessions.Create(owner, "A" + name, Stamp(-1), "on", "working", "none", "", null, null);
            return StandSeries.Review([a, a with { CycleId = "B" + name, IgnitionUtc = Stamp(0), ReportedCruise = "failed" }]);
        }
        void Save(StandSeries series) => db.SaveCruiseGuide(owner, series.GuideBasis!, "Prüfung",
            series.AnswerLog(), 0, series.GuideSnapshot());
        StandSeries Brake(int day) => Pair("Bremse" + day, day).Answer("inhibit", "unknown").Answer("brake", "yes");

        var current = Pair("heute");
        Save(Brake(1));
        Save(Brake(2));
        foreach (int day in new[] { 30, 45, 50 })
            Save(Pair("Sperre" + day, day).Answer("inhibit", "yes").Answer("repeat-inhibit", "yes"));
        Save(Pair("alt", 90).Answer("inhibit", "unknown").Answer("brake", "no"));
        var recent = current.CompareHistory(db, now);
        check(recent.Guide!.Next?.Id == "brake" && recent.HistorySummary.Contains("unter 30 Tage") &&
            recent.Guide.Causes[0].Status == "open" && recent.Html().Contains("ohne Gewicht"),
            "Two fresh pairs precede three older checked pairs and an old objection no longer blocks");
        var marked = recent.Answer("brake", "yes");
        Save(marked);
        var loaded = db.LoadCruiseGuide(owner, marked.GuideBasis!);
        var resumed = StandSeries.ResumeGuide(owner, loaded.Info.Basis, loaded.Snapshot, loaded.Answers);
        var expired = resumed.CompareHistory(db, now.AddDays(90));
        check(expired.Guide!.Next?.Id == "repeat-brake" && expired.Undo().Guide!.Next?.Id == "inhibit" &&
            expired.History!.Patterns.SelectMany(p => p.Results).All(r => !r.Eligible),
            "Age on reopening without redating the evidence, losing the answer or retaining an expired priority");

        owner = Profile();
        foreach (int day in new[] { 1, 2, 3 }) Save(Pair("Sperre" + day, day).Answer("inhibit", "yes"));
        foreach (int day in new[] { 4, 5 }) Save(Brake(day).Answer("repeat-brake", "yes"));
        var checkedPairs = Pair("neu").CompareHistory(db, now);
        check(checkedPairs.Guide!.Next?.Id == "brake" && checkedPairs.HistorySummary.Contains("mit Gegenprobe") &&
            checkedPairs.History!.Patterns.Single(p => p.Cause == "brake").Results.Length == 2,
            "A matching follow-up strengthens each manual finding once without creating extra pairs");
        Save(Pair("dagegen", 6).Answer("inhibit", "unknown").Answer("brake", "no"));
        check(Pair("nochmal").CompareHistory(db, now).Guide!.Next?.Id == "inhibit",
            "A fresh objection prevents even a corroborated cause from gaining priority");

        GraPastResult Assess(DateTimeOffset? a, DateTimeOffset? b) =>
            GraPastResult.Assess("A / B", a, b, GraReliability.Manual, now);
        check(Assess(now.AddDays(-30).AddSeconds(1), now).Recency == GraRecency.Recent &&
            Assess(now, now.AddDays(-30)).Recency == GraRecency.Aging &&
            Assess(now.AddDays(-90), now) is { Recency: GraRecency.Historical, Eligible: false, AgeDays: 90 },
            "The older start determines recency at the exact 30 and 90 day boundaries");
        check(Assess(null, now) is { Recency: GraRecency.Unknown, AgeDays: null } &&
            Assess(now.AddDays(-90), null) is { Recency: GraRecency.Historical, Eligible: false } &&
            Assess(now, now.AddTicks(1)) is { Recency: GraRecency.Future, Eligible: false },
            "Missing dates stay unknown and one future or expired start cannot create fresh evidence");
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
