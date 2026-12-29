using OBDetektiv.Core;

internal static class OfflineMeasurementContractChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var at = DateTimeOffset.UnixEpoch;
        var map = new Measurement("map", "MAP", "kPa", 103, "ok") { ReceivedUtc = at };
        var baro = new Measurement("baro", "BARO", "kPa", 100, "ok") { ReceivedUtc = at };
        TelemetryFrame Frame(params Measurement[] values) => new(at, values);
        check(ObservationCoverage.TimedPressureOffset(Frame(map, baro)) == 3,
            "Druckversatz verwendet MAP minus Luftdruck im selben Zeitpunkt");
        var legacy = Frame(map with { ReceivedUtc = null }, baro with { ReceivedUtc = null });
        check(ObservationCoverage.PairedPressures(legacy) is { Map: 103, Baro: 100, Time: null } &&
            ObservationCoverage.TimedPressureOffset(legacy) == null, "Altdaten liefern ein Rahmenpaar ohne erfundene Einzelzeit");
        var incomplete = new[] { Frame(map), Frame(baro), Frame(map with { Value = null }, baro),
            Frame(map, baro with { Value = null }), Frame(map, baro with { ReceivedUtc = null }),
            Frame(map with { ReceivedUtc = at.AddTicks(1) }, baro) };
        check(incomplete.All(f => ObservationCoverage.PairedPressures(f) == null &&
            ObservationCoverage.TimedPressureOffset(f) == null), "Fehlende oder zeitversetzte Drücke bilden kein Paar");

        var coolant = new MetricStats("coolant", "°C", 2, 2, 20, 74, 20, 74);
        var rpm = new MetricStats("rpm", "1/min", 2, 2, 501, 800, 501, 800);
        check(RecordingReview.TemperatureChange(coolant, 1) == 54 &&
            RecordingReview.TemperatureChange(coolant with { Available = 1 }, 1) == null &&
            RecordingReview.TemperatureChange(coolant with { First = null }, 1) == null &&
            RecordingReview.TemperatureChange(coolant with { Last = null }, 1) == null &&
            RecordingReview.TemperatureChange(coolant, 0) == null, "Temperaturänderung setzt Zeit und zwei erfasste Endpunkte voraus");
        check(RecordingReview.SustainedCold(coolant, rpm, 600) &&
            !RecordingReview.SustainedCold(coolant with { Max = null }, rpm, 600) &&
            !RecordingReview.SustainedCold(coolant, rpm with { Min = null }, 600) &&
            !RecordingReview.SustainedCold(coolant with { Max = 75 }, rpm, 600) &&
            !RecordingReview.SustainedCold(coolant, rpm with { Min = 500 }, 600),
            "Kaltverlauf berücksichtigt fehlende Extrema und offene Temperaturschwellen");

        check(ElmBatteryTest.SampleCount(15) == 76 && ElmBatteryTest.SampleCount(60) == 301,
            "Batteriemessung schließt Start und Zeitgrenze bei 200 ms ein");
        var low = ObdMode01.Pids.First(p => p.Id < 0x20);
        var high = ObdMode01.Pids.First(p => p.Id > 0x20);
        byte[] next = [0x41, 0, 0, 0, 0, 1];
        check(!ElmLive.NeedsPage20([low], next) && ElmLive.NeedsPage20([low, high], next) &&
            !ElmLive.NeedsPage20([high], [0x41, 0, 0, 0, 0, 0]), "Nur benötigte und angekündigte Bitmap folgt auf Seite 00");
        var values = new Dictionary<string, Measurement>();
        check(ElmLive.FrameValue(low, [low], values) is { Value: null, Quality: "no-response" } &&
            ElmLive.FrameValue(high, [low], values) is { Value: null, Quality: "unsupported" },
            "Ausbleibende Antwort und fehlende PID-Unterstützung bleiben unterscheidbar");
        values[map.Id] = map;
        check(ReferenceEquals(ElmLive.FrameValue(ObdMode01.Pids.Single(p => p.Key == map.Id), ObdMode01.Pids, values), map),
            "Antwortzeit und Messwert bleiben im Rahmen erhalten");

        // Page 20 is present, but its final bit does not advertise page 40.
        var trace = ElmLiveLab.Run("no-voltage-pid").Result.Trace;
        var lastPage = trace.Bitmaps[0] with {
            Hex = Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes("0120\r\n7E8 06 41 20 00 00 00 00\r\r>"))
        };
        var without40 = ElmLive.Review(trace with { Bitmaps = [lastPage] }, true);
        check(without40 is { State: "ok", CompleteSamples: 5 } && without40.Unsupported.Contains("voltage"),
            "Ohne Folgebit auf Seite 20 endet die Kette auch bei vorgesehener Spannungsmessung");
        try
        {
            ElmLive.Review(trace with { Bitmaps = [lastPage, trace.Bitmaps[1]] }, true);
            check(false, "Unerwartete Seite 40 akzeptiert");
        }
        catch (InvalidDataException ex) { check(ex.Message.Contains("Bitmap"), "Zusätzliche Seite 40 wird verworfen"); }

        var session = new CruiseSession(Scenario.Healthy);
        session.Capture("on");
        session.Capture("off");
        var demo = session.Report();
        var reverse = demo.Results.Select(step => step.Id is "on" or "off"
            ? step with { Before = step.During, During = step.Before } : step).ToArray();
        var diagnosis = AdaptiveDiagnosis.CruiseDemo(demo with { Results = reverse });
        check(diagnosis.Evidence.Count(f => f.State == EvidenceState.Unexpected) == 2 &&
            diagnosis.Evidence.Single(f => f.Id == "set").State == EvidenceState.Missing,
            "Umgekehrte Schaltrichtung bleibt von unveränderten und fehlenden Signalen getrennt");
    }
}
