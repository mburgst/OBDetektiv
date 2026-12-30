using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

// Windows PowerShell 5.1 and PowerShell 7 both run this observer outside the desktop.
public sealed class StartupNavigation
{
    private const int TimeoutMs = 45000;
    private const int AutomationTimeout = unchecked((int)0x80131505);
    private static readonly Condition Pages = new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Tab),
        new PropertyCondition(AutomationElement.AutomationIdProperty, "Pages"));

    private readonly CacheRequest snapshot = new CacheRequest
    {
        TreeScope = TreeScope.Children,
        AutomationElementMode = AutomationElementMode.None
    };

    public long WindowMs { get; private set; }
    public double WindowCpuMs { get; private set; }
    public long AutomationWindowMs { get; private set; }

    public StartupNavigation()
    {
        // Initialize the UIA client during the timed process launch. Never search the desktop.
        if (AutomationElement.RootElement == null)
            throw new InvalidOperationException("Windows UI Automation unavailable.");
        snapshot.Add(AutomationElement.ControlTypeProperty);
        snapshot.Add(AutomationElement.IsEnabledProperty);
    }

    public void Wait(Process process, Stopwatch clock)
    {
        while (clock.ElapsedMilliseconds < TimeoutMs)
        {
            process.Refresh();
            if (process.HasExited) throw new InvalidOperationException("Unexpected early exit");
            var handle = process.MainWindowHandle;
            if (handle != IntPtr.Zero && process.Responding)
            {
                if (WindowMs == 0)
                {
                    WindowMs = clock.ElapsedMilliseconds;
                    WindowCpuMs = Math.Round(process.TotalProcessorTime.TotalMilliseconds);
                }
                if (IsReady(handle, process.Id, clock) && clock.ElapsedMilliseconds < TimeoutMs) return;
            }
            Thread.Sleep(WindowMs == 0 ? 40 : 50);
        }
        throw new TimeoutException(WindowMs == 0 ? "No responsive native window" : "Missing overview navigation");
    }

    public bool IsReady(IntPtr handle, int processId, Stopwatch clock)
    {
        try
        {
            var window = AutomationElement.FromHandle(handle);
            if (window.Current.ProcessId != processId)
                throw new InvalidOperationException("Unexpected process id");
            AutomationWindowMs = clock.ElapsedMilliseconds;

            // Read only the main strip and its immediate children, once per poll.
            using (snapshot.Activate())
            {
                var strip = window.FindFirst(TreeScope.Children, Pages);
                return strip != null && HasOverviewTabs(strip.CachedChildren);
            }
        }
        catch (ElementNotAvailableException) { return false; }
        catch (COMException error)
        {
            if (error.ErrorCode != AutomationTimeout) throw;
            return false;
        }
    }

    private static bool HasOverviewTabs(AutomationElementCollection children)
    {
        if (children == null) return false;
        int count = 0;
        foreach (AutomationElement child in children)
        {
            // The selected page also contributes non-tab children.
            if (child.Cached.ControlType != ControlType.TabItem) continue;
            if (count == 0)
            {
                // Require an explicit value instead of UIA's fallback for an unsupported property.
                var enabled = child.GetCachedPropertyValue(AutomationElement.IsEnabledProperty, true);
                if (!true.Equals(enabled)) return false;
            }
            count++;
        }
        return count == 8;
    }
}
