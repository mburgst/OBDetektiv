using OBDetektiv.Core;
using OBDetektiv.History;

internal static class CountercheckProfileChecks
{
    internal static void Verify(HistoryStore store, VisitIndex visit, Guid unassigned, Action<bool, string> check)
    {
        var defaults = new CountercheckResources();
        var blocked = new CountercheckResources(12, CountercheckSource.None);
        string profile = visit.ProfileId!;
        ManeuverRecurrence Review(HistoryStore db) => db.ReviewVisitManeuvers(visit.Id, profile, true);
        var original = Review(store);
        var target = original.Findings[0].Hypotheses.Single(h => h.Result != null);
        var open = store.SetManeuverCheck(visit.Id, profile, true, original.ReviewId!, 1, target.Id, CheckOutcome.Inconclusive);
        check(open.Findings[0].Plan.RecommendedCountercheckId == target.Id && store.GetCountercheckResources(profile) == defaults &&
            HistoryBackup.Verify(store.DatabasePath).SchemaVersion == 5, "Reading settings leaves a version 5 database untouched");

        store.SaveCountercheckResources(profile, blocked, defaults);
        var restart = new HistoryStore(store.DatabasePath);
        var filtered = Review(restart);
        check(restart.GetCountercheckResources(profile.ToUpperInvariant()) == blocked &&
            filtered.Findings.All(f => f.Resources == blocked) && filtered.ReviewId == open.ReviewId &&
            filtered.Findings[0].Plan.RecommendedCountercheckId == null &&
            filtered.Findings[0].Hypotheses.SequenceEqual(open.Findings[0].Hypotheses) &&
            restart.LoadVisit(visit.Id, profile).Index == visit &&
            restart.ReviewVisitManeuvers(unassigned, null).Findings.All(f => f.Resources == defaults),
            "Profile-wide preferences survive restart without changing evidence, the visit, review ID or unassigned data");
        var edited = restart.SetManeuverCheck(visit.Id, profile, true, open.ReviewId!, 1, target.Id, CheckOutcome.Inconclusive, "test");
        check(edited.Findings[0].Resources == blocked && edited.Findings[0].Plan.RecommendedCountercheckId == null,
            "A manual decision on schema 6 still applies the stored profile settings");

        var backup = Path.Combine(Path.GetDirectoryName(store.DatabasePath)!, "settings-copy.db");
        check(HistoryBackup.Copy(store.DatabasePath, backup).SchemaVersion == 6 &&
            Review(new HistoryStore(backup)).Findings[0].Resources == blocked, "Profile settings survive the validated backup");

        var fresh = new HistoryStore(Path.Combine(Path.GetDirectoryName(backup)!, "settings-new.db"));
        string Add() => fresh.AddVehicle("Same", "Same", "Unknown", 2010, "Unknown").Id;
        string a = Add(), b = Add();
        fresh.SaveCountercheckResources(a, defaults, defaults);
        check(HistoryBackup.Verify(fresh.DatabasePath).SchemaVersion == 1, "Default preferences do not force migration");
        void Reject(Action operation, string description)
        {
            try { operation(); check(false, description); }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { check(true, description); }
        }
        Reject(() => fresh.GetCountercheckResources("-"), "An unassigned visit cannot own global settings");
        Reject(() => fresh.SaveCountercheckResources(Guid.NewGuid().ToString("N"), blocked, defaults), "Unknown vehicle rejected");
        foreach (var invalid in new[] { new CountercheckResources(0), new(1441), new(null, (CountercheckSource)64),
                     new(null, (CountercheckSource)(-1)) })
            Reject(() => fresh.SaveCountercheckResources(a, invalid, defaults), $"Invalid profile settings rejected {invalid}");
        check(HistoryBackup.Verify(fresh.DatabasePath).SchemaVersion == 1, "Invalid settings do not migrate an older database");

        var one = new CountercheckResources(null, CountercheckSource.Independent | CountercheckSource.Basic);
        fresh.SaveCountercheckResources(a, one, defaults);
        fresh.SaveCountercheckResources(b, blocked, defaults);
        var previous = one;
        for (int mask = 0; mask <= (int)CountercheckSource.All; mask++)
        {
            int? minutes = (mask % 3) switch { 0 => null, 1 => 1, _ => CountercheckResources.MaxMinutes };
            var next = new CountercheckResources(minutes, (CountercheckSource)mask);
            fresh.SaveCountercheckResources(a, next, previous);
            var reopened = new HistoryStore(fresh.DatabasePath);
            check(reopened.GetCountercheckResources(a) == next && reopened.GetCountercheckResources(b) == blocked,
                $"Roundtrip source mask {mask} and time limit {minutes} without touching the other vehicle");
            previous = next;
        }
        fresh.SaveCountercheckResources(a, one, previous);
        // Only corrupt a private test copy. A damaged storage type must not fall back to defaults.
        var broken = Path.Combine(Path.GetDirectoryName(backup)!, "settings-damaged.db");
        HistoryBackup.Copy(fresh.DatabasePath, broken);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = broken, Pooling = false }.ToString()))
        {
            db.Open();
            foreach (var (badTime, badSources) in new (object, object)[] {
                ("invalid", 1), (DBNull.Value, 1.5), (0, 1), (DBNull.Value, 64) })
            {
                using var change = db.CreateCommand();
                change.CommandText = "PRAGMA ignore_check_constraints=ON; UPDATE countercheck_settings SET minutes=$m,sources=$s WHERE vehicle_id=$id";
                change.Parameters.AddWithValue("$m", badTime);
                change.Parameters.AddWithValue("$s", badSources);
                change.Parameters.AddWithValue("$id", a);
                check(change.ExecuteNonQuery() == 1, "Fixture changed exactly one synthetic profile");
                var corrupt = new HistoryStore(broken);
                Reject(() => corrupt.GetCountercheckResources(a), "Reject damaged budget or source mask");
                check(corrupt.GetCountercheckResources(b) == blocked, "Intact neighbor remains readable");
            }
        }
        Reject(() => fresh.SaveCountercheckResources(a, blocked, defaults), "A stale editor cannot overwrite another window");
        check(fresh.GetCountercheckResources(a) == one && fresh.GetCountercheckResources(b) == blocked,
            "Same vehicle label and model do not share preferences");
        fresh.SaveCountercheckResources(a, defaults, one);
        check(fresh.GetCountercheckResources(a) == defaults && fresh.GetCountercheckResources(b) == blocked &&
            fresh.DeleteVehicle(b) && HistoryBackup.Verify(fresh.DatabasePath).SchemaVersion == 6,
            "Reset and deletion affect only the selected vehicle and preserve database integrity");
        Reject(() => fresh.GetCountercheckResources(b), "Deleted profile settings cannot be reopened");
    }
}
