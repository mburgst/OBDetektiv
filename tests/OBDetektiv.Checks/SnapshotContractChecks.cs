using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class SnapshotContractChecks
{
    // One byte per read, and a declared size independent of the available bytes.
    private sealed class Source(long declared, byte[] payload) : MemoryStream(payload)
    {
        public int Queries { get; private set; }
        public override long Length => ++Queries == 1 ? declared : throw new IOException("Length queried twice");
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 1)]);
    }

    internal static void Run(Action<bool, string> check)
    {
        static byte[] Read(Source source, int min = 0) => BoundedSnapshot.Read(source, 3, "size", "changed", min);
        void Refuse(long length, byte[] available, string expected, string name, int min = 0)
        {
            using var source = new Source(length, available);
            try { Read(source, min); }
            catch (InvalidDataException ex)
            {
                check(ex.Message == expected && source.Queries == 1 &&
                    (expected != "size" || source.Position == 0), name);
                return;
            }
            throw new Exception(name);
        }

        using var exact = new Source(3, [0, 10, 255]);
        check(Read(exact).AsSpan().SequenceEqual(new byte[] { 0, 10, 255 }) &&
            exact.Queries == 1 && exact.CanRead, "snapshot handles fragmented input exactly at limit");
        using var empty = new Source(0, []);
        check(Read(empty).Length == 0, "empty stream allowed for formats without minimum");
        Refuse(0, [], "size", "reject empty JSON", 1);
        Refuse(long.MaxValue, [0], "size", "reject oversized length before allocation or reading");
        Refuse(3, [1, 2], "changed", "truncated snapshot");
        Refuse(3, [1, 2, 3, 4], "changed", "snapshot grew beyond cap");
        Refuse(1, [1, 2], "changed", "snapshot grew within cap");
        Refuse(0, [0], "changed", "empty file acquired a zero byte");

        void RejectReply(byte bitmap, string label)
        {
            var planner = new ElmVehicleData.Planner([0x41, 0, 0, 0, 0, bitmap]);
            try { planner.Feed("0900", new("no-data", "synthetic")); }
            catch (InvalidDataException)
            {
                check(planner.Count == 0, label);
                return;
            }
            throw new Exception(label);
        }
        RejectReply(0, "reject unsolicited vehicle data");
        RejectReply(1, "reject data for different pending request");

        var direct = GraDirectLab.Sample("03");
        void RejectExchange(GraDirectCapture fixture, string label)
        {
            var target = new GraDirectLab.VirtualModule(fixture);
            try { target.Exchange("501", UdsReadOperation.FaultStatus, direct.Exchanges[0]); }
            catch (InvalidDataException)
            {
                check(target.Sent.Length == 1 && target.Sent[0] == "501 03 19 02 FF", label);
                return;
            }
            throw new Exception(label);
        }
        RejectExchange(direct, "virtual module rejects fault read before identity");
        RejectExchange(direct with { Exchanges = [] }, "virtual module rejects requests after end of script");

        void Classify(OperationCategory category, params string[] operations)
        {
            foreach (var operation in operations)
                check(ProbeWorker.Category(["fixture.dll", operation]) == category, "log category for " + operation);
        }
        Classify(OperationCategory.DriverInspection, "driver-check");
        Classify(OperationCategory.AdapterProbe, "probe", "_probe-worker", "_elm-worker");
        Classify(OperationCategory.EngineUds, "engine-uds", "_engine-uds-worker");
        Classify(OperationCategory.StandardObd, "obd-route", "obd-snapshot", "obd-faults", "_route-worker",
            "_obd-worker", "_fault-worker", "elm-faults", "_elm-faults-worker");
        Classify(OperationCategory.OtherWorker, "status", "obd-other", "_other-worker", "elm-data", "engine-other");
        check(ProbeWorker.UsesEntryAssembly("dotnet", "dotnet") &&
            ProbeWorker.UsesEntryAssembly("DOTNET.exe", "DOTNET.exe") &&
            !ProbeWorker.UsesEntryAssembly("dotnet", "other/dotnet") &&
            !ProbeWorker.UsesEntryAssembly("app", "app"), "only current dotnet host takes entry assembly");
        check(AppPaths.PrepareRoot("relative") == Path.Combine("relative", AppPaths.FolderName),
            "relative app data root cannot migrate");
        CheckProcessOptions(check);
    }

    private static void CheckProcessOptions(Action<bool, string> check)
    {
        const string log = "OBDETEKTIV_OPERATION_LOG";
        const string legacyLog = "AUTODIAG_OPERATION_LOG";
        var root = Environment.GetEnvironmentVariable(AppPaths.DataRootVariable);
        var run = Environment.GetEnvironmentVariable(WorkerStageJournal.RunVariable);
        var enabled = Environment.GetEnvironmentVariable(log);
        var legacyEnabled = Environment.GetEnvironmentVariable(legacyLog);
        var profile = Directory.CreateTempSubdirectory("OBDetektiv-profile-");
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.DataRootVariable, null);
            check(!AppPaths.IsOverridden, "no data directory override");
            string expected = Path.Combine(profile.FullName, AppPaths.FolderName);
            check(AppPaths.ResolveRoot(() => profile.FullName) == expected, "default root uses the supplied profile");
            Environment.SetEnvironmentVariable(AppPaths.DataRootVariable, string.Empty);
            check(!AppPaths.IsOverridden && AppPaths.ResolveRoot(() => profile.FullName) == expected,
                "empty override falls back to the profile");
            Environment.SetEnvironmentVariable(AppPaths.DataRootVariable, "relative");
            check(!AppPaths.IsOverridden, "reject relative data directory override");
            check(AppPaths.ResolveRoot(() => profile.FullName) == expected, "relative override cannot redirect migration");
            Environment.SetEnvironmentVariable(AppPaths.DataRootVariable, Path.GetTempPath());
            check(AppPaths.IsOverridden, "accept absolute data directory override");
            check(AppPaths.ResolveRoot(() => throw new Exception("Unexpected profile lookup")) == Path.GetTempPath(),
                "absolute override bypasses profile lookup and migration");

            Environment.SetEnvironmentVariable(legacyLog, "1");
            Environment.SetEnvironmentVariable(log, null);
            check(OperationalLog.Enabled, "legacy logging opt-in applies when the current variable is absent");

            string id = Guid.NewGuid().ToString("N");
            Environment.SetEnvironmentVariable(WorkerStageJournal.RunVariable, id.ToUpperInvariant());
            Environment.SetEnvironmentVariable(log, "0");
            check(!OperationalLog.Enabled, "explicit opt-out takes precedence over legacy logging");
            WorkerStageJournal.Record(WorkerStage.Open, StageState.Enter);
            check(WorkerStageJournal.CurrentRun == id, "normalize journal ID with logging off");
            Environment.SetEnvironmentVariable(WorkerStageJournal.RunVariable, "invalid");
            Environment.SetEnvironmentVariable(log, "1");
            WorkerStageJournal.Record(WorkerStage.Open, StageState.Enter);
            check(WorkerStageJournal.CurrentRun is null, "reject malformed journal ID");
        }
        finally
        {
            Environment.SetEnvironmentVariable(log, enabled);
            Environment.SetEnvironmentVariable(legacyLog, legacyEnabled);
            Environment.SetEnvironmentVariable(WorkerStageJournal.RunVariable, run);
            Environment.SetEnvironmentVariable(AppPaths.DataRootVariable, root);
            profile.Delete();
        }
    }
}
