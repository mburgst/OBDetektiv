using Microsoft.Data.Sqlite;
using OBDetektiv.Core;
using OBDetektiv.History;

internal static class VisitVersionChecks
{
    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static bool Rejected(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { return true; }
        return false;
    }

    internal static void Upgrade(string root, VisitSnapshot empty, Action<bool, string> check)
    {
        var path = Path.Combine(root, "legacy-visit.db");
        using var connection = Open(path);
        using var sql = connection.CreateCommand();
        foreach (var script in new[] { "schema.sql", "schema-v1-to-v2.sql", "schema-v2-to-v3.sql" })
        {
            using var stream = typeof(HistoryStore).Assembly.GetManifestResourceStream("OBDetektiv.History." + script)!;
            using var reader = new StreamReader(stream);
            sql.CommandText = reader.ReadToEnd();
            sql.ExecuteNonQuery();
        }
        sql.CommandText = "INSERT INTO visits VALUES($id,NULL,$time,$time,7,'Empty','',$bytes)";
        sql.Parameters.AddWithValue("$id", empty.Id.ToString("N"));
        sql.Parameters.AddWithValue("$time", empty.Started.ToUniversalTime().ToString("O"));
        sql.Parameters.AddWithValue("$bytes", VisitCodec.Encode(empty));
        sql.ExecuteNonQuery();

        var store = new HistoryStore(path);
        check(store.VisitVersions(empty.Id, null) is [{ Revision: 7 }] &&
            store.LoadVisit(empty.Id, null, 7).Snapshot == empty && HistoryBackup.Verify(path).SchemaVersion == 3,
            "Reading a legacy visit lists only the actual saved state without migration");
        check(Rejected(() => store.SaveVisit(empty with { Started = empty.Started.AddSeconds(1) }, 7)) &&
            HistoryBackup.Verify(path).SchemaVersion == 3, "Failed update rolls back the migration and archive");
        var import = empty with { Origin = VisitOrigin.Import, Recording = new(Guid.NewGuid(), Telemetry.MakeDemo(160, false)) };
        store.SaveVisit(import, 7);
        check(HistoryBackup.Verify(path).SchemaVersion == 4 && store.LoadVisit(empty.Id, null, 7).Snapshot == empty &&
            Rejected(() => store.LoadVisit(empty.Id, null, 6)), "First update retains the legacy revision without inventing missing versions");
        check(store.CompareVisitVersions(empty.Id, null, 7, 8).Any(c => c.Field == "Messreihe" &&
            c.Before == "Nicht erfasst" && c.After.Contains("160 Messrahmen")) &&
            Rejected(() => store.CompareVisitVersions(empty.Id, null, 6, 8)),
            "Compare an unassigned visit across migration without substituting a missing revision");
        var added = store.InspectVisitVersions(empty.Id, null, 7, 8).SeriesDetails;
        var lastPage = added.Page(added.Page(1).PageCount);
        check(added.Count == 160 * ObdMode01.Pids.Count && lastPage.Rows[^1].Field.StartsWith("Messrahmen 160 ·") &&
            lastPage.Rows.All(row => row.Before == "Rahmen nicht vorhanden"),
            "All added samples remain accessible across archived pages without inventing previous values");
        check(Rejected(() => store.SaveVisit(empty, 8)) && store.VisitVersions(empty.Id, null).Count == 2,
            "Ordinary writes cannot reclassify evidence or leave an archive on failure");

        store.SaveVisit(import with { Notes = "Neu" }, 8);
        store.SaveVisit(import with { Notes = "Noch neuer" }, 9);
        sql.CommandText = "SELECT sum(length(data)) FROM visit_blocks";
        var size = VisitCodec.Encode(import).Length;
        check(size > 32768 && (long)sql.ExecuteScalar()! < size + 4096 &&
            store.LoadVisit(empty.Id, null, 9).Snapshot.Recording!.Value.Frames.Count == 160,
            "Note edits share large unchanged recordings across archived versions");
        var back = store.RestoreVisitVersion(empty.Id, null, 7, 10);
        var forward = store.RestoreVisitVersion(empty.Id, null, 10, 11);
        check(back.Snapshot == empty && forward.Snapshot.Origin == VisitOrigin.Import &&
            forward.Snapshot.Notes == "Noch neuer" && forward.Snapshot.Recording!.Acquisition == import.Recording!.Acquisition,
            "Unassigned visit can return to notes only and recover its import without mixing sources");
    }

    internal static void Restore(string path, VisitIndex original, VisitSnapshot edit, string other, Action<bool, string> check)
    {
        var store = new HistoryStore(path);
        var profile = original.ProfileId;
        var id = original.Id;
        var list = store.VisitVersions(id, profile);
        check(list is [{ Revision: 2 }, { Revision: 1 }] && list[1] == original &&
            store.VisitVersions(id, other).Count == 0 && store.VisitVersions(id, null).Count == 0,
            "Backup lists only the requested visit versions in descending order");
        check(Rejected(() => store.LoadVisit(id, other, 1)) && Rejected(() => store.RestoreVisitVersion(id, null, 1, 2)) &&
            Rejected(() => store.RestoreVisitVersion(id, other, 1, 2)) && Rejected(() => store.RestoreVisitVersion(id, profile, 2, 2)) &&
            Rejected(() => store.RestoreVisitVersion(id, profile, 1, 3)) && list.SequenceEqual(store.VisitVersions(id, profile)),
            "Wrong scope, current version and stale revision cannot restore or change history");

        var first = store.LoadVisit(id, profile, 1);
        var changes = store.CompareVisitVersions(id, profile, 1, 2);
        check(changes is [{ Field: "Notizen", After: "Weiter" }, { Field: "Starttest · Erfassung" }] &&
            store.VisitVersions(id, profile).SequenceEqual(list), "Comparison detects notes and capture context without writing");
        check(Rejected(() => store.CompareVisitVersions(id, other, 1, 2)) &&
            Rejected(() => store.CompareVisitVersions(id, null, 1, 2)) &&
            Rejected(() => store.CompareVisitVersions(id, profile, 1, 1)) &&
            Rejected(() => store.CompareVisitVersions(id, profile, 2, 1)) &&
            Rejected(() => VisitComparison.Compare(edit, edit with { Id = Guid.NewGuid() })) &&
            Rejected(() => VisitComparison.Compare(edit, edit with { ProfileId = null })),
            "Version comparisons reject wrong profiles, other visits, reversed and identical revisions");
        CompareEvidence(first.Snapshot, check);
        CompareSeries(first.Snapshot, check);
        var restored = store.RestoreVisitVersion(id, profile, 1, 2);
        check(restored.Index is { Revision: 3, RestoredFrom: 1 } && restored.Snapshot.Started.EqualsExact(edit.Started) &&
            restored.Snapshot.Battery!.Acquisition != edit.Battery!.Acquisition &&
            VisitCodec.Encode(first.Snapshot).SequenceEqual(VisitCodec.Encode(restored.Snapshot)) &&
            VisitCodec.Encode(store.LoadVisit(id, profile, 2).Snapshot).SequenceEqual(VisitCodec.Encode(edit)),
            "Restoring appends an exact new revision and keeps the intervening measurements");
        check(Rejected(() => store.RestoreVisitVersion(id, profile, 1, 2)) && Rejected(() => store.SaveVisit(edit, 2)),
            "A second window cannot overwrite a restored version");
        store.SaveVisit(restored.Snapshot with { Notes = "Nachtrag" }, 3);
        check(store.CompareVisitVersions(id, profile, 1, 3).Count == 0 &&
            store.CompareVisitVersions(id, profile, 3, 4) is [{ Field: "Notizen", After: "Nachtrag" }],
            "Equivalent archived snapshots have no differences despite distinct save and restore metadata");
        check(new HistoryStore(path).VisitVersions(id, profile) is
            [{ Revision: 4, RestoredFrom: null }, { Revision: 3, RestoredFrom: 1 }, { Revision: 2 }, { Revision: 1 }],
            "Subsequent edits retain the restore provenance after reopening");

        using var connection = Open(path);
        using var sql = connection.CreateCommand();
        sql.CommandText = "UPDATE visit_blocks SET data=x'00' WHERE id=$id";
        sql.Parameters.AddWithValue("$id", id.ToString("N"));
        sql.ExecuteNonQuery();
        check(Rejected(() => store.LoadVisit(id, profile, 1)) && Rejected(() => store.RestoreVisitVersion(id, profile, 1, 4)) &&
            Rejected(() => store.CompareVisitVersions(id, profile, 1, 4)) &&
            store.LoadVisit(id, profile).Snapshot.Notes == "Nachtrag" && store.VisitVersions(id, profile).Count == 4,
            "Damaged archived data never replaces the independently readable current visit");
    }

    private static void CompareSeries(VisitSnapshot visit, Action<bool, string> check)
    {
        var recording = Telemetry.MakeDemo(5);
        var run = Guid.NewGuid();
        VisitSnapshot WithFrames(IReadOnlyList<TelemetryFrame> frames) =>
            visit with { Recording = new(run, recording with { Frames = frames }) };
        var before = WithFrames(recording.Frames);
        var changed = recording.Frames.Select((frame, i) => frame with
        {
            CapturedAt = i == 4 ? frame.CapturedAt.AddTicks(1) : frame.CapturedAt,
            Values = frame.Values.Select(m => m with { Value = m.Value + 1 }).Reverse().ToArray()
        }).ToArray();
        var details = VisitComparison.Inspect(before, WithFrames(changed)).SeriesDetails;
        var page = details.Page(1);
        var rows = Enumerable.Range(1, page.PageCount).SelectMany(n => details.Page(n).Rows).ToArray();
        check(page.Total == 41 && page.PageCount == 3 && details.Page(3).Rows.Count == 1 &&
            rows.Length == page.Total && rows.Select(r => r.Field).Distinct().Count() == page.Total &&
            rows.All(r => r.Before != r.After), "Every changed sample and timestamp appears exactly once over all pages");
        check(details.Page(1, "Rahmenzeit").Rows is [{ Field: "Messrahmen 5 · Zeit" }] &&
            details.Page(1, "Drehzahl").Rows.Select(r => r.Field).SequenceEqual(
                Enumerable.Range(1, 5).Select(n => $"Messrahmen {n} · Drehzahl (rpm)")),
            "Filtered pages retain the original frame numbers");

        var frame = recording.Frames[0];
        var one = WithFrames([frame]);
        var reordered = WithFrames([frame with { Values = frame.Values.Reverse().ToArray() }]);
        var equal = VisitComparison.Inspect(one, reordered);
        check(equal.Summary.Count == 0 && equal.SeriesDetails.Page(1) is { Total: 0, Rows.Count: 0 },
            "Reordering measurements with the same IDs is not a data change");
        var values = frame.Values.ToArray();
        values[0] = values[0] with { ReceivedUtc = frame.CapturedAt };
        values[4] = values[4] with { Value = null, Quality = "no-response" };
        var extra = ObdMode01.Missing(ObdMode01.Extra[0], "unsupported");
        var edited = WithFrames([frame with { Values = [.. values, extra] }]);
        var differences = VisitComparison.Inspect(one, edited).SeriesDetails.Page(1).Rows;
        check(differences.Count == 3 && differences[0].After.Contains("Antwort") &&
            differences[1].Before.StartsWith("0 km/h") && differences[1].After.Contains("Kein Wert") &&
            differences[1].After.Contains("no-response") && differences[2].Before.Contains("nicht enthalten") &&
            differences[2].After.Contains("unsupported"), "Response times, zero, unavailable and omitted readings are distinct");
        check(VisitComparison.Inspect(edited, one).SeriesDetails.Page(1).Rows[^1].After.Contains("nicht enthalten") &&
            VisitComparison.Inspect(before, one).SeriesDetails.Page(1).Rows.All(r => r.After == "Rahmen nicht vorhanden"),
            "Removed channels and removed frames have different descriptions");
    }

    private static void CompareEvidence(VisitSnapshot visit, Action<bool, string> check)
    {
        var faults = visit.Faults!;
        var sections = faults.Value.Sections.ToArray();
        VisitSnapshot WithPending(bool read)
        {
            sections[1] = sections[1] with { Read = read, Codes = [], Note = "" };
            return visit with { Faults = faults with { Value = faults.Value with { Sections = sections.ToArray() } } };
        }
        var unread = WithPending(false);
        var empty = WithPending(true);
        check(VisitComparison.Compare(unread, empty).Any(c => c.Before == "Nicht gelesen" && c.After == "Keine Codes"),
            "Unread and positive-empty fault sections remain distinct");
        var recording = visit.Recording!;
        var frames = recording.Value.Frames.ToArray();
        var values = frames[^1].Values.ToArray();
        values[0] = values[0] with { Value = 123.45, Quality = "test-quality" };
        frames[^1] = frames[^1] with { Values = values };
        var altered = visit with { Recording = recording with { Value = recording.Value with { Frames = frames } } };
        check(VisitComparison.Compare(visit, altered) is [{ After: var value }] &&
            value.Contains("test-quality") && value.Contains(values[0].Unit), "Same-length recording detects changed value and quality");
        var battery = visit.Battery!;
        var b = battery.Value;
        var points = b.Points.ToArray();
        points[^1] = points[^1] with { Volts = 8.123 };
        var curve = new VisitBattery(b.Source, b.State, b.Message, b.CapturedUtc, points);
        var data = visit.Data!;
        var changed = visit with { Battery = battery with { Value = curve },
            Data = data with { Value = data.Value with { FreezeFrameDtc = "P0192" } } };
        check(VisitComparison.Compare(visit, changed) is [{ Field: "Freeze-Frame-Code" }, { Field: "Spannungskurve" }],
            "Equal sample counts do not hide changes to battery or freeze frame");
        var removed = VisitComparison.Inspect(visit, visit with { Battery = null, Data = null }).SeriesDetails;
        check(removed.Page(1, "Spannungskurve").Total == b.Points.Count &&
            removed.Page(1, "Freeze Frame").Total == data.Value.FreezeFrame.Count,
            "The same paging API exposes all voltage and freeze frame samples");
        string prefix = new('a', 1000);
        check(VisitComparison.Compare(visit with { Notes = prefix + " eins" }, visit with { Notes = prefix + " zwei" })
            is [{ Before: var left, After: var right }] && left.EndsWith("eins") && right.EndsWith("zwei") && right.Length < 100,
            "Long notes show the changed text instead of the unchanged prefix");
        const string vin = "WAUZZZ8R9AA123456";
        var privateNote = visit with { Notes = "Test " + vin };
        check(VisitComparison.Compare(visit, privateNote) is [{ Field: "Notizen", After: var masked }] &&
            masked.Contains(VinMask.Placeholder) && !masked.Contains(vin), "Comparison masks VIN in free text");
    }
}
