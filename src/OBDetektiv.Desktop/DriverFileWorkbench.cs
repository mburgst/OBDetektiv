using System.Windows.Input;
using OBDetektiv.J2534;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private string _driverFilePath="";
    private string _driverFileStatus="Noch keine Datei geprüft.";
    private int _driverFileRevision;
    public string DriverFilePath
    {
        get=>_driverFilePath;
        set
        {
            if(_driverFilePath==value)return;
            _driverFileRevision++;
            _driverFilePath=value;
            DriverFileStatus="Pfad geändert. Datei prüfen.";
            Notify();Notify(nameof(CanInspectDriverFile));
        }
    }
    public string DriverFileStatus{get=>_driverFileStatus;private set{_driverFileStatus=value;Notify();}}
    public bool CanInspectDriverFile=>!string.IsNullOrWhiteSpace(DriverFilePath);
    public ICommand InspectDriverFileCommand{get;private set;}=null!;

    private void InitializeDriverFileInspection()
    {
        InspectDriverFileCommand=new ActionCommand(async _=>
        {
            if(!CanInspectDriverFile)return;
            string path=DriverFilePath;
            int revision=++_driverFileRevision;
            DriverFileStatus="Datei wird gelesen …";
            try
            {
                var report=await Task.Run(()=>DriverInspection.InspectFile(path));
                if(revision==_driverFileRevision)DriverFileStatus=DriverInspection.Summary(report);
            }
            catch(Exception ex)
            {
                if(revision==_driverFileRevision)DriverFileStatus="Dateiprüfung fehlgeschlagen: "+ex.Message;
            }
        });
    }
}
