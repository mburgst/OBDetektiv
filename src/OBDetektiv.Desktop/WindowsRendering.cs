using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OBDetektiv.Desktop;

internal static class WindowsRendering
{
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
        ulong? available = GlobalMemoryStatusEx(ref status) ? status.AvailablePhysical : null;
        ulong? limit = GetProcessWorkingSetSizeEx(GetCurrentProcess(), out _, out var max, out var flags)
            && (flags & HardMaximum) != 0 ? max : null;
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
    private static extern bool GetProcessWorkingSetSizeEx(nint process, out nuint min, out nuint max, out uint flags);
}
