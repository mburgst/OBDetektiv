using OBDetektiv.Core;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private string _elmFileStatus="",_elmArchivePath="",_elmArchiveStatus="";
    internal ElmReading? ElmSnapshot=>_elmResult;
    public bool CanSaveElm=>!HardwareBusy && ElmSnapshot!=null && ElmFaultSnapshot==null;
    public string ElmFileStatus {get=>_elmFileStatus;internal set{_elmFileStatus=value;Notify();}}

    public string ElmArchivePath
    {
        get=>_elmArchivePath;
        set
        {
            if(value==_elmArchivePath)return;
            _elmArchivePath=value;
            Notify();
            SetElmArchive(null,"");
        }
    }
    public ElmEvidence? ElmArchive {get;private set;}
    public bool HasElmArchive=>ElmArchive!=null;
    public string ElmArchiveText=>ElmArchive?.Summary??"";
    public string ElmArchiveStatus {get=>_elmArchiveStatus;internal set{_elmArchiveStatus=value;Notify();}}
    public ICommand ReviewElmCommand {get;private set;}=null!;

    private void SetElmArchive(ElmEvidence? result,string message)
    {
        ElmArchive=result;
        ElmArchiveStatus=message;
        Notify(nameof(HasElmArchive));
        Notify(nameof(ElmArchiveText));
    }

    private void InitializeElmEvidence()
    {
        ReviewElmCommand=new ActionCommand(_=>
        {
            if(HardwareBusy)return;
            ElmConsent=false;
            try{SetElmArchive(ElmEvidence.Load(ElmArchivePath),"");}
            catch(Exception ex){SetElmArchive(null,"Keine Auswertung · "+ex.Message);}
        });
    }
}

public partial class MainWindow
{
    private async void SaveElmFaults_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || !vm.CanSaveElmFaults || vm.ElmFaultSnapshot is not {} snapshot)return;
        try
        {
            var file=await StorageProvider.SaveFilePickerAsync(new(){
                Title="Privates ELM327-Prüfprotokoll speichern",SuggestedFileName="OBDetektiv-ELM-Fehlerspeicher.json",
                DefaultExtension="json",FileTypeChoices=[InventoryJson]});
            if(file==null || !ReferenceEquals(snapshot,vm.ElmFaultSnapshot))return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>ElmFaults.SaveNew(snapshot,path));
            if(ReferenceEquals(snapshot,vm.ElmFaultSnapshot))vm.ElmFileStatus="Privates Prüfprotokoll gespeichert.";
        }
        catch(Exception ex){if(ReferenceEquals(snapshot,vm.ElmFaultSnapshot))vm.ElmFileStatus="Nicht gespeichert · "+ex.Message;}
    }

    internal static string ElmFileName(string source) =>
        source=="simulation"?"OBDetektiv-ELM-Simulation.json":"OBDetektiv-ELM-Einzelbefund.json";

    private async void SaveElm_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || !vm.CanSaveElm || vm.ElmSnapshot is not {} snapshot)return;
        try
        {
            var file=await StorageProvider.SaveFilePickerAsync(new()
            {
                Title="Privaten ELM327-Einzelbefund speichern",
                SuggestedFileName=ElmFileName(snapshot.Source),
                DefaultExtension="json",FileTypeChoices=[InventoryJson]
            });
            if(file==null || !ReferenceEquals(snapshot,vm.ElmSnapshot))return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>ElmEvidence.SaveNew(snapshot,path));
            if(ReferenceEquals(snapshot,vm.ElmSnapshot))vm.ElmFileStatus="Privater Einzelbefund gespeichert.";
        }
        catch(Exception ex){if(ReferenceEquals(snapshot,vm.ElmSnapshot))vm.ElmFileStatus="Nicht gespeichert · "+ex.Message;}
    }

    private async void OpenElm_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || vm.HardwareBusy)return;
        try
        {
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="ELM327-Einzelbefund auswählen",FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            vm.ElmArchivePath=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            vm.ReviewElmCommand.Execute(null);
        }
        catch(Exception ex){vm.ElmArchivePath="";vm.ElmArchiveStatus="Öffnen fehlgeschlagen · "+ex.Message;}
    }

    private async void SaveElmSheet_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || vm.ElmArchive is not {} report)return;
        var message=await TestSheetDialog.Save(this,"ELM-Einzelbefund",report.Html);
        if(ReferenceEquals(vm.ElmArchive,report))vm.ElmArchiveStatus=message;
    }
}
