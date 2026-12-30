using OBDetektiv.Core;

namespace OBDetektiv.Cli;

// Match the verb and validate the entire supervisor contract before handing
// a typed request to the caller. The offline checks supply a recording sink.
internal interface IElmRequests<out T>
{
    T Probe(ElmPort port);
    T Faults(ElmPort port);
    T Data(ElmPort port);
    T Battery(ElmPort port, int seconds);
    T Live(ElmPort port, ElmLivePlan plan);
}

internal static class ElmCommands
{
    internal static T Match<T>(string[] args, IElmRequests<T> requests, Func<string[], T> other)
    {
        switch (args.FirstOrDefault())
        {
            case "_elm-worker":
                return requests.Probe(WorkerProtocol.Probe(args));
            case "_elm-faults-worker":
                return requests.Faults(WorkerProtocol.Faults(args));
            case "_elm-data-worker":
                return requests.Data(WorkerProtocol.Data(args));
            case "_elm-battery-worker":
                var (batteryPort, seconds) = WorkerProtocol.Battery(args);
                return requests.Battery(batteryPort, seconds);
            case "_elm-live-worker":
                var (livePort, plan) = WorkerProtocol.Live(args);
                return requests.Live(livePort, plan);
            default:
                return other(args);
        }
    }
}
