using System.Windows.Input;
using OBDetektiv.J2534;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private bool _statusOnly;
    private string _startupText="";
    private static string? ElmArchitecture(string root)=>new[]{"x64","x86","arm64"}
        .FirstOrDefault(a=>File.Exists(Path.Combine(root,"probe-"+a,"OBDetektiv.Cli.exe")));

    public string StartupArchitecture=>ElmMode?ElmArchitecture(WorkerRoot)??"x64":SelectedDriver?.Architecture??"x86";
    public string StartupPath=>Path.Combine(WorkerRoot,"probe-"+StartupArchitecture,"OBDetektiv.Cli.exe");
    public string StartupText {get=>_startupText;private set{_startupText=value;Notify();}}
    public ICommand TestStartupCommand {get;private set;}=null!;

    private void ResetStartup()
    {
        StartupText="";
        Notify(nameof(StartupArchitecture));
        Notify(nameof(StartupPath));
    }

    private async Task TestStartup()
    {
        if(!HardwareIdle)return;
        var arch=StartupArchitecture;
        var path=Path.Combine(WorkerRoot,"probe-"+arch,"OBDetektiv.Cli.exe");
        var elm=ElmMode;
        ConfirmHardware=false;
        ConfirmStationary=false;
        ElmConsent=false;
        _statusOnly=true;
        _hardwareCancellation=new();
        HardwareBusy=true;
        HardwareOperationInfo=StartupText="Lokaler Worker-Status wird geprüft …";
        try
        {
            var result=await WorkerCompatibility.InspectAsync(path,arch,HardwareToken,requireElm:elm,requireEcuBinding:!elm);
            HardwareToken.ThrowIfCancellationRequested();
            StartupText=result.Summary+"\n"+result.Limit;
            if(!result.Compatible)InvalidateStartup();
        }
        catch(OperationCanceledException)
        {
            StartupText="Statusprüfung abgebrochen. Keine Hardwareoperation gestartet.";
        }
        catch(Exception ex)
        {
            if(ex is WorkerTerminationException)LockHardware();
            InvalidateStartup();
            StartupText="Statusprüfung fehlgeschlagen · "+ex.Message;
        }
        finally
        {
            HardwareOperationInfo=StartupText;
            _statusOnly=false;
            EndHardware();
        }
    }

    private void InvalidateStartup()
    {
        InvalidateHardware();
        ClearProbePreparation();
        if(ElmMode)ResetElmSelection();
    }
}
