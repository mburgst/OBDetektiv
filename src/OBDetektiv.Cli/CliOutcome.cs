using System.Runtime.InteropServices;
using OBDetektiv.Core;
using OBDetektiv.J2534;

namespace OBDetektiv.Cli;

internal static class CliOutcome
{
    internal static int Lab(bool matchesExpectation) => matchesExpectation ? 0 : 1;

    internal static string ProcessPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) ? path : throw new InvalidOperationException("Prozesspfad fehlt.");

    internal static void RequireArguments(string[] args, int count, string syntax)
    {
        if (args.Length != count) throw new ArgumentException(syntax);
    }

    internal static object Vehicle(ElmDataResult result) => new
    {
        result,
        findings = result.Data is { } snapshot ? VehicleDataAnalysis.Analyze(snapshot) : null
    };

    internal static int Gateway(string state) =>
        Lab(state is "simulated" or "supply-stop" or "read-timeout" or "unexpected-id" or "cleanup-unconfirmed");

    internal static string Platform(Func<OSPlatform, bool> matches) =>
        matches(OSPlatform.Windows) ? "Windows" :
        matches(OSPlatform.Linux) ? "Linux" :
        matches(OSPlatform.OSX) ? "macOS" : "Other";

    internal static Driver Driver(IEnumerable<Driver> drivers, string id) =>
        drivers.SingleOrDefault(x => x.Id == id) ?? throw new ArgumentException("Treiber nicht gefunden.");

    internal static string Error(Exception error) => ReportJson.Serialize(new
    {
        error = error.Message,
        type = error.GetType().Name,
        details = error is AggregateException aggregate
            ? aggregate.Flatten().InnerExceptions.Select(e => e.Message).Take(8).ToArray()
            : Array.Empty<string>()
    });
}
