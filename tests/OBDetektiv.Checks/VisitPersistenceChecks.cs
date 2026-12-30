using System.Text;
using Microsoft.Data.Sqlite;
using OBDetektiv.Core;
using OBDetektiv.History;

internal static class VisitPersistenceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("obdetektiv-visit-");
        try { CheckStorage(temp.FullName, check); }
        finally { temp.Delete(recursive: true); }
    }

    private static void CheckStorage(string root, Action<bool, string> check)
    {
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
            {
                check(true, reason);
                return;
            }
            check(false, reason);
        }

        CruiseGuideChecks.Run(root, check, Reject);
        string path = Path.Combine(root, "visits.db");
        var store = new HistoryStore(path);
        check(store.Visits(null).Count == 0 && store.VisitVersions(Guid.NewGuid(), null).Count == 0 && !File.Exists(path), "Listing visits does not create a database");
        string a = store.AddVehicle("A", "Test", "unknown", 2010, "unknown").Id;
        string b = store.AddVehicle("B", "Test", "unknown", 2011, "unknown").Id;
        var item = store.Maintenance(a, "offline", "Test", 100);
        check(store.Visits(a).Count == 0 && HistoryBackup.Verify(path).SchemaVersion == 1, "Old databases stay unchanged on read");

        var started = DateTimeOffset.Parse("2026-01-03T11:22:33+01:00");
        var empty = new VisitSnapshot(Guid.NewGuid(), null, started, VisitOrigin.Empty, "", "Notiz\nä", "", "", "",
            null, "", null, null, null, null);
        store.SaveVisit(empty, 0);
        check(HistoryBackup.Verify(path).SchemaVersion == 4 && store.Get(item.Id).Item.VehicleId == a &&
            store.LoadVisit(empty.Id, null).Snapshot == empty, "First save upgrades in place and preserves unrelated entries and unassigned visits");
        VisitVersionChecks.Upgrade(root, empty, check);
        var old = new HistoryStore(Path.Combine(root, "reference.db"));
        var profile = old.AddVehicle("C", "Test", "unknown", 2010, "unknown");
        var reference = ReferenceScans.Demo(false);
        var referenceItem = old.ArchiveReference(profile.Id, reference, null, "Before");
        check(HistoryBackup.Verify(old.DatabasePath).SchemaVersion == 2 && old.Visits(profile.Id).Count == 0,
            "Reference databases remain readable before the first visit");
        old.SaveVisit(empty with { ProfileId = profile.Id }, 0);
        old.ArchiveReference(profile.Id, reference with { CapturedAt = reference.CapturedAt.AddHours(1) }, null, "After");
        check(HistoryBackup.Verify(old.DatabasePath).SchemaVersion == 4 && old.Get(referenceItem.Id).Item == referenceItem &&
            old.Entries(profile.Id).Count == 2 && old.LoadVisit(empty.Id, profile.Id).Snapshot.ProfileId == profile.Id,
            "Visit upgrade preserves reference scans and permits later imports");

        var run = Guid.NewGuid();
        var recording = ElmLiveLab.Run("drive-boost-low").Result.Recording!;
        var data = ElmDataLab.Run("mil-on").Result.Data!;
        var battery = VisitBattery.From(ElmBatteryLab.Run("weak").Result);
        var reading = VisitFaultReading.From(ElmFaultLab.Run("multi").Result, true)!;
        var visit = new VisitSnapshot(Guid.NewGuid(), a, started, VisitOrigin.Example, "Auto A", "Erste Zeile\nZweite Zeile",
            "4,5", "eben", "Test", new(run, reading), "abgebrochen", new(run, recording), ["P0128"], new(run, data), new(run, battery));
        var index = store.SaveVisit(visit, 0);
        var reopened = new HistoryStore(path);
        check(reopened.Visits(a).Single() == index && reopened.Visits(b).Count == 0 && reopened.Visits(null).Single().Id == empty.Id,
            "Visit list is scoped to the exact profile including null");
        var loaded = reopened.LoadVisit(index.Id, a).Snapshot;
        check(loaded.Id == visit.Id && loaded.Started.EqualsExact(started) && loaded.Notes == visit.Notes &&
            loaded.Conditions == visit.Conditions && loaded.Reason == visit.Reason && loaded.Ambient == visit.Ambient &&
            loaded.ScenarioCodes is ["P0128"] && loaded.LastAttempt == visit.LastAttempt, "Visit fields and original start offset survive a reload");
        check(loaded.Faults!.Value.CapturedUtc == reading.CapturedUtc && loaded.Faults.Value.Complete == reading.Complete &&
            loaded.Faults.Value.Sections.Select(x => x.Read).SequenceEqual(reading.Sections.Select(x => x.Read)) &&
            loaded.Recording!.Value.Frames.Count == recording.Frames.Count && loaded.Recording.Acquisition == run &&
            loaded.Battery!.Value.Points.SequenceEqual(battery.Points) && loaded.Data!.Value.FreezeFrameDtc == data.FreezeFrameDtc,
            "Fault coverage, measurements, acquisition context and battery curve survive a reload");
        var bytes = VisitCodec.Encode(visit);
        // Scenario codes need the bounded demo recording and the original source.
        var maxCodes = Enumerable.Repeat("P0128", 32).ToArray();
        check(VisitCodec.Decode(VisitCodec.Encode(visit with { ScenarioCodes = maxCodes })).ScenarioCodes?.Count == 32,
            "The maximum scenario code count survives storage");
        Reject(() => VisitCodec.Encode(visit with { ScenarioCodes = [.. maxCodes, "P0401"] }), "Excess scenario code");
        Reject(() => VisitCodec.Encode(visit with { Recording = null }), "No scenario codes without the demo");
        Reject(() => VisitCodec.Encode(visit with { Recording = new(run, Telemetry.MakeDemo(5)) }),
            "An unrelated synthetic recording cannot carry ELM scenario codes");
        Reject(() => VisitCodec.Encode(empty with { Origin = VisitOrigin.Experimental, Recording = new(run, recording) }),
            "Experimental visits cannot claim a synthetic recording");
        var firstSection = reading.Sections[0];
        foreach (var section in new[] { firstSection with { Label = new string('A', 129) },
            firstSection with { Note = new string('A', 1025) }, firstSection with { Codes = Enumerable.Repeat("P0128", 256).ToArray() },
            firstSection with { Read = false, Codes = [] } })
        {
            var changed = reading with { Sections = [section, .. reading.Sections.Skip(1)] };
            Reject(() => VisitCodec.Encode(visit with { Faults = new(run, changed) }),
                "Truncated first list or excessive fault metadata cannot enter the storage format");
        }
        var noReadiness = data with { Readiness = null };
        check(VisitCodec.Decode(VisitCodec.Encode(visit with { Data = new(run, noReadiness) })).Data!.Value.Readiness == null,
            "Absent readiness stays unknown in a saved visit");
        var json = Encoding.UTF8.GetString(bytes);
        check(loaded.Recording!.Value.Frames.All(f => f.Values.All(x => x.Raw == null)) &&
            loaded.Data!.Value.Values.Concat(loaded.Data.Value.FreezeFrame).All(x => x.Raw == null) &&
            loaded.Data.Value.Readiness?.Raw is null or "" && !json.Contains("trace", StringComparison.OrdinalIgnoreCase) &&
            !json.Contains("consent", StringComparison.OrdinalIgnoreCase), "Saved visits omit transport data and authorization");
        Reject(() => reopened.LoadVisit(index.Id, b), "Wrong profile cannot load a visit");
        Reject(() => reopened.LoadVisit(index.Id, null), "Unassigned profile cannot load a profile visit");
        Reject(() => reopened.SaveVisit(loaded with { ProfileId = b }, 1), "An update cannot reassign a visit");
        Reject(() => store.SaveVisit(visit, 0), "Duplicate first save fails safely");
        var edit = loaded with { Notes = "Weiter", Battery = new(Guid.NewGuid(), battery) };
        reopened.SaveVisit(edit, 1);
        Reject(() => store.SaveVisit(visit, 1), "A stale writer cannot overwrite another window's changes");
        check(store.Visits(a) is [{ Revision: 2 }] && store.LoadVisit(index.Id, a).Snapshot.Notes == "Weiter",
            "An update keeps one visit with its latest revision");
        string backup = Path.Combine(root, "backup.db");
        HistoryBackup.Copy(path, backup);
        check(HistoryBackup.Verify(backup).SchemaVersion == 4 && new HistoryStore(backup).LoadVisit(index.Id, a).Snapshot.Notes == "Weiter",
            "Backups contain resumable visits");

        VisitVersionChecks.Restore(backup, index, edit, b, check);
        var import = empty with { Origin = VisitOrigin.Import, Recording = new(run, Telemetry.MakeDemo(2, false)) };
        store.SaveVisit(import, 1);
        check(store.LoadVisit(empty.Id, null).Snapshot.Origin == VisitOrigin.Import, "A notes-only visit can continue with an unverified import");
        Reject(() => VisitCodec.Encode(visit with { Origin = VisitOrigin.Experimental }), "Cannot relabel simulated measurements as live");
        Reject(() => VisitCodec.Encode(empty with { Notes = new string('x', VisitReport.MaxNotes + 1) }), "Overlong notes rejected without truncation");
        Reject(() => VisitCodec.Decode(Encoding.UTF8.GetBytes(json.Replace(VisitSnapshot.Schema, "unknown"))), "Unknown visit schema rejected");
        Reject(() => VisitCodec.Decode(Encoding.UTF8.GetBytes(json.Insert(1, "\"consent\":true,"))), "Injected permission rejected");
        Reject(() => VisitCodec.Decode(bytes.AsMemory(0, 100)), "Truncated visit rejected");
        Reject(() => VisitCodec.Decode(new byte[VisitCodec.MaxBytes + 1]), "Oversized visit rejected before JSON parsing");

        check(!store.DeleteVisit(index.Id, b, 2) && !store.DeleteVisit(index.Id, a, 1) &&
            store.LoadVisit(index.Id, a).Snapshot.Notes == "Weiter", "Deletion checks both profile and current revision");
        check(store.DeleteVisit(empty.Id, null, 2) && store.Visits(null).Count == 0 && store.Visits(a).Count == 1,
            "Removing one synthetic visit leaves the other profile intact");
        string prior = Directory.GetFiles(Path.Combine(root, "backups"), "*.db").Single();
        check(new HistoryStore(prior).LoadVisit(empty.Id, null).Snapshot.Origin == VisitOrigin.Import &&
            new HistoryStore(prior).LoadVisit(empty.Id, null, 1).Snapshot == empty,
            "Pre-deletion backup contains the removed visit and its history");

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        using var sql = connection.CreateCommand();
        sql.CommandText = "SELECT (SELECT count(*) FROM visit_versions WHERE id=$deleted) + (SELECT count(*) FROM visit_blocks WHERE id=$deleted)";
        sql.Parameters.AddWithValue("$deleted", empty.Id.ToString("N"));
        check((long)sql.ExecuteScalar()! == 0 && store.LoadVisit(index.Id, a, 1).Snapshot.Notes == visit.Notes,
            "Deleting a visit removes only its own versions and blocks");
        sql.Parameters.Clear();
        sql.CommandText = "UPDATE visits SET payload=$other WHERE id=$id";
        sql.Parameters.AddWithValue("$other", VisitCodec.Encode(import));
        sql.Parameters.AddWithValue("$id", visit.Id.ToString("N"));
        sql.ExecuteNonQuery();
        Reject(() => store.LoadVisit(index.Id, a), "Mismatched metadata and visit payload rejected");
    }
}
