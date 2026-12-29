using OBDetektiv.Core;

internal static class OfflineSeriesLimits
{
    internal static void Run(Action<bool, string> check)
    {
        var rpm = new Measurement("rpm", "Drehzahl", "1/min", null, "unsupported");
        var frame = new TelemetryFrame(DateTimeOffset.UnixEpoch, [new("speed", "Geschwindigkeit", "km/h", 0, "ok"), rpm]);
        check(ObservationCoverage.RequireColumn(frame, "rpm") == rpm && ObservationCoverage.Value(frame, "speed") == 0 &&
            ObservationCoverage.Find(frame, "baro") == null, "Unsupported reading, stopped vehicle and absent optional column are distinct");
        try { ObservationCoverage.RequireColumn(frame, "map"); check(false, "Missing MAP entry accepted"); }
        catch (InvalidDataException ex) { check(ex.Message.Contains("Messgröße"), "A missing mandatory column fails closed"); }

        check(!TimeSeriesDiagnostics.ComparableInterval(-1, 5) && !TimeSeriesDiagnostics.ComparableInterval(0, 5) &&
            TimeSeriesDiagnostics.ComparableInterval(5, 5) && !TimeSeriesDiagnostics.ComparableInterval(5.001, 5),
            "Only strictly positive intervals up to the configured gap are comparable");
        var first = TimeSeriesDiagnostics.LargestJump(null, 1, -8, 2);
        check(first == new SeriesJump(0, 1, -8, 2, -4) &&
            TimeSeriesDiagnostics.LargestJump(first, 2, 8, 0.5) == first &&
            TimeSeriesDiagnostics.LargestJump(first, 3, 10, 5) == new SeriesJump(2, 3, 10, 5, 2),
            "Largest absolute jump keeps the earlier tie and its signed rate");
        check(TimeSeriesDiagnostics.LargestJump(first, 2, double.MaxValue, 0.25) == first &&
            TimeSeriesDiagnostics.LargestJump(null, 1, 0, 0) == null, "An infinite or undefined rate never displaces a real observation");

        var moments = new SignalCorrelation.Moments();
        foreach (var x in new[] { -1e200, 0d, 1e200 }) moments.Add(x, x);
        check(moments.Result() is { Pairs: 3, Pearson: null, Status: "numeric-limit" },
            "Overflow of finite sample products cannot be displayed as a correlation");
    }
}
