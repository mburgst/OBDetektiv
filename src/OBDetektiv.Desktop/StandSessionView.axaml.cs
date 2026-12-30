using OBDetektiv.J2534;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace OBDetektiv.Desktop;

public partial class StandSessionView : UserControl
{
    private static readonly FilePickerFileType Json=new("OBDetektiv JSON"){Patterns=["*.json"]};
    public StandSessionView()=>InitializeComponent();

    private void GuidePair(object? sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.GuideLogPair();

    private async void PickLogFile(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || sender is not Button button || TopLevel.GetTopLevel(this) is not {} top)return;
        try
        {
            var files=await top.StorageProvider.OpenFilePickerAsync(new(){Title=button.Content?.ToString(),FileTypeFilter=[Json]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            vm.ResetLogResult();
            switch(button.Tag)
            {
                case "A":vm.LogA=path;break;
                case "B":vm.LogB=path;break;
                case "supply":vm.LogSupply=path;break;
                case "gra":vm.LogSignals=path;break;
            }
        }
        catch(Exception ex){vm.ResetLogResult(ex.Message);}
    }

    private async void SaveLog(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || TopLevel.GetTopLevel(this) is not {} top)return;
        try
        {
            var draft=vm.ConfirmedLog();
            var file=await top.StorageProvider.SaveFilePickerAsync(new(){Title="Neues privates Standprotokoll",
                SuggestedFileName="OBDetektiv-Standprotokoll.json",DefaultExtension="json",FileTypeChoices=[Json]});
            if(file==null || !ReferenceEquals(draft,vm.ConfirmedLog()))return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            vm.LogConfirmed=false;
            await Task.Run(()=>StandSessions.SaveNew(draft,path));
            if(!ReferenceEquals(draft,vm.LogDraft))return;
            vm.LogResetCommand.Execute(null);
            vm.LogEditing=false;
            vm.LogA=path;
            vm.LogReadCommand.Execute(null);
            if(vm.HasLogReview)vm.LogStatus="Privates Protokoll gespeichert und als A geöffnet.";
        }
        catch(Exception ex){vm.LogStatus="Speicherfehler · "+ex.Message;}
    }

    private async void SaveLogSheet(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || vm.LogReview is not {} review || vm.HasLogDraft)return;
        var status=await TestSheetDialog.Save(this,"Standprotokoll",review.Html);
        if(ReferenceEquals(vm.LogReview,review))vm.LogStatus=status;
    }
}
