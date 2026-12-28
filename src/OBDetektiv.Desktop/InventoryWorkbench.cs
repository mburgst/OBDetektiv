using System.Windows.Input;
using OBDetektiv.Core;
namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private string _moduleSearch="";
    public string ModuleSearch { get=>_moduleSearch; set { if(_moduleSearch==value)return;_moduleSearch=value??"";Notify();Notify(nameof(InventoryRows));Notify(nameof(InventoryCountText)); } }
    private InventoryReview? _inventory;
    private IReadOnlyList<InventoryRow>? _emptyInventory;
    private IReadOnlyList<InventoryRow> EmptyInventory => _emptyInventory ??= ModuleInventory.Review(ModuleInventory.Empty()).Modules;
    public string InventoryCountText => InventoryRows.Count==0?"Keine passenden Steuergeräte.":$"{InventoryRows.Count} / {VehicleCatalog.Q5.Count} Kandidaten";
    public IReadOnlyList<InventoryRow> InventoryRows => (_inventory?.Modules ?? EmptyInventory)
        .Where(x=>string.IsNullOrWhiteSpace(ModuleSearch)||$"{x.Address} {x.Name} {x.Protocol} {x.PartNumber} {x.SoftwareVersion}".Contains(ModuleSearch.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
    private string? _inventoryInput;
    public string InventoryInput
    {
        get => _inventoryInput ??= ReportJson.Serialize(ModuleInventory.Empty());
        set
        {
            value ??= "";
            if (_inventoryInput == value) return;
            _inventoryInput = value;
            _inventory = null;
            Notify();
            InventoryStatus = "Eingabe geändert; bitte neu prüfen.";
            Notify(nameof(InventoryRows));
            Notify(nameof(InventoryCountText));
        }
    }
    private string _inventoryStatus="Keine Beobachtung importiert. Nur Kandidatenliste.";
    public string InventoryStatus {get=>_inventoryStatus;private set{_inventoryStatus=value;Notify();}}
    public ICommand InventoryAnalyzeCommand {get;private set;}=null!;
    public ICommand InventoryDemoCommand {get;private set;}=null!;
    public ICommand InventoryResetCommand {get;private set;}=null!;
    private void InitializeInventory()
    {
        InitializeReferenceScans();
        InventoryAnalyzeCommand=new ActionCommand(_=>AnalyzeInventory());
        InventoryDemoCommand=new ActionCommand(_=>{InventoryInput=ReportJson.Serialize(ModuleInventory.DemoCapture());AnalyzeInventory();});
        InventoryResetCommand=new ActionCommand(_=>{InventoryInput=ReportJson.Serialize(ModuleInventory.Empty());ModuleSearch="";});
    }
    public void ImportInventory(InventoryCapture capture){InventoryInput=ReportJson.Serialize(capture);AnalyzeInventory();}
    public void InventoryFileStatus(string message){InventoryStatus=message+"\n"+(_inventory is null?"Keine ausgewertete Beobachtung.":$"Aktuelle Ansicht: {_inventory.Source}, {_inventory.CapturedAt:O}.");}
    private void AnalyzeInventory()
    {
        _inventory=null;
        try {
            _inventory=ModuleInventory.Review(ModuleInventory.Parse(InventoryInput));
            InventoryStatus=$"{_inventory.Source.ToUpperInvariant()} · {_inventory.ReportedPresent} als verbaut gemeldet · {_inventory.IdentityCandidates} Identitätskandidaten · {_inventory.NotObserved} ohne Beobachtung.\n{_inventory.Limitation}";
        } catch(Exception ex){InventoryStatus="Keine gültige Auswertung: "+ex.Message;}
        Notify(nameof(InventoryRows));Notify(nameof(InventoryCountText));
    }
}
