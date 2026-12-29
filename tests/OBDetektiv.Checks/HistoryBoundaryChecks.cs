using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using OBDetektiv.Core;
using OBDetektiv.History;

internal static class HistoryBoundaryChecks
{
    internal static void Run(string folder, DiagnosticReport earlier, DiagnosticReport later, Action<bool, string> check)
    {
        check(HistoryStore.ParseCapture("2026-12-01T00:00:00Z").Offset == TimeSpan.Zero &&
            HistoryStore.ParseCapture("2026-11-30T21:00:00-03:00").ToUniversalTime() ==
            HistoryStore.ParseCapture("2026-12-01T00:00:00Z"), "A negative offset preserves the same capture instant");
        foreach (string time in new[] { "2026-12-01", "2026-30-31T12:00:00Z", "2026-12-01T12:00:00+0000", "2026-12-01T12:00:00.000" })
        {
            try { HistoryStore.ParseCapture(time); check(false, "Invalid capture timestamp"); }
            catch (InvalidDataException) { check(true, $"Reject an invalid or ambiguous local time {time}"); }
        }
        var path = Path.Combine(folder, "boundaries.db");
        var store = new HistoryStore(path);
        string profile = store.AddVehicle("Private", "Model", "Series", 2010, "Unknown").Id;
        var start = DateTimeOffset.UnixEpoch;
        var first = store.Add(profile, "cruise", ReportJson.Serialize(earlier with { CreatedAt = start }), "Demo A");
        var last = store.Add(profile, "cruise", ReportJson.Serialize(later with { CreatedAt = start.AddDays(1) }), "Demo B");
        var comparison = store.Compare(first.Id, last.Id);
        using var detail = JsonDocument.Parse(ReportJson.Serialize(comparison));
        var resume = detail.RootElement.GetProperty("result").EnumerateArray().Single(x =>
            x.GetProperty("step").GetString() == "resume");
        check(comparison is { Kind: "cruise", Source: "simulation" } &&
            resume.GetProperty("before").GetRawText() != resume.GetProperty("after").GetRawText(),
            "Simulated cruise steps are paired by identifier and retain their distinct observations");
        check(HistoryAdvice.Review(store, first.Id, "cruise") is { Historical: true, CapturedAt: var when } &&
            when == start, "Historical cruise advice keeps the recorded time");
        var note = store.Maintenance(profile, "private", "First", mileage: null, date: start);
        var other = store.Maintenance(profile, "private", "Second", mileage: null, date: start.AddMinutes(1));
        try { store.Compare(note.Id, other.Id); check(false, "Unexpected comparison of notes"); }
        catch (InvalidOperationException ex) { check(ex.Message.Contains("Wartungsnotizen"), "Chronological notes are not measurements"); }
        try { store.Add(profile, "unknown", "{}", "Future"); check(false, "Accepted unknown history kind"); }
        catch (InvalidDataException ex) { check(ex.Message.Contains("Sitzungsart"), "Unknown kind refused before insertion"); }
        foreach (var bytes in new[] { new byte[] { 0x43, 0 }, new byte[] { 0x43, 1, 1, 0x33 } })
        {
            var faults = ObdFaults.Parse(bytes, "obd-mode03-experimental", "7E8");
            var item = store.Add(profile, "faults", ReportJson.Serialize(faults), "Private", captured: start);
            var advice = HistoryAdvice.Review(store, item.Id, "faults");
            check(advice.Historical && advice.EntryId == item.Id && advice.CapturedAt == start,
                "Fault advice remains bound to its historical entry");
            var json = ReportJson.Serialize(store.ShareSummary(item.Id));
            using var summary = JsonDocument.Parse(json);
            var data = summary.RootElement.GetProperty("summary");
            check(summary.RootElement.GetProperty("source").GetString() == "unverified-obd-mode03-7E8" &&
                data.EnumerateObject().Single().Name == "count" && data.GetProperty("count").GetInt32() == faults.Codes.Count &&
                !json.Contains("P0133") && !json.Contains("Private") && !json.Contains(item.Id),
                $"Share only a fault count for {faults.Codes.Count} reported codes");
        }

        HistoryItem Series(int day, bool missing)
        {
            var demo = Telemetry.MakeDemo(1);
            var frame = demo.Frames[0] with
            {
                CapturedAt = start.AddDays(day),
                Values = demo.Frames[0].Values.Select(m => missing && m.Id == "coolant" ?
                    m with { Value = null, Quality = "no-response" } : m with { Quality = "ok" }).ToArray()
            };
            var series = demo with { Source = ElmLive.SimulationSource, Frames = [frame] };
            return store.Add(profile, "telemetry", ReportJson.Serialize(series), "Demo");
        }
        var faultsOnly = store.Add(profile, "faults", ReportJson.Serialize(
            ObdFaults.Parse([0x43, 0], "obd-mode03-experimental", "7E8")), "Demo", captured: start.AddMinutes(2));
        foreach (var (a,b) in new[] { (faultsOnly, faultsOnly), (note, faultsOnly), (faultsOnly, other) })
        {
            try { HistoryFaultCases.Create(store, a.Id, b.Id); check(false, "Non-comparable history pair"); }
            catch (InvalidDataException) { check(true, "Refuse self-comparison and either non-fault slot"); }
        }
        var measured = Series(1, false);
        var gap = Series(2, true);
        var repeated = Series(3, false);
        using var equal = JsonDocument.Parse(ReportJson.Serialize(store.Compare(measured.Id, repeated.Id).Result));
        check(equal.RootElement.GetProperty("meanChange").GetDouble() == 0, "Equal measurements produce a known zero change");
        foreach (var (before, after) in new[] { (measured, gap), (gap, repeated) })
        {
            using var reading = JsonDocument.Parse(ReportJson.Serialize(store.Compare(before.Id, after.Id).Result));
            check(!reading.RootElement.TryGetProperty("meanChange", out var delta) || delta.ValueKind == JsonValueKind.Null,
                $"No mean change across the missing measurement on day {before.CapturedAt.Day}");
        }

        var visit = new VisitSnapshot(Guid.NewGuid(), null, start, VisitOrigin.Empty, "", "A", "", "", "",
            null, "", null, null, null, null);
        store.SaveVisit(visit, 0);
        var selected = visit with { Id = Guid.NewGuid(), ProfileId = profile };
        var older = selected with { Id = Guid.NewGuid() };
        store.SaveVisit(older, 0);
        store.SaveVisit(selected, 0);
        var anchor = store.LoadVisit(selected.Id, profile);
        using (var chosen = store.SelectedRecordings(anchor, [anchor.Index], default).GetEnumerator())
        using (var otherVisits = store.OtherRecordings(anchor.Index, [anchor.Index], default,
                   () => throw new Exception("intact profile observation was skipped")).GetEnumerator())
        {
            check(chosen.MoveNext() && chosen.Current.Item2.Id == selected.Id &&
                otherVisits.MoveNext() && otherVisits.Current.Item2.Id == older.Id,
                "Selection and supplemental history are disjoint and scoped to the profile");
            check(!chosen.MoveNext() && !otherVisits.MoveNext(), "Both visit readers are exhausted");
            store.SaveVisit(older with { Id = Guid.NewGuid() }, 0);
            check(!chosen.MoveNext() && !otherVisits.MoveNext(),
                "Polling completed readers never restarts the selection after a concurrent insert");
        }
        using var reader = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Pooling = false, ForeignKeys = true }.ToString());
        reader.Open();
        // Keep the observing connection open. SQLite data_version is local to this connection.
        foreach (bool deferred in new[] { true, false })
        {
            var version = new HistoryStore.ReviewVersion(reader);
            var concurrent = new HistoryStore(path).Maintenance(profile, "Other editor", "Separate commit", null);
            using (var transaction = reader.BeginTransaction(deferred))
            {
                try { version.Verify(transaction); check(false, "Accepted a review across a competing commit"); }
                catch (InvalidOperationException ex)
                {
                    check(ex.Message.Contains("erneut öffnen"), $"Concurrent commit invalidates the review before {(deferred ? "reading" : "writing")}");
                }
            }
            var current = new HistoryStore.ReviewVersion(reader);
            using var fresh = reader.BeginTransaction(deferred);
            current.Verify(fresh);
            fresh.Commit();
            check(store.Get(concurrent.Id).Item == concurrent, "Rollback retains the other connection's committed entry");
        }

        using var archive = reader.BeginTransaction();
        string id = visit.Id.ToString("N");
        byte[] payload = new byte[32769];
        payload[^1] = 1;
        var digest = SHA256.HashData(payload);
        var index = VisitBlocks.Store(archive, id, payload);
        check(index.Length == 64 && VisitBlocks.Read(archive, id, payload.Length, digest, index).SequenceEqual(payload),
            "An unaligned payload spanning a full block and one byte round-trips");
        foreach (var (size, bytes) in new (int, int)[]
            { (0, 32), (-1, 32), (VisitCodec.MaxBytes + 1, 32), (1, 0), (1, 31), (1, 33), (1, VisitBlocks.MaxIndexBytes + 32) })
        {
            try { VisitBlocks.Read(archive, id, size, digest, new byte[bytes]); check(false, "Invalid archive dimensions"); }
            catch (InvalidDataException ex)
            {
                check(ex.Message.Contains("Speicherstand"), $"Archive refuses payload size {size} with index size {bytes}");
            }
        }
        archive.Rollback();

        // Simulate corruption on disk after validation. Both readers must
        // fail before the absent payload can be interpreted as zero codes.
        var laterFaults = store.Add(profile, "faults", ReportJson.Serialize(
            ObdFaults.Parse([0x43, 0], "obd-mode03-experimental", "7E8")), "Demo", captured: start.AddMinutes(3));
        using var damage = reader.CreateCommand();
        damage.CommandText = "UPDATE entries SET payload='null' WHERE id=$id";
        damage.Parameters.AddWithValue("$id", faultsOnly.Id);
        check(damage.ExecuteNonQuery() == 1, "Changed exactly one synthetic history entry");
        foreach (Action read in new Action[] {
            () => HistoryAdvice.Review(store, faultsOnly.Id, "faults"),
            () => HistoryFaultCases.Create(store, faultsOnly.Id, laterFaults.Id) })
        {
            try { read(); check(false, "Accepted empty stored response"); }
            catch (InvalidDataException ex) { check(ex.Message == "Leere Daten.", "Empty stored payload is not an empty fault memory"); }
        }
        check(store.Get(laterFaults.Id).Item == laterFaults, "A damaged entry cannot invalidate a later positive response");
    }
}
