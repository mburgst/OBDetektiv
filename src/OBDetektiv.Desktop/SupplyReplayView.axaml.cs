using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace OBDetektiv.Desktop;

public partial class SupplyReplayView : UserControl
{
    public SupplyReplayView()=>InitializeComponent();

    private async void PickArchive(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || TopLevel.GetTopLevel(this) is not {} top)return;
        try
        {
            var files=await top.StorageProvider.OpenFilePickerAsync(new()
            {
                Title="Private Spannungsreihe auswählen",
                FileTypeFilter=[new FilePickerFileType("Spannungsreihe"){Patterns=["*.json"]}]
            });
            if(files.Count==0)return;
            vm.ArchivePath=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            vm.ReadArchiveCommand.Execute(null);
        }
        catch(Exception ex){vm.ArchiveStatus=ex.Message;}
    }

    private async void SaveArchiveSheet(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || vm.ArchivedSupply is not {} archive)return;
        var status=await TestSheetDialog.Save(this,"Spannung",archive.Html);
        if(ReferenceEquals(vm.ArchivedSupply,archive))vm.ArchiveStatus=status;
    }
}
