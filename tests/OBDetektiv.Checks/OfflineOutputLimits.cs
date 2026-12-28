using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class OfflineOutputLimits
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        void Refused(string name, Action<string> write, string expected)
        {
            string path = Path.Combine(root, name + ".json");
            try { write(path); }
            catch (InvalidDataException ex)
            {
                check(!File.Exists(path) && ex.Message.Contains(expected), $"Reject oversized {name} before writing: {ex.Message}");
                return;
            }
            check(false, $"Oversized {name} was written");
        }

        // JSON escaping can exceed the byte budget even when every individual field passes validation.
        var large = Telemetry.MakeDemo(1) with { Vehicle = new string('☃', VisitCodec.MaxBytes / 6 + 1) };
        var drive = ReferenceDrive.Create(large, "-", "same", "offline");
        Refused("reference-size", drive.SaveNew, "Referenz zu groß");
        Refused("workspace-size", path => MeasurementWorkspaces.SaveNew(
            new("autodiag.measurement-workspace.v1", large, ["rpm"], 1, 0, 0, 100, null, null), path), "Workspace zu groß");
        var visit = new VisitSnapshot(Guid.NewGuid(), null, DateTimeOffset.UnixEpoch, VisitOrigin.Example, "Demo",
            "", "", "", "", null, "", new(Guid.NewGuid(), large), null, null, null);
        Refused("visit-size", _ => VisitCodec.Encode(visit), "16 MiB");

        var start = DateTimeOffset.UnixEpoch;
        var digital = DigitalSignals.BeginManualEntry("on") with {
            Samples = Enumerable.Range(1, DigitalSignals.MaxSamples).Select(i =>
                new DigitalSample(i * 100, null, null, "none", start.AddTicks(i), true, true)).ToArray() };
        Refused("digital-size", path => DigitalSignals.SaveNew(digital, path), "Signaldatei zu groß");
        var route = RouteCheck.Interpret(null, "offline-unverified") with { Detail = new string('X', 131073) };
        Refused("route-size", path => RouteTimelineReview.SaveNew(route, path), "Route-Datei zu groß");

        var session = StandSessions.Example("A");
        var cycle = session.Gra!;
        var signals = cycle.Catalog.Signals;
        var provenance = new string('☃', 1000);
        var extra = Enumerable.Range(signals.Count, 256 - signals.Count)
            .Select(i => signals[0] with { Id = "unused-" + i, Provenance = provenance });
        var largeCycle = cycle with { Catalog = cycle.Catalog with { Signals = [.. signals, .. extra] } };
        Refused("cycle-size", path => GraCycles.SaveNew(largeCycle, path), "Zyklusdatei zu groß");
        Refused("stand-size", path => StandSessions.SaveNew(session with { Gra = largeCycle }, path), "Standprotokoll zu groß");
    }
}
