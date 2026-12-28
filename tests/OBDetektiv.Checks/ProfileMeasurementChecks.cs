using OBDetektiv.Core;
using OBDetektiv.History;

internal static class ProfileMeasurementChecks
{
    internal static void Verify(HistoryStore store, VisitSnapshot first, VisitSnapshot second, VisitSnapshot third,
        Action<bool, string> check)
    {
        string AddProfile() => store.AddVehicle("Same", "Test", "unknown", 2010, "unknown").Id;
        string profile = AddProfile();
        Guid id = Guid.NewGuid();
        VisitSnapshot Assign(VisitSnapshot snapshot) => snapshot with { Id = id, ProfileId = profile };
        store.SaveVisit(Assign(first), 0);
        store.SaveVisit(Assign(second), 1);
        var head = store.SaveVisit(Assign(third), 2);
        ManeuverRecurrence Review() => new HistoryStore(store.DatabasePath).ReviewVisitManeuvers(id, profile);
        var before = Review();
        check(before.DetectedSources is [{ Source: CountercheckSource.Basic, Revision: 3 }] &&
            store.ReviewVisitManeuvers(first.Id, null).DetectedSources == null,
            "Only assigned profiles have an observation history");

        var extra = AddBarometer(third.Recording!.Value);
        var other = Assign(third) with { Id = Guid.NewGuid(), Recording = new(Guid.NewGuid(), extra) };
        void Save(TelemetryRecording recording) => store.SaveVisit(other with
            { Id = Guid.NewGuid(), Recording = new(Guid.NewGuid(), recording) }, 0);
        store.SaveVisit(other with { Id = Guid.NewGuid(), ProfileId = AddProfile() }, 0);
        store.SaveVisit(other with { Origin = VisitOrigin.Import, Id = Guid.NewGuid() }, 0);
        store.SaveVisit(other with { Vehicle = "Elsewhere", Id = Guid.NewGuid() }, 0);
        Save(extra with { Vehicle = "Other recording" });
        Save(extra with { Stop = new("map", "timeout") });
        Save(AddBarometer(third.Recording.Value, 256));
        Save(AddBarometer(third.Recording.Value, null));
        check(Review().DetectedSources is [{ Source: CountercheckSource.Basic }],
            "Foreign assignments, origins, vehicle mismatches, stops, unsupported and out-of-range channels do not count");

        var split = extra with { Frames = extra.Frames.Select((f, index) => f with
        {
            Values = f.Values.Select(m => m.Id == (index % 2 == 0 ? "maf" : "baro")
                ? m with { Value = null, Quality = "no-response" } : m).ToArray()
        }).ToArray() };
        Telemetry.Validate(split);
        var observations = new ProfileMeasurements();
        var channels = new ManeuverCapturePlan("air-path", ManeuverCaptureKind.Recording, "", "",
            [new("maf", "", "", false), new("baro", "", "", false)]);
        observations.Observe(1, other with { Recording = new(Guid.NewGuid(), split) });
        check(observations.Sources().Count == 2 && observations.Find(channels) == null,
            "Extended capability alone never combines separate frames to satisfy a channel set");

        var saved = store.SaveVisit(other, 0);
        store.SaveVisit(other with { Recording = first.Recording }, 1);
        var after = Review();
        check(after.DetectedSources is [_, { Source: CountercheckSource.Extended, Revision: 1 } match] &&
            match.VisitId == saved.Id && match.CapturedAt == extra.Frames[^1].CapturedAt &&
            match.Frame == extra.Frames.Count && before.ReviewId == after.ReviewId &&
            before.Recordings.SequenceEqual(after.Recordings) && store.LoadVisit(id, profile).Index == head &&
            store.GetCountercheckResources(profile) == new CountercheckResources(),
            "A different visit's archived series supplies actual timing and provenance without changing the diagnosis");

        var copy = Path.Combine(Path.GetDirectoryName(store.DatabasePath)!, "damaged-observation.db");
        HistoryBackup.Copy(store.DatabasePath, copy);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = copy, Pooling = false }.ToString()))
        {
            db.Open();
            using var damage = db.CreateCommand();
            damage.CommandText = "UPDATE visits SET payload=x'01' WHERE id=$id";
            damage.Parameters.AddWithValue("$id", saved.Id.ToString("N"));
            check(damage.ExecuteNonQuery() == 1, "Only the optional test visit is damaged");
        }
        var partial = new HistoryStore(copy).ReviewVisitManeuvers(id, profile);
        check(partial.UnreadableProfileVersions == 1 && partial.ReviewId == after.ReviewId,
            "An unreadable optional visit is reported and does not block the valid comparison");

        var otherSource = extra with { Source = ElmLive.Source };
        var imported = new[] { first, second, third }.Select(v => v with
            { Origin = VisitOrigin.Import, ProfileId = profile }).ToArray();
        var report = ManeuverRecurrence.Analyze(imported[0], false, 0, imported.Select((v, i) => (i + 1L, v)),
            profileHistory: [(1, other with { Origin = VisitOrigin.Import, Recording = new(Guid.NewGuid(), otherSource) })]);
        check(report.DetectedSources is [{ Source: CountercheckSource.Basic }],
            "Different telemetry sources remain separate even for the same import origin");

        for (int i = 0; i < ManeuverRecurrence.WindowSize; i++)
            store.SaveVisit(other with { Recording = null }, i + 2);
        check(Review().DetectedSources is [{ Source: CountercheckSource.Basic }],
            "Old profile hints expire outside the bounded history without losing the comparison's own frames");
        Pressure(first, check);
        var controlDb = new HistoryStore(Path.Combine(Path.GetDirectoryName(copy)!, "controls.db"));
        ControlProfileChecks.Verify(controlDb, [first, second, third], check);
    }

    private static TelemetryRecording AddBarometer(TelemetryRecording recording, double? pressure = 100)
    {
        var pid = ObdMode01.Find("baro")!;
        var baro = new Measurement(pid.Key, pid.Label, pid.Unit, pressure, pressure == null ? "unsupported" : "ok");
        return recording with { Frames = recording.Frames.Select(f => f with { Values = [.. f.Values, baro] }).ToArray() };
    }

    private static void Pressure(VisitSnapshot sample, Action<bool, string> check)
    {
        var time = DateTimeOffset.UnixEpoch.AddDays(1);
        var recording = AddBarometer(sample.Recording!.Value) with { Source = ElmLive.Source };
        var observations = new ProfileMeasurements();
        var plan = new ManeuverCapturePlan("pressure-reference", ManeuverCaptureKind.Pair, "", "", []);
        void Observe(DateTimeOffset? map, DateTimeOffset? baro, double speed = 0, double rpm = 0)
        {
            var values = recording.Frames[0].Values.Select(m => m.Id switch
            {
                "speed" => m with { Value = speed },
                "rpm" => m with { Value = rpm },
                "map" => m with { ReceivedUtc = map },
                "baro" => m with { ReceivedUtc = baro },
                _ => m
            }).ToArray();
            var series = recording with { Frames = [new(time, values)] };
            Telemetry.Validate(series);
            observations.Observe(1, sample with { Origin = VisitOrigin.Experimental, Recording = new(Guid.NewGuid(), series) });
        }

        observations.Observe(1, sample with { Recording = null });
        var incomplete = recording with
        {
            Frames = [new(time, recording.Frames[0].Values.Select(m => m.Id == "coolant"
                ? m with { Value = null, Quality = "invalid-response" } : m).ToArray())]
        };
        Telemetry.Validate(incomplete);
        observations.Observe(2, sample with { Origin = VisitOrigin.Experimental, Recording = new(Guid.NewGuid(), incomplete) });
        check(observations.Sources().Count == 0, "A missing series or incomplete operating context does not establish a recording source");

        Observe(null, null);
        Observe(time, time.AddTicks(-1));
        Observe(time, time, speed: 1);
        Observe(time, time, rpm: 1);
        check(observations.Find(plan) == null, "Unknown or shifted pair times, driving and running engines cannot attest a pressure pair");
        Observe(time, time);
        check(observations.Find(plan) is { Source: CountercheckSource.Pressure } && observations.Sources().Count == 3 &&
            observations.Find(plan with { CauseId = "boost-control" }) == null,
            "A synchronized stopped pair only establishes that measurement, never a documented boost target");

        var newest = time.AddSeconds(5);
        time = newest;
        Observe(time, time);
        time = time.AddSeconds(-2);
        Observe(time, time);
        check(observations.Sources().All(s => s.CapturedAt == newest) && observations.Find(plan)?.CapturedAt == newest,
            "The latest capture wins even when an older observation is read last");
    }
}
