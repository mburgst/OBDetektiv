using OBDetektiv.Core;
using System.Windows.Input;
namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public IReadOnlyList<TelemetryLabScenario> TelemetryLabScenarios=>VirtualTelemetryLab.Scenarios;
    private TelemetryLabScenario? _telemetryLabSelected=VirtualTelemetryLab.Scenarios[0];
    private bool _telemetryLabConfirmed;
    private string _telemetryLabStatus="Synthetisches Szenario wählen. Keine Hardwarekommunikation.";
    public TelemetryLabScenario? TelemetryLabSelected{get=>_telemetryLabSelected;set{if(_telemetryLabSelected==value)return;_telemetryLabSelected=value;Notify();TelemetryLabConfirmed=false;TelemetryLabStatus=value?.Description??"Szenario wählen.";}}
    public bool TelemetryLabConfirmed{get=>_telemetryLabConfirmed;set{if(_telemetryLabConfirmed==value)return;_telemetryLabConfirmed=value;Notify();}}
    public string TelemetryLabStatus{get=>_telemetryLabStatus;private set{_telemetryLabStatus=value;Notify();}}
    public ICommand TelemetryLabMeasurementCommand{get;private set;}=null!;
    public ICommand TelemetryLabDossierCommand{get;private set;}=null!;
    private void InitializeTelemetryLab()
    {
        void Use(bool dossier)
        {
            if(!TelemetryLabConfirmed||TelemetryLabSelected is not {} scenario){TelemetryLabStatus="Bitte Szenario wählen und Ersetzen ausdrücklich bestätigen.";return;}
            TelemetryLabConfirmed=false;
            try{
                if(dossier){ImportDossier(VirtualTelemetryLab.Dossier(scenario.Id));Page=17;}
                else{ImportMeasurement(VirtualTelemetryLab.Create(scenario.Id));InstrumentProfile=scenario.Topic=="coolant"?0:1;ApplyInstrumentProfileCommand.Execute(null);Page=15;}
                TelemetryLabStatus="Synthetische Daten übernommen; noch nicht gespeichert.";
            }catch(Exception ex){TelemetryLabStatus=ex.Message;}
        }
        TelemetryLabMeasurementCommand=new ActionCommand(_=>Use(false));TelemetryLabDossierCommand=new ActionCommand(_=>Use(true));
    }
}
