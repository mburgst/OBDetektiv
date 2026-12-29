using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace OBDetektiv.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        AttachMainWindow(ApplicationLifetime);
        base.OnFrameworkInitializationCompleted();
    }

    internal static void AttachMainWindow(IApplicationLifetime? lifetime)
    {
        if (lifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            EndStartupOnInput(window);
            desktop.MainWindow = window;
        }
    }

    internal static void EndStartupOnInput(Window window)
    {
        // The dispatcher can go idle before the first frame is presented. Let the
        // first click or key reach its target. Program still caps the boost at 5 s.
        window.AddHandler(InputElement.PointerReleasedEvent, OnFirstInput, RoutingStrategies.Bubble, handledEventsToo: true);
        window.AddHandler(InputElement.KeyDownEvent, OnFirstInput, RoutingStrategies.Bubble, handledEventsToo: true);

        void OnFirstInput(object? sender, RoutedEventArgs args)
        {
            window.RemoveHandler(InputElement.PointerReleasedEvent, OnFirstInput);
            window.RemoveHandler(InputElement.KeyDownEvent, OnFirstInput);
            Program.EndStartup();
        }
    }
}
