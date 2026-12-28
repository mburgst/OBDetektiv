using OBDetektiv.J2534;

namespace OBDetektiv.Desktop;

// All operations belong to one immutable client. A view model cannot switch from
// simulated responses to an executable between a status check and a request.
internal interface IDesktopWorker
{
    (bool Supported, IReadOnlyList<Driver> Entries) DiscoverDrivers();
    Task<GatewayRehearsalReport> RehearseGatewayAsync(string path, string architecture, CancellationToken token);
    Task<WorkerStartup> InspectAsync(string path, string architecture, CancellationToken token, bool requireElm, bool requireEcuBinding);
    Task CheckAsync(string path, string architecture, CancellationToken token,
        bool requireElm = false, bool requireEcuBinding = false, bool requireElmFaults = false,
        bool requireElmLive = false, bool requireElmData = false, bool requireElmLiveExtended = false);
    Task<WorkerResult> RunAsync(string path, IEnumerable<string> args, TimeSpan timeout,
        CancellationToken token, WorkerJournalRequest? journal);
}

internal sealed class DesktopWorker : IDesktopWorker
{
    public (bool Supported, IReadOnlyList<Driver> Entries) DiscoverDrivers() =>
        (OperatingSystem.IsWindows(), Drivers.Discover());

    public Task<GatewayRehearsalReport> RehearseGatewayAsync(string path, string architecture, CancellationToken token) =>
        GatewayRehearsal.RunAsync(path, architecture, "ok", token);

    public Task<WorkerStartup> InspectAsync(string path, string architecture, CancellationToken token,
        bool requireElm, bool requireEcuBinding) =>
        WorkerCompatibility.InspectAsync(path, architecture, token, requireElm, requireEcuBinding);

    public Task CheckAsync(string path, string architecture, CancellationToken token,
        bool requireElm, bool requireEcuBinding, bool requireElmFaults, bool requireElmLive,
        bool requireElmData, bool requireElmLiveExtended) =>
        WorkerCompatibility.CheckAsync(path, architecture, token, requireElm, requireEcuBinding, requireElmFaults,
            requireElmLive: requireElmLive, requireElmData: requireElmData, requireElmLiveExtended: requireElmLiveExtended);

    public Task<WorkerResult> RunAsync(string path, IEnumerable<string> args, TimeSpan timeout,
        CancellationToken token, WorkerJournalRequest? journal) =>
        ProbeWorker.RunAsync(path, args, timeout, token, journal);
}
