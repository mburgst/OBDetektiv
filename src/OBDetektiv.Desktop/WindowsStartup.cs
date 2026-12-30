using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OBDetektiv.Desktop;

internal static class WindowsStartup
{
    private const uint Normal = 0x20;
    private const uint AboveNormal = 0x8000;
    private static int _raised;

    // Read the process creation time directly in UTC. Avoid loading Process and
    // converting a local start time through the time zone database before the UI.
    internal static Timer? BeginBoost(TimeSpan? processAge)
    {
        var self = GetCurrentProcess();
        if (GetPriorityClass(self) != Normal) return null;
        var remaining = BoostDuration(self, processAge, ReadCreationTime);
        if (remaining == TimeSpan.Zero || !SetPriorityClass(self, AboveNormal)) return null;
        _raised = 1;
        return new Timer(_ => EndBoost(), null, remaining, Timeout.InfiniteTimeSpan);
    }

    internal static void EndBoost()
    {
        if (Interlocked.Exchange(ref _raised, 0) == 0) return;
        var self = GetCurrentProcess();
        if (GetPriorityClass(self) == AboveNormal) SetPriorityClass(self, Normal);
    }

    internal delegate bool ReadTimes(nint process, out long created, out long exited, out long kernel, out long user);
    private static readonly ReadTimes ReadCreationTime = GetProcessTimes;

    internal static TimeSpan BoostDuration(nint self, TimeSpan? processAge, ReadTimes readTimes)
    {
        if (processAge is null)
        {
            if (!readTimes(self, out var created, out _, out _, out _)) return TimeSpan.Zero;
            processAge = TimeSpan.FromTicks(DateTime.UtcNow.ToFileTimeUtc() - created);
        }
        return RemainingBoost(processAge.Value);
    }

    // Paging in the runtime can already use part of the five seconds before Main.
    internal static TimeSpan RemainingBoost(TimeSpan processAge)
    {
        const long budget = 5 * TimeSpan.TicksPerSecond;
        return TimeSpan.FromTicks(budget - Math.Clamp(processAge.Ticks, 0, budget));
    }

    private const ulong MiB = 1024 * 1024;
    private const ulong LowPhysicalMemory = 2 * 1024 * MiB;
    private const ulong GpuStartupBudget = 160 * MiB;
    private const uint HardMaximum = 0x4; // QUOTA_LIMITS_HARDWS_MAX_ENABLE

    // A soft maximum is only a Windows paging hint. It can be far below actual usage.
    internal static bool PreferSoftware(ulong? availableBytes, ulong? hardLimitBytes) =>
        availableBytes <= LowPhysicalMemory || hardLimitBytes <= GpuStartupBudget;

    [SupportedOSPlatform("windows")]
    internal static bool IsMemoryConstrained()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        bool hasStatus = GlobalMemoryStatusEx(ref status);
        bool hasLimits = GetProcessWorkingSetSizeEx(GetCurrentProcess(), out _, out var max, out var flags);
        return CheckLimits(hasStatus, status.AvailablePhysical, hasLimits, max, flags);
    }

    // Ignore out parameters if Windows did not return a valid result.
    internal static bool CheckLimits(bool hasStatus, ulong physical, bool hasLimits, nuint maximum, uint flags)
    {
        ulong? available = hasStatus ? physical : null;
        ulong? limit = hasLimits && (flags & HardMaximum) != 0 ? maximum : null;
        return PreferSoftware(available, limit);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile;
        public ulong TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool GetProcessTimes(nint process, out long created, out long exited, out long kernel, out long user);

    [DllImport("kernel32.dll")]
    private static extern uint GetPriorityClass(nint process);

    [DllImport("kernel32.dll")]
    private static extern bool SetPriorityClass(nint process, uint priority);

    [DllImport("kernel32.dll")]
    private static extern bool GetProcessWorkingSetSizeEx(nint process, out nuint min, out nuint max, out uint flags);
}
