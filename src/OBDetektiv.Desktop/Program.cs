using Avalonia;

namespace OBDetektiv.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        RunWithStartupPriority(() => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args));

    internal static void RunWithStartupPriority(Action start, TimeSpan? processAge = null)
    {
        try
        {
            using var fallback = BeginStartup(processAge, OperatingSystem.IsWindows());
            start();
        }
        finally { EndStartup(); }
    }

    internal static Timer? BeginStartup(TimeSpan? processAge, bool windows) =>
        windows ? WindowsStartup.BeginBoost(processAge) : null;

    internal static void EndStartup() => EndStartup(OperatingSystem.IsWindows());

    internal static void EndStartup(bool windows)
    {
        if (windows) WindowsStartup.EndBoost();
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        bool windows = OperatingSystem.IsWindows();
        return ConfigureApp(windows, UseSoftwareRendering(windows, new SystemMemory()));
    }

    internal interface IMemoryProbe
    {
        bool IsConstrained();
    }

    private sealed class SystemMemory : IMemoryProbe
    {
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        public bool IsConstrained() => WindowsStartup.IsMemoryConstrained();
    }

    internal static bool UseSoftwareRendering(bool windows, IMemoryProbe memory) =>
        windows && memory.IsConstrained();

    internal static AppBuilder ConfigureApp(bool windows, bool useSoftware)
    {
        var builder = AppBuilder.Configure<App>();
        if (windows)
            builder.UseWin32().UseSkia().UseHarfBuzz();
        else
            builder.UsePlatformDetect();
#if DEBUG
        builder.LogToTrace();
#endif
        // Avoid allocating the GPU context and its buffers when RAM is scarce.
        if (useSoftware)
            builder.With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] });
        return builder;
    }
}
