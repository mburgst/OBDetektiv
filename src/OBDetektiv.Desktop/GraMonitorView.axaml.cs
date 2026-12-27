using OBDetektiv.Core;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace OBDetektiv.Desktop;

public partial class GraMonitorView : UserControl
{
    private static readonly FilePickerFileType Json = new("OBDetektiv Zündzyklus") {Patterns=["*.json"]};
    public GraMonitorView()=>InitializeComponent();

    private async void SaveSheet(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || vm.MonitorComparison is not {} pair)return;
        var status=await TestSheetDialog.Save(this,"Tempomat",()=>OfflineTestSheet.Cruise(pair));
        if(ReferenceEquals(vm.MonitorComparison,pair))vm.CycleFileStatus=status;
    }

    private async void PickSeries(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || TopLevel.GetTopLevel(this) is not { } top) return;
        try
        {
            var files = await top.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "2 bis 32 lokale Zündzyklen", FileTypeFilter = [Json], AllowMultiple = true
            });
            if (files.Count > 0) vm.ShowCycleSeries(files.Select(f => f.TryGetLocalPath()
                ?? throw new InvalidOperationException("Lokale Dateien erforderlich.")).ToArray());
        }
        catch (Exception ex) { vm.CycleFileStatus = ex.Message; }
    }

    private async void PickCycle(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || sender is not Button button || TopLevel.GetTopLevel(this) is not {} top)return;
        try
        {
            var files=await top.StorageProvider.OpenFilePickerAsync(new(){Title="Zündzyklus "+button.Tag,FileTypeFilter=[Json]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            if(button.Tag is "A")vm.CycleA=path;
            else vm.CycleB=path;
        }
        catch(Exception ex){vm.CycleFileStatus=ex.Message;}
    }

    private async void SaveCycle(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || TopLevel.GetTopLevel(this) is not {} top)return;
        var confirmation=vm.CycleConfirmation;
        bool StillCurrent() => ReferenceEquals(DataContext,vm) && ReferenceEquals(confirmation,vm.CycleConfirmation);
        try
        {
            var cycle=vm.PrepareCycle();
            var file=await top.StorageProvider.SaveFilePickerAsync(new(){Title="Neue private Zyklusdatei",
                SuggestedFileName="OBDetektiv-Zyklus.json",DefaultExtension="json",FileTypeChoices=[Json]});
            if(file==null || !StillCurrent())return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>GraCycles.SaveNew(cycle,path));
            if(!StillCurrent())return;
            vm.ConfirmCycle=false;
            vm.CycleFileStatus="Zyklus "+cycle.Context.CycleId+" als neue Datei gespeichert.";
        }
        catch(Exception ex){if(StillCurrent())vm.CycleFileStatus="Nicht gespeichert · "+ex.Message;}
    }
}
