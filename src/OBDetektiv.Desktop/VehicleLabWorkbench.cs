using OBDetektiv.Core;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public IReadOnlyList<VehicleLabScenario> VehicleLabScenarios=>VirtualVehicleLab.Scenarios;
    private VehicleLabScenario? _vehicleLabScenario=VirtualVehicleLab.Scenarios[0];
    private sealed class VehicleLabState(VehicleLabResult? result, string summary)
    {
        public VehicleLabResult? Result { get; } = result;
        public string Summary { get; set; } = summary;
        public VehicleLabChoice? Selected { get; set; } = result?.Choices.FirstOrDefault();
    }

    private VehicleLabState? _vehicleLab;
    private VehicleLabState VehicleLab => _vehicleLab ??= SimulateVehicle([]);
    public VehicleLabScenario? VehicleLabSelectedScenario
    {
        get => _vehicleLabScenario;
        set
        {
            if (value == _vehicleLabScenario) return;
            _vehicleLabScenario = value;
            Notify();
            RefreshVehicleLab([]);
        }
    }
    public IReadOnlyList<VehicleLabChoice> VehicleLabChoices => VehicleLab.Result?.Choices ?? [];
    public VehicleLabChoice? VehicleLabSelectedCheck { get => VehicleLab.Selected; set { VehicleLab.Selected = value; Notify(); } }
    public string VehicleLabSummary { get => VehicleLab.Summary; private set { VehicleLab.Summary = value; Notify(); } }
    private bool _vehicleLabReplaceConfirmed;
    public bool VehicleLabReplaceConfirmed{get=>_vehicleLabReplaceConfirmed;set{if(_vehicleLabReplaceConfirmed==value)return;_vehicleLabReplaceConfirmed=value;Notify();}}
    public ICommand VehicleLabRunCommand{get;private set;}=null!;
    public ICommand VehicleLabResetCommand{get;private set;}=null!;
    public ICommand VehicleLabDossierCommand{get;private set;}=null!;
    private VehicleLabState SimulateVehicle(IReadOnlyList<string> checks)
    {
        if (_vehicleLabScenario is null) return new(null, "Keine gültige Simulation: Szenario auswählen.");
        try
        {
            var result = VirtualVehicleLab.Run(_vehicleLabScenario.Id, checks);
            return new(result, VirtualVehicleLab.Summary(result));
        }
        catch (Exception ex) { return new(null, "Keine gültige Simulation: " + ex.Message); }
    }

    private void RefreshVehicleLab(IReadOnlyList<string> checks)
    {
        _vehicleLab = SimulateVehicle(checks);
        VehicleLabReplaceConfirmed = false;
        Notify(nameof(VehicleLabSummary));
        Notify(nameof(VehicleLabChoices));
        Notify(nameof(VehicleLabSelectedCheck));
    }

    private void InitializeVehicleLab()
    {
        VehicleLabRunCommand = new ActionCommand(_ =>
        {
            if (VehicleLab.Result is { } result && VehicleLabSelectedCheck is { } check &&
                result.Choices.Any(c => c.CheckId == check.CheckId))
                RefreshVehicleLab([.. result.Observations.Select(o => o.CheckId), check.CheckId]);
        });
        VehicleLabResetCommand = new ActionCommand(_ => RefreshVehicleLab([]));
        VehicleLabDossierCommand = new ActionCommand(_ => ImportVehicleSimulation());
    }

    private void ImportVehicleSimulation()
    {
        if (VehicleLab.Result is not { } result || !VehicleLabReplaceConfirmed)
        {
            VehicleLabSummary = "Bitte gültige Simulation und ausdrückliche Bestätigung zur Aktenübernahme wählen.";
            return;
        }
        try
        {
            ImportDossier(result.Dossier);
            VehicleLabReplaceConfirmed = false;
            VehicleLabSummary = VirtualVehicleLab.Summary(result) + "\n\nSimulierte Akte übernommen. Sie ist noch nicht gespeichert.";
        }
        catch (Exception ex) { VehicleLabSummary = "Akte nicht übernommen: " + ex.Message; }
    }
}
