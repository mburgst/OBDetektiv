using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using DesktopEntry = OBDetektiv.Desktop.Program;

internal static partial class OfflineWorkflows
{
    // Exercise the same try/finally as the desktop entry point before the headless loop starts.
    internal static void StartupCleanup(Action<bool, string> check)
    {
        static ProcessPriorityClass? Priority()
        {
            if (!OperatingSystem.IsWindows()) return null;
            using var self = Process.GetCurrentProcess();
            return self.PriorityClass;
        }

        var original = Priority();
        var failure = new InvalidOperationException("Synthetic failure before the first window");
        try
        {
            DesktopEntry.RunWithStartupPriority(() => throw failure);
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
            });
        }
        finally { host.PriorityClass = initial; }
        check(Priority() == original, "startup-test-restores-host-priority");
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
