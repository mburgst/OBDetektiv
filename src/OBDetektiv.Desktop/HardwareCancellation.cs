using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.J2534;
namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    private CancellationTokenSource? _hardwareCancellation;
    private bool _hardwareLocked;
    public bool HardwareLocked=>_hardwareLocked;
    public bool CanCancelHardware=>HardwareBusy&&_hardwareCancellation is {IsCancellationRequested:false};
    private CancellationToken HardwareToken=>_hardwareCancellation?.Token??throw new InvalidOperationException("Kein aktiver Hardwarevorgang.");
    public ICommand CancelHardwareCommand{get;private set;}=null!;
    public ICommand LifecycleSuiteCommand{get;private set;}=null!;
    private string _hardwareOperationInfo="Kein aktiver Worker. Stage-Journal optional über OBDETEKTIV_OPERATION_LOG=1.";
    public string HardwareOperationInfo{get=>_hardwareOperationInfo;private set{_hardwareOperationInfo=value;Notify();}}
    private void InitializeHardwareCancellation(){
        TestStartupCommand=new ActionCommand(async _=>await TestStartup());
        CancelHardwareCommand=new ActionCommand(_=>RequestHardwareCancellation());
        LifecycleSuiteCommand=new ActionCommand(_=>{
            var runs=VirtualLifecycleLab.Suite();
            AdapterLabText=$"SIMULATION · Lifecycle {runs.Count(x=>x.MatchesExpectation)}/{runs.Count}\n"+string.Join("\n",runs.Select(x=>$"{(x.MatchesExpectation?"OK":"FAIL")} · {x.Scenario}: {string.Join(" → ",x.Stages)} · Fehler {x.Errors}"));
        });
    }
    private void BeginHardware(){_standStop=null;ResetStandDemo();_hardwareCancellation=new();HardwareOperationInfo="Worker läuft. Abbruch möglich; keine automatische Wiederholung.";HardwareBusy=true;}
    private void EndHardware(){_hardwareCancellation?.Dispose();_hardwareCancellation=null;HardwareBusy=false;}
    public void RequestHardwareCancellation()
    {
        if(!CanCancelHardware)return;
        _hardwareCancellation!.Cancel();
        InvalidateHardware();
        ClearProbePreparation();
        HardwareOperationInfo=_statusOnly?"Statusprüfung wird abgebrochen. Prozessende abwarten.":
            "Abbruch angefordert. Prozessende abwarten; Adapter anschließend manuell prüfen und neu verbinden.";
        Notify(nameof(CanCancelHardware));
    }
    private void LockHardware()
    {
        _hardwareLocked=true;
        Notify(nameof(HardwareLocked));
        Notify(nameof(HardwareIdle));
        NotifyElmControls();
    }
    private void HandleHardwareFailure(Exception ex){
        if(ex is WorkerStatusException status)
        {
            InvalidateStartup();
            HardwareOperationInfo=StartupText="Stopp vor dem angeforderten Schritt · "+status.Result.Summary;
            _standStop=StartupText;
            return;
        }
        _standStop=ex.Message.Contains("PassThruOpen: J2534-Status 0x00000009",StringComparison.Ordinal)
            ? StandTestLab.OpenTimeoutAdvice : "Stopp · "+ex.Message;
        InvalidateHardware();ClearProbePreparation();
        if(ex is WorkerTerminationException) LockHardware();
        HardwareOperationInfo=ex is WorkerTerminationException?ex.Message:ex is OperationCanceledException or TimeoutException?"Abbruch/Timeout. Adapter manuell prüfen und neu verbinden. "+ex.Message:"Worker-Prüfung fehlgeschlagen: "+ex.Message;
    }
    private async Task<WorkerResult> RunHardwareWorker(string path,IEnumerable<string> args,TimeSpan timeout,WorkerJournalRequest? journal=null){
        HardwareToken.ThrowIfCancellationRequested();
        var result=await _worker.RunAsync(path,args,timeout,HardwareToken,journal);
        HardwareToken.ThrowIfCancellationRequested();
        HardwareOperationInfo=$"Worker beendet · Exitcode {result.ExitCode}"+(result.RunId is null?" · Stage-Journal aus":" · Journal-ID: "+result.RunId);
        return result;
    }
}
