using OBDetektiv.Core;

namespace OBDetektiv.Cli;

// Only inspect the serial mapping of present, started, problem-free USB nodes.
// A disappearance during discovery must not produce a selectable port.
internal static class ElmDiscovery
{
    internal static ElmPort[] Select(Func<string[]>? keys, Func<string, string[]>? mapped,
        Func<string, uint?> locate, Func<uint, (uint Flags, uint Problem)?> status,
        Func<string, (object? Port, object? Service)> read)
    {
        if (keys is null || mapped is null) return [];
        var candidates = new List<ElmPort>();
        foreach (string key in keys())
        {
            string instance = ElmPort.Gd101UsbKey + "\\" + key;
            if (locate(instance) is not uint node ||
                status(node) is not { } state || !ElmSelection.Started(state.Flags, state.Problem)) continue;
            var registration = read(key);
            if (registration.Port is not string port) continue;
            if (ElmPort.FromWindows(instance, registration.Service as string, port, mapped(port)) is { } found)
                candidates.Add(found);
        }
        return ElmSelection.Unique(candidates);
    }

    internal static void CheckConflicts(Func<string, IDisposable[]> find)
    {
        foreach (string name in new[] { "J1979Tester", "CarPort" })
        {
            var apps = find(name);
            foreach (var app in apps) app.Dispose();
            ElmSelection.CheckConflict(name, apps.Length);
        }
    }
}
