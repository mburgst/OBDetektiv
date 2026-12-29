using OBDetektiv.Core;

namespace OBDetektiv.Cli;

// Only inspect the serial mapping of present, started, problem-free USB nodes.
// A disappearance during discovery must not produce a selectable port.
internal static class ElmDiscovery
{
    internal interface IDeviceKeys<TKey> where TKey : class, IDisposable
    {
        string[] Children(TKey key);
        string[] Names(TKey key);
        TKey? Open(TKey key, string name);
        object? Value(TKey key, string name);
    }

    // The caller owns the two roots. A node may disappear between any two reads.
    internal static ElmPort[] FromRegistry<TKey>(TKey? root, TKey? map, IDeviceKeys<TKey> keys,
        Func<string, (uint Result, uint Node)> locate, Func<uint, (uint Result, uint Flags, uint Problem)> status)
        where TKey : class, IDisposable
    {
        if (root is null || map is null) return [];
        return Select(() => keys.Children(root), Mapped, Locate, Status, Read);

        uint? Locate(string instance) => locate(instance) is (0, var node) ? node : null;
        (uint, uint)? Status(uint node) => status(node) is (0, var flags, var problem) ? (flags, problem) : null;

        (object?, object?) Read(string key)
        {
            using var device = keys.Open(root, key);
            if (device is null) return default;
            using var parameters = keys.Open(device, "Device Parameters");
            if (parameters is null || keys.Value(parameters, "PortName") is not string port) return default;
            return (port, keys.Value(device, "Service"));
        }

        string[] Mapped(string port) => keys.Names(map)
            .Where(n => string.Equals(keys.Value(map, n) as string, port, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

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

    internal static void RequireWindows(bool windows)
    {
        if (!windows) throw new PlatformNotSupportedException("GD101 benötigt Windows.");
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
