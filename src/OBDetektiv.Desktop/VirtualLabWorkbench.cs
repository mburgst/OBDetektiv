using OBDetektiv.Core;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public IReadOnlyList<string> LabOperations=>VirtualEcuLab.Operations;
    private string _labOperation="part";
    private VirtualScenario? _labScenario=VirtualEcuLab.Scenarios[0];
    private string _labResult="Virtuelle Prüfung auswählen und starten. Keine Hardwarekommunikation.";
    public string LabOperation {get=>_labOperation;set{
        if(value is null||!LabOperations.Contains(value)||value==_labOperation)return;
        _labOperation=value;Notify();Notify(nameof(LabScenarios));
        LabScenario=LabScenarios.First();InvalidateLab();}}
    public IReadOnlyList<VirtualScenario> LabScenarios=>VirtualEcuLab.Scenarios.Where(s=>s.Id!="empty-faults"||LabOperation=="faults").ToArray();
    public VirtualScenario? LabScenario {get=>_labScenario;set{if(_labScenario==value)return;_labScenario=value;Notify();InvalidateLab();}}
    public string LabResult {get=>_labResult;private set{_labResult=value;Notify();}}
    private void InvalidateLab()=>LabResult="Auswahl geändert. Virtuelle Prüfung erneut starten.";
    public ICommand LabRunCommand{get;private set;}=null!;
    public ICommand LabSuiteCommand{get;private set;}=null!;
    private void InitializeVirtualLab()
    {
        InitializeVehicleLab();
        LabRunCommand=new ActionCommand(_=>{
            LabResult="Keine gültige Auswertung.";
            try {
                var result=VirtualEcuLab.Run(LabOperation,(LabScenario??throw new InvalidOperationException("Szenario auswählen.")).Id);
                LabResult=LabText.Ecu(result);
            }catch(Exception ex){LabResult="Labortest fehlgeschlagen: "+ex.Message;}
        });
        LabSuiteCommand=new ActionCommand(_=>{
            LabResult="Keine gültige Suite-Auswertung.";
            try {var suite=VirtualEcuLab.Suite();LabResult=LabText.Ecus(suite);}
            catch(Exception ex){LabResult="Laborsuite fehlgeschlagen: "+ex.Message;}
        });
    }
}
