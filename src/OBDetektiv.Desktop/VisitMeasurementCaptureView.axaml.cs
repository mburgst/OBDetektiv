using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace OBDetektiv.Desktop;

public partial class VisitMeasurementCaptureView : UserControl
{
    public VisitMeasurementCaptureView() => InitializeComponent();

    private async void PickRecording(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not VisitMeasurementCapture capture || TopLevel.GetTopLevel(this) is not { } top) return;
        await capture.OpenRecordingAsync(async () =>
        {
            var files = await top.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "Gegenprobe aus lokaler Messreihe",
                FileTypeFilter = [new FilePickerFileType("Messreihe") { Patterns = ["*.json"] }]
            });
            if (files.Count == 0) return null;
            return files[0].TryGetLocalPath() ?? throw new InvalidOperationException("Bitte eine lokale Datei wählen.");
        });
    }
}
