using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace OBDetektiv.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            // Loaded precedes rendering. Let queued layout, drawing and input run first.
            window.Loaded += (_, _) => Dispatcher.UIThread.Post(Program.EndStartup, DispatcherPriority.ApplicationIdle);
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
