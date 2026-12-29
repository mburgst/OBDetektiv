using System.ComponentModel;
using System.Diagnostics;
using Avalonia;

namespace OBDetektiv.Desktop;

internal static class Program
{
    private static int _raised;

    [STAThread]
    public static void Main(string[] args) =>
        RunWithStartupPriority(() => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args));

    internal static void RunWithStartupPriority(Action start, TimeSpan? processAge = null)
    {
        // Keep the first layout responsive when CPU-bound background jobs fill all cores.
        // Never change a priority chosen by the caller or touch a different process.
        try
        {
            using var fallback = BeginStartup(processAge, OperatingSystem.IsWindows());
            start();
        }
        finally { EndStartup(); }
    }

    // Paging in the runtime can already use part of the five seconds before Main.
    internal static TimeSpan RemainingBoost(TimeSpan processAge)
    {
        const long budget = 5 * TimeSpan.TicksPerSecond;
        return TimeSpan.FromTicks(budget - Math.Clamp(processAge.Ticks, 0, budget));
    }

    internal static Timer? BeginStartup(TimeSpan? processAge, bool windows)
    {
        if (!windows) return null;
        var remaining = TimeSpan.Zero;
        TryChangePriority(self =>
        {
            if (self.PriorityClass != ProcessPriorityClass.Normal) return;
            remaining = RemainingBoost(processAge ?? DateTime.UtcNow - self.StartTime.ToUniversalTime());
            if (remaining == TimeSpan.Zero) return;
            self.PriorityClass = ProcessPriorityClass.AboveNormal;
            _raised = 1;
        });
        return _raised == 1 ? new Timer(_ => EndStartup(), null, remaining, Timeout.InfiniteTimeSpan) : null;
    }

    internal static void EndStartup()
    {
        if (Interlocked.Exchange(ref _raised, 0) != 1) return;
        TryChangePriority(self =>
        {
            if (self.PriorityClass == ProcessPriorityClass.AboveNormal)
                self.PriorityClass = ProcessPriorityClass.Normal;
        });
    }

    private static void TryChangePriority(Action<Process> action)
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            action(self);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException)
        {
            // A restricted process can still run the desktop at the OS-assigned priority.
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        ConfigureApp(OperatingSystem.IsWindows() && WindowsRendering.IsMemoryConstrained());

    internal static AppBuilder ConfigureApp(bool useSoftware)
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect();
#if DEBUG
        builder.LogToTrace();
#endif
        // Avoid allocating the GPU context and its buffers when RAM is scarce.
        if (useSoftware)
            builder.With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] });
        return builder;
    }
}
