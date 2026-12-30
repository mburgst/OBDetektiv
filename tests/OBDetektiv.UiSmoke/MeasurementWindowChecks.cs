using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using DesktopEntry = OBDetektiv.Desktop.Program;

internal static partial class OfflineWorkflows
{
    private sealed class StartupMemory(bool constrained) : DesktopEntry.IMemoryProbe
    {
        internal int Reads { get; private set; }

        public bool IsConstrained()
        {
            Reads++;
            return constrained;
        }
    }

    // Exercise the same try/finally as the desktop entry point before the headless loop starts.
    internal static void StartupCleanup(Action<bool, string> check)
    {
        static ProcessPriorityClass? Priority()
        {
            if (!OperatingSystem.IsWindows()) return null;
            using var self = Process.GetCurrentProcess();
            return self.PriorityClass;
        }

        // Startup must also work if Windows reports only one of the memory constraints.
        const ulong mib = 1024 * 1024;
        check(!WindowsStartup.PreferSoftware(null, null), "startup-unknown-memory-keeps-default-renderer");
        check(!WindowsStartup.PreferSoftware(2048 * mib + 1, 160 * mib + 1), "startup-enough-memory-keeps-default-renderer");
        check(WindowsStartup.PreferSoftware(2048 * mib, null), "startup-low-physical-memory");
        check(WindowsStartup.PreferSoftware(null, 160 * mib), "startup-hard-working-set-limit");
        check(WindowsStartup.PreferSoftware(0, 512 * mib), "startup-no-physical-memory-left");
        check(WindowsStartup.PreferSoftware(4096 * mib, 96 * mib), "startup-constrained-process-on-large-host");
        check(!WindowsStartup.PreferSoftware(4096 * mib, null), "startup-no-hard-limit");
        check(!WindowsStartup.CheckLimits(false, 0, false, 0, 4), "startup-discard-failed-memory-queries");
        check(!WindowsStartup.CheckLimits(true, 4096 * mib, true, 1, 2), "startup-ignore-soft-maximum");
        check(WindowsStartup.CheckLimits(false, 0, true, 1, 5), "startup-hard-maximum-with-other-flags");
        check(WindowsStartup.CheckLimits(true, 0, false, 0, 0), "startup-low-memory-without-process-info");
        foreach (bool constrained in new[] { false, true })
        {
            var memory = new StartupMemory(constrained);
            check(!DesktopEntry.UseSoftwareRendering(false, memory) && memory.Reads == 0,
                $"startup-portable-skips-windows-memory-query-{constrained}");
            check(DesktopEntry.UseSoftwareRendering(true, memory) == constrained && memory.Reads == 1,
                $"startup-windows-queries-memory-once-{constrained}");
        }

        // Configure the real platform builder without starting a second UI lifetime.
        var builder = DesktopEntry.BuildAvaloniaApp();
        check(builder.ApplicationType == typeof(App), "startup-configures-desktop-app");
        var portable = DesktopEntry.ConfigureApp(windows: false, useSoftware: false);
        check(portable.ApplicationType == typeof(App) && portable.WindowingSubsystemName != null,
            "startup-automatic-platform-detection");
        DesktopEntry.EndStartup(windows: false);
        check(DesktopEntry.BeginStartup(TimeSpan.Zero, windows: false) == null,
            "non-windows-startup-has-no-priority-timer");
        if (OperatingSystem.IsWindows())
        {
            check(DesktopEntry.ConfigureApp(true, true).ApplicationType == typeof(App) &&
                DesktopEntry.ConfigureApp(true, false).ApplicationType == typeof(App), "startup-both-renderer-configurations");
            check(builder.WindowingSubsystemName == "Win32" && builder.RenderingSubsystemName == "Skia" &&
                builder.TextShapingSubsystemName == "HarfBuzz", "startup-windows-configures-graphics-and-text");
        }

        int timeQueries = 0;
        bool FailedTimes(nint process, out long created, out long exited, out long kernel, out long user)
        {
            timeQueries++;
            check(process == 42, "startup-time-query-uses-own-handle");
            created = DateTime.UtcNow.ToFileTimeUtc();
            exited = kernel = user = 0;
            return false;
        }
        check(WindowsStartup.BoostDuration(42, null, FailedTimes) == TimeSpan.Zero && timeQueries == 1,
            "startup-failed-time-query-does-not-use-output");
        check(WindowsStartup.BoostDuration(42, TimeSpan.FromSeconds(4), FailedTimes) == TimeSpan.FromSeconds(1) &&
            timeQueries == 1, "startup-known-age-skips-process-time-query");

        check(WindowsStartup.RemainingBoost(TimeSpan.FromMilliseconds(3250)) == TimeSpan.FromMilliseconds(1750),
            "startup-includes-runtime-loading");
        check(WindowsStartup.RemainingBoost(TimeSpan.FromSeconds(5)) == TimeSpan.Zero, "startup-priority-deadline");
        check(WindowsStartup.RemainingBoost(TimeSpan.MaxValue) == TimeSpan.Zero, "startup-priority-expired");
        check(WindowsStartup.RemainingBoost(TimeSpan.MinValue) == TimeSpan.FromSeconds(5), "startup-clock-moved-back");

        var original = Priority();
        var failure = new InvalidOperationException("Synthetic failure before the first window");
        try
        {
            DesktopEntry.RunWithStartupPriority(() => throw failure, TimeSpan.Zero);
            check(false, "startup-error-not-propagated");
        }
        catch (InvalidOperationException ex) when (ReferenceEquals(ex, failure))
        {
            check(Priority() == original, "startup-restores-priority-on-failure");
        }
        DesktopEntry.RunWithStartupPriority(() =>
        {
            if (original is not (null or ProcessPriorityClass.Normal))
                check(Priority() == original, "startup-respects-caller-priority");
            var before = Priority();
            DesktopEntry.EndStartup(windows: false);
            check(Priority() == before, "non-windows-cleanup-skips-priority-reset");
            DesktopEntry.EndStartup();
            check(Priority() == original, "startup-first-layout-restores-priority");
            DesktopEntry.EndStartup();
        });
        check(Priority() == original, "startup-repeat-cleanup-is-idempotent");

        // CI and local shells can start the test host with different priorities.
        // Exercise both the default and caller-selected case in this process only.
        if (!OperatingSystem.IsWindows() || original is not { } initial ||
            initial is ProcessPriorityClass.RealTime or ProcessPriorityClass.High) return;
        using var host = Process.GetCurrentProcess();
        var alternate = initial == ProcessPriorityClass.Normal
            ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
        try
        {
            host.PriorityClass = alternate;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            Console.WriteLine("SKIP: Test host does not allow an alternate startup priority.");
            return;
        }
        try
        {
            DesktopEntry.RunWithStartupPriority(() =>
            {
                if (alternate != ProcessPriorityClass.Normal)
                    check(Priority() == alternate, "startup-respects-caller-priority");
                DesktopEntry.EndStartup();
                check(Priority() == alternate, "startup-restores-alternate-priority");
            }, TimeSpan.Zero);
            host.PriorityClass = ProcessPriorityClass.Normal;
            DesktopEntry.RunWithStartupPriority(() =>
                check(Priority() == ProcessPriorityClass.Normal, "startup-expired-never-raises-priority"),
                TimeSpan.FromSeconds(5));
            DesktopEntry.RunWithStartupPriority(() => { });
            check(Priority() == ProcessPriorityClass.Normal, "startup-measured-age-cleanup");
            DesktopEntry.RunWithStartupPriority(() => host.PriorityClass = ProcessPriorityClass.BelowNormal, TimeSpan.Zero);
            check(Priority() == ProcessPriorityClass.BelowNormal, "startup-preserves-priority-changed-by-caller");
        }
        finally { host.PriorityClass = initial; }
        check(Priority() == original, "startup-test-restores-host-priority");
    }

    internal static void StartupInput(Action<bool, string> check)
    {
        using var host = Process.GetCurrentProcess();
        var original = OperatingSystem.IsWindows() ? host.PriorityClass : (ProcessPriorityClass?)null;
        foreach (var keyboard in new[] { true, false })
        {
            var button = new Button { Content = "Navigation", Width = 120, Height = 50 };
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            var window = new Window { Width = 120, Height = 50, Content = button };
            try
            {
                window.Show();
                button.Focus();
                DesktopEntry.RunWithStartupPriority(() =>
                {
                    App.EndStartupOnInput(window);
                    if (keyboard)
                    {
                        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                    }
                    else
                    {
                        window.MouseDown(new(50, 25), MouseButton.Left);
                        window.MouseUp(new(50, 25), MouseButton.Left);
                    }
                    Dispatcher.UIThread.RunJobs();
                    host.Refresh();
                    check(clicks == 1 && (original is null || host.PriorityClass == original),
                        keyboard ? "startup-first-key" : "startup-first-click");
                }, TimeSpan.Zero);
            }
            finally { window.Close(); }
        }
    }

    internal static void EarlyNavigation(Action<bool, string> check)
    {
        var window = new MainWindow();
        try
        {
            var tabs = window.FindControl<TabControl>("Pages")!;
            var details = window.FindControl<DeferredPage>("OverviewDetails")!;
            var brand = window.FindControl<DeferredPage>("BrandMark")!;
            var vm = (MainViewModel)window.DataContext!;
            bool beforeDetails = false;
            window.Loaded += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                var visible = tabs.Items.OfType<TabItem>().Where(tab => tab.IsEffectivelyVisible).ToArray();
                check(brand.Child is null && window.Icon is null, "startup-navigation-before-logo");
                var actions = ((ScrollViewer)tabs.SelectedContent!).GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Bounds is { Width: > 0, Height: > 0 })
                    .ToArray();
                check(actions.Any(b => b.Content is "1  Adapter prüfen") &&
                    new[] { "3", "6", "5" }.All(page => actions.Any(b =>
                        b.Command == vm.NavigateCommand && Equals(b.CommandParameter, page))),
                    "startup-actions-ready-before-overview-details");
                check(visible.Length == 8 && visible.All(tab => tab.GetVisualDescendants().OfType<TextBlock>()
                    .Any(text => text.IsEffectivelyVisible && text.Text == tab.Header?.ToString())),
                    "startup-displays-every-navigation-label");
                beforeDetails = details.Child is null && visible.Length == 8 &&
                    visible.All(tab => tab.IsEffectivelyEnabled && tab.Bounds.Width > 0 && tab.Bounds.Height > 0);
                tabs.SelectedIndex = 5; // Report
            }, DispatcherPriority.Input);

            window.Show();
            Dispatcher.UIThread.RunJobs();
            check(beforeDetails && vm.Page == 5 && tabs.SelectedIndex == 5,
                "startup-can-navigate-before-overview-details");
            check(tabs.SelectedItem is TabItem { BorderBrush: Avalonia.Media.ISolidColorBrush { Color.A: > 0 } },
                "startup-selected-header-has-visible-marker");
            check(window.Icon != null && brand.Child is Image { Source: not null, IsEffectivelyVisible: true },
                "startup-logo-loaded-after-navigation");
            check(details.Child is null, "startup-leaving-overview-skips-detached-content");
            tabs.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            check(details.Child is { IsEffectivelyVisible: true } &&
                details.GetVisualDescendants().OfType<Button>().Any(b => b.Tag as string == "JumpService"),
                "startup-return-to-overview-builds-service-action");
        }
        finally { window.Close(); }

        var closed = new MainWindow();
        closed.Loaded += (_, _) => Dispatcher.UIThread.Post(closed.Close, DispatcherPriority.Input);
        closed.Show();
        Dispatcher.UIThread.RunJobs();
        check(!closed.IsLoaded && closed.Icon is null &&
            closed.FindControl<DeferredPage>("BrandMark")!.Child is null &&
            !closed.FindControl<DeferredPage>("OverviewDetails")!.IsVisible,
            "startup-early-close-skips-deferred-work");
    }

    internal static void MeasurementPicker(ManeuverRecurrence report, int number, string path,
        Action<bool, string> check)
    {
        var guide = new VisitCheckGuide(report, number,
            _ => throw new Exception("Unexpected save"), (_, _) => throw new Exception("Unexpected navigation"));
        var draft = guide.Capture!;
        var form = new VisitMeasurementCaptureView { DataContext = draft };
        draft.NavigateCommand.Execute("begin");
        draft.NavigateCommand.Execute("enter");
        var window = new Window { Content = form };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var pick = form.GetVisualDescendants().OfType<Button>().Single(b =>
                b.Content is string text && text.StartsWith("Messreihe prüfen"));
            void Choose() => Dispatch(() => pick.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            int count = SmokeApp.Picker.Requests;
            SmokeApp.Picker.Select();
            Choose();
            check(SmokeApp.Picker.Requests == count + 1 && draft.Entering && !draft.HasMessage,
                "capture-form-cancel-does-not-create-a-review");
            SmokeApp.Picker.Select(TestPicker.NonLocalItem);
            Choose();
            check(draft.Entering && draft.Message.Contains("lokale Datei") && !draft.Busy,
                "capture-form-requires-local-file");
            SmokeApp.Picker.Select(path);
            Choose();
            check(draft.Reviewing && draft.Preview.Contains("140 kPa") && guide.Note == "",
                "capture-form-renders-review-before-acceptance");
            draft.NavigateCommand.Execute("back");
            form.DataContext = null;
            Choose();
            form.DataContext = draft;
            window.Content = null;
            Dispatcher.UIThread.RunJobs();
            Choose();
            check(SmokeApp.Picker.Requests == count + 3 && !draft.Busy && draft.Entering,
                "detached-capture-form-ignores-late-clicks");
        }
        finally
        {
            window.Close();
            SmokeApp.Picker.Select();
        }
    }
}
