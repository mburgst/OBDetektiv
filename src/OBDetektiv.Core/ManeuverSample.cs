namespace OBDetektiv.Core;

// Keep section summaries shared by all findings for this match. Never retain the recording or its frames.
internal sealed record ManeuverSample(string Source, ManeuverMatch Match, IEnumerable<ManeuverMatch> LowerLoad,
    IReadOnlyList<ManeuverMatch> WarmDrive, IReadOnlyList<PressureCheck> EngineOff)
{
    internal static bool LowerDrive(ManeuverSection s) =>
        s.Motion is DrivingMotion.Steady or DrivingMotion.Accelerating &&
        s.LoadBand is OperatingState.LowLoad or OperatingState.PartLoad;

    internal static bool WarmLoadedDrive(ManeuverSection s) =>
        s.Motion is DrivingMotion.Steady or DrivingMotion.Accelerating &&
        s.Temperature == EngineTemperatureState.Warm && s.LoadBand is OperatingState.PartLoad or OperatingState.HighLoad;

    internal static IEnumerable<ManeuverSample> Collect(TelemetryRecording reference, TelemetryRecording candidate,
        IReadOnlyList<ManeuverMatch> pairs)
    {
        var lower = pairs.Where(p => LowerDrive(p.Before!))
            .ToLookup(p => (p.Before!.Motion, p.Before.Temperature));
        var warm = pairs.Where(p => WarmLoadedDrive(p.Before!)).ToArray();
        var stopped = pairs.Where(p => p.Before!.Motion == DrivingMotion.Stationary)
            .ToDictionary(p => p.Before!.FirstFrame, p => new PressureCheck(
                Offset(reference, p.Before!), Offset(candidate, p.After!)));
        var allStops = stopped.Values.ToArray();
        foreach (var pair in pairs)
        {
            var section = pair.Before!;
            yield return new(candidate.Source, pair, lower[(section.Motion, section.Temperature)], warm,
                stopped.TryGetValue(section.FirstFrame, out var current) ? [current] : allStops);
        }
    }

    // Unknown response times establish frame membership only. A single missing or shifted pair
    // prevents a verdict, and opposite offsets cannot cancel by averaging.
    private static PressureRange? Offset(TelemetryRecording recording, ManeuverSection section)
    {
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        for (int i = section.FirstFrame - 1; i < section.LastFrame; i++)
        {
            var frame = recording.Frames[i];
            var map = frame.Values.FirstOrDefault(m => m.Id == "map");
            if (map?.ReceivedUtc == null || !ObservationCoverage.PressurePair(frame) ||
                map.Value is not double pressure || !ManeuverDiagnostics.InRange("map", pressure) ||
                ObservationCoverage.Value(frame, "baro") is not double baro || !ManeuverDiagnostics.InRange("baro", baro))
                return null;
            min = Math.Min(min, pressure - baro);
            max = Math.Max(max, pressure - baro);
        }
        return new(min, max);
    }
}

internal sealed record PressureCheck(PressureRange? Reference, PressureRange? Candidate);
internal sealed record PressureRange(double Min, double Max)
{
    public bool Close => Min >= -LiveAnalysis.KeyOnPressureNoticeKpa && Max <= LiveAnalysis.KeyOnPressureNoticeKpa;
    public bool Higher => Min > LiveAnalysis.KeyOnPressureAbnormalKpa;
    public bool Lower => Max < -LiveAnalysis.KeyOnPressureAbnormalKpa;
}
