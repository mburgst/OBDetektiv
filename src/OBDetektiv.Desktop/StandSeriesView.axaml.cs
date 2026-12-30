using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

public partial class StandSeriesView : UserControl
{
    public StandSeriesView() => InitializeComponent();

    private async void Resume(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CruiseGuideInfo selected } && DataContext is MainViewModel vm)
            await vm.StandHistory.ResumeAsync(selected);
    }

    private async void PickStarts(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || TopLevel.GetTopLevel(this) is not { } top) return;
        try
        {
            var files = await top.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "2 bis 32 Standprotokolle desselben Fahrzeugs auswählen",
                FileTypeFilter = [new FilePickerFileType("Standprotokolle") { Patterns = ["*.json"] }],
                AllowMultiple = true
            });
            if (files.Count == 0 || DataContext != vm) return;
            await vm.StandHistory.LoadAsync(files.Select(f => f.TryGetLocalPath()
                ?? throw new InvalidOperationException("Lokale Dateien erforderlich.")).ToArray(), vm.HistoryVehicle?.Id);
        }
        catch (Exception ex) { vm.StandHistory.Clear(ex.Message); }
    }

    private void Example(object? sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.StandHistory.Example();
    private void Clear(object? sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.StandHistory.Clear();
    private void Signals(object? sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.OpenStandSignals();

    private void Answer(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value } && DataContext is MainViewModel vm)
            vm.StandHistory.Answer(value);
    }

    private void Undo(object? sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.StandHistory.Undo();

    private async void Save(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.StandHistory.Result is not { } result) return;
        vm.StandHistory.Saved(result, await TestSheetDialog.Save(this, "Tempomat-Starts", result.Html));
    }

    private void Record(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.HardwareBusy) return;
        var window = TopLevel.GetTopLevel(this) as MainWindow;
        vm.LogEditing = true;
        vm.OpenStandLogCommand.Execute(null);
        Dispatcher.UIThread.Post(() =>
        {
            if (vm.Page == 5 && window?.ReportsPage.Section("StandLog") is { } target)
                MainWindow.ScrollToSection(target.FindAncestorOfType<ScrollViewer>(), target);
        }, DispatcherPriority.Loaded);
    }
}
