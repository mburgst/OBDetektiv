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

    internal static void RunWithStartupPriority(Action start)
    {
        // Keep the first layout responsive when CPU-bound background jobs fill all cores.
        // Never change a priority chosen by the caller or touch a different process.
        if (OperatingSystem.IsWindows() && TryChange(ProcessPriorityClass.Normal, ProcessPriorityClass.AboveNormal))
            _raised = 1;
        using var fallback = _raised == 1
            ? new Timer(_ => EndStartup(), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan)
            : null;
        try { start(); }
        finally { EndStartup(); }
    }

    internal static void EndStartup()
    {
        if (Interlocked.Exchange(ref _raised, 0) == 1)
            TryChange(ProcessPriorityClass.AboveNormal, ProcessPriorityClass.Normal);
    }

    private static bool TryChange(ProcessPriorityClass expected, ProcessPriorityClass next)
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            if (self.PriorityClass != expected) return false;
            self.PriorityClass = next;
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException)
        {
            // A restricted process can still run the desktop at the OS-assigned priority.
            return false;
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
