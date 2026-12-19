using OBDetektiv.Core;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public IReadOnlyList<VehicleLabScenario> VehicleLabScenarios=>VirtualVehicleLab.Scenarios;
    private VehicleLabScenario? _vehicleLabScenario=VirtualVehicleLab.Scenarios[0];
    private VehicleLabResult? _vehicleLabResult;
    public VehicleLabScenario? VehicleLabSelectedScenario {get=>_vehicleLabScenario;set{if(value==_vehicleLabScenario)return;_vehicleLabScenario=value;Notify();RefreshVehicleLab([]);}}
    public IReadOnlyList<VehicleLabChoice> VehicleLabChoices=>_vehicleLabResult?.Choices??[];
    private VehicleLabChoice? _vehicleLabChoice;
    public VehicleLabChoice? VehicleLabSelectedCheck{get=>_vehicleLabChoice;set{_vehicleLabChoice=value;Notify();}}
    private string _vehicleLabSummary="Virtuelles Fahrzeug auswählen.";
    public string VehicleLabSummary{get=>_vehicleLabSummary;private set{_vehicleLabSummary=value;Notify();}}
    private bool _vehicleLabReplaceConfirmed;
    public bool VehicleLabReplaceConfirmed{get=>_vehicleLabReplaceConfirmed;set{if(_vehicleLabReplaceConfirmed==value)return;_vehicleLabReplaceConfirmed=value;Notify();}}
    public ICommand VehicleLabRunCommand{get;private set;}=null!;
    public ICommand VehicleLabResetCommand{get;private set;}=null!;
    public ICommand VehicleLabDossierCommand{get;private set;}=null!;
    private void RefreshVehicleLab(IReadOnlyList<string> checks)
    {
        _vehicleLabResult=null;VehicleLabReplaceConfirmed=false;
        try{_vehicleLabResult=VirtualVehicleLab.Run((_vehicleLabScenario??throw new InvalidOperationException("Szenario auswählen.")).Id,checks);VehicleLabSummary=VirtualVehicleLab.Summary(_vehicleLabResult);}
        catch(Exception ex){VehicleLabSummary="Keine gültige Simulation: "+ex.Message;}
        Notify(nameof(VehicleLabChoices));VehicleLabSelectedCheck=VehicleLabChoices.FirstOrDefault();
    }
    private void InitializeVehicleLab()
    {
        VehicleLabRunCommand=new ActionCommand(_=>{
            if(_vehicleLabResult is {} result&&VehicleLabSelectedCheck is {} check&&result.Choices.Any(c=>c.CheckId==check.CheckId))
                RefreshVehicleLab([..result.Observations.Select(o=>o.CheckId),check.CheckId]);
        });
        VehicleLabResetCommand=new ActionCommand(_=>RefreshVehicleLab([]));
        VehicleLabDossierCommand=new ActionCommand(_=>{
            if(_vehicleLabResult is null||!VehicleLabReplaceConfirmed){VehicleLabSummary="Bitte gültige Simulation und ausdrückliche Bestätigung zur Aktenübernahme wählen.";return;}
            try{ImportDossier(_vehicleLabResult.Dossier);VehicleLabReplaceConfirmed=false;VehicleLabSummary=VirtualVehicleLab.Summary(_vehicleLabResult)+"\n\nSimulierte Akte übernommen. Sie ist noch nicht gespeichert.";}
            catch(Exception ex){VehicleLabSummary="Akte nicht übernommen: "+ex.Message;}
        });
        RefreshVehicleLab([]);
    }
}
