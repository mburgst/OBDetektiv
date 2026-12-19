using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed record SupplyDisplayRow(string Index,string Time,string Volts,string Finding,bool Stop);

public sealed partial class MainViewModel
{
    private string _archivePath="",_archiveStatus="";
    public string ArchivePath
    {
        get=>_archivePath;
        set
        {
            if(value==_archivePath)return;
            _archivePath=value;
            Notify();
            SetArchive(null,"Datei ausgewählt · bitte auswerten.");
        }
    }
    public string ArchiveStatus { get=>_archiveStatus; internal set {_archiveStatus=value;Notify();} }
    public SupplyReplay? ArchivedSupply { get; private set; }
    public bool HasArchive=>ArchivedSupply!=null;
    public string SupplyArchiveLabel=>ArchivedSupply?.Label??"";
    public string ArchiveSummary=>ArchivedSupply?.Summary??"";
    public string ArchiveNext=>ArchivedSupply?.NextCheck??"";
    public string ArchiveLimit=>ArchivedSupply?.Limit??"";
    public SupplyDisplayRow[] ArchiveRows=>ArchivedSupply?.Points.Select(p=>new SupplyDisplayRow(
        p.Number.ToString("00"),p.Utc?.ToString("dd.MM.yyyy HH:mm:ss")??"unbekannt",
        SupplyReplay.Voltage(p.Volts),(p.Stop?"Stopp · ":"")+p.Finding,p.Stop)).ToArray()??[];

    public ICommand ReadArchiveCommand { get; private set; }=null!;
    public ICommand DemoArchiveCommand { get; private set; }=null!;
    private void InitializeArchive()
    {
        DemoArchiveCommand=new ActionCommand(_=>
        {
            ArchivePath="";
            SetArchive(SupplyReplay.Parse(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
                SupplyReplay.Example(),ReportJson.Options)),"");
        });
        ReadArchiveCommand=new ActionCommand(_=>
        {
            try { SetArchive(SupplyReplay.Load(ArchivePath),""); }
            catch(Exception ex){ SetArchive(null,"Keine Auswertung · "+ex.Message); }
        });
    }

    private void SetArchive(SupplyReplay? archive,string status)
    {
        ArchivedSupply=archive;
        ArchiveStatus=status;
        Notify(nameof(ArchivedSupply));
        Notify(nameof(SupplyArchiveLabel));
        Notify(nameof(ArchiveSummary));
        Notify(nameof(ArchiveNext));
        Notify(nameof(ArchiveLimit));
        Notify(nameof(ArchiveRows));
        Notify(nameof(HasArchive));
    }
}
