using System.Windows.Input;
using OBDetektiv.Core;
namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public string[] UdsOperations { get; } = ["Teilenummer F187", "Software-Nummer F188", "Software-Version F189", "DTC-Status 19 02"];
    public string[] UdsScenarios { get; } = ["Positive Antwort", "Nicht unterstützt", "Pending (keine finale Antwort)", "Verkürzte Antwort"];
    private int _udsOperation;
    private int _udsScenario;
    private string _udsHex = "";
    private string _udsResult = "Noch keine Offline-Auswertung.";
    public int UdsOperationIndex { get=>_udsOperation; set { if(value<0||value>=UdsOperations.Length)return;_udsOperation=value;Notify();InvalidateUds();Notify(nameof(UdsRequestHex)); } }
    public int UdsScenarioIndex { get=>_udsScenario; set { if(value<0||value>=UdsScenarios.Length)return;_udsScenario=value;Notify();InvalidateUds(); } }
    public string UdsHex { get=>_udsHex; set { _udsHex=value;Notify();InvalidateUds(); } }
    public string UdsResult { get=>_udsResult; private set { _udsResult=value;Notify(); } }
    public string UdsRequestHex=>Convert.ToHexString(UdsRead.Request((UdsReadOperation)_udsOperation));
    public ICommand UdsDemoCommand { get; private set; }=null!;
    public ICommand UdsOfflineCommand { get; private set; }=null!;
    private void InvalidateUds()=>UdsResult="Eingabe geändert; bitte neu auswerten.";
    private void InitializeUds(){
        InitializeGra();
        UdsDemoCommand=new ActionCommand(_=>EvaluateUds(true));
        UdsOfflineCommand=new ActionCommand(_=>EvaluateUds(false));
    }
    private void EvaluateUds(bool demo){
        try{
            var operation=(UdsReadOperation)_udsOperation;
            var scenario=new[]{"positive","unsupported","pending","truncated"}[_udsScenario];
            var result=demo?UdsRead.Demo(operation,scenario):UdsRead.Offline(operation,UdsHex);
            UdsResult=ReportJson.Serialize(result);
        }catch(Exception ex){UdsResult="Keine gültige Auswertung: "+ex.Message;}
    }
}
