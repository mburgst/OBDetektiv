using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
namespace OBDetektiv.J2534;

public record DriverInspectionResult(string Source,string DriverId,string Api,string DiscoveredArchitecture,string PeArchitecture,
    bool IsDll,string? Sha256,bool MatchesProcess,bool Candidate,string Detail)
{
    public ProbeExportReview? ProbeExports{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CanExportReview? CanExports{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RegisteredLibraryPath{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? MatchesExpectedSha256{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? LoaderEvidence { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SandboxLoadObservation? SandboxObservation => Gd101LoaderReview.Observation(this);
    public bool ProbeCandidate => LoaderEvidence switch
    {
        Gd101LoaderReview.Evidence => Gd101LoaderReview.Matches(this),
        null => Candidate && ProbeExports is { RequiredPresent: true } exports &&
            exports.Entries.Any(x => x.Name == "PassThruIoctl" && x.State is "missing" or "named" or "forwarded"),
        _ => false
    };
}

public static class DriverInspection
{
    // Parse bytes, never load or invoke the DLL. A candidate is not an ABI validation.
    public static DriverInspectionResult Inspect(Driver driver)=>Inspect(driver.LibraryPath,driver);

    public static DriverInspectionResult InspectFile(string path)=>Inspect(Path.GetFullPath(path),null);

    internal static DriverInspectionResult InspectOpened(Driver driver,FileStream stream)=>InspectStream(stream,driver);

    private static DriverInspectionResult Inspect(string path,Driver? driver)
    {
        if(!Path.IsPathFullyQualified(path)||!File.Exists(path))return Failure(driver,"DLL fehlt oder Pfad ist relativ.");
        try
        {
            using var stream=File.OpenRead(path);
            return InspectStream(stream,driver);
        }
        catch(Exception ex) when(ex is IOException or BadImageFormatException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return Failure(driver,"PE-Prüfung fehlgeschlagen: "+ex.GetType().Name);
        }
    }

    private static DriverInspectionResult Failure(Driver? driver,string detail)=>
        new(driver is null?"offline-driver-file":"offline-driver-inspection",driver?.Id??"",driver?.Api??"unregistered",
            driver?.Architecture??"unknown","unknown",false,null,false,false,detail){RegisteredLibraryPath=driver?.LibraryPath};

    private static DriverInspectionResult InspectStream(FileStream stream,Driver? driver)
    {
        var arch=RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        string source=driver is null?"offline-driver-file":"offline-driver-inspection";
        string id=driver?.Id??"",api=driver?.Api??"unregistered",discovered=driver?.Architecture??"unknown";
        if(stream.Length>256L*1024*1024)return Failure(driver,"DLL überschreitet das Prüflimit.");
        using var pe=new PEReader(stream,PEStreamOptions.LeaveOpen);
        var header=pe.PEHeaders;
        var machine=header.CoffHeader.Machine switch{Machine.I386=>"x86",Machine.Amd64=>"x64",Machine.Arm64=>"arm64",_=>"unknown"};
        bool dll=header.PEHeader is not null&&(header.CoffHeader.Characteristics&Characteristics.Dll)!=0;
        stream.Position=0;var hash=Convert.ToHexString(SHA256.HashData(stream));
        bool match=machine==arch;
        bool candidate=dll&&match&&api=="04.04"&&machine==discovered;
        var exports=dll?ProbeExports.Inspect(pe):null;
        string detail=driver is null?"Dateiprüfung ohne Registry-Zuordnung.":
            candidate?"PE/DLL und Prozessarchitektur plausibel.":"API, DLL-Format oder Architektur passt nicht zum aktuellen Prozess.";
        var report = new DriverInspectionResult(source,id,api,discovered,machine,dll,hash,match,candidate,detail)
            {ProbeExports=exports,CanExports=dll ? ProbeExports.InspectCan(pe) : null,RegisteredLibraryPath=driver?.LibraryPath};
        return LinkLoaderEvidence(report);
    }

    internal static DriverInspectionResult LinkLoaderEvidence(DriverInspectionResult report) =>
        report with { LoaderEvidence = Gd101LoaderReview.Matches(report) ? Gd101LoaderReview.Evidence : null };

    internal static string SandboxNext(DriverInspectionResult report) =>
        report.ProbeCandidate && report.LoaderEvidence==Gd101LoaderReview.Evidence
            ? "Registrierte Adapterprobe separat bestätigen. Der Worker prüft die vier Probeziele erneut."
            : "Diese Dateiprüfung öffnet keinen Adapter. Für die Adapterprobe den registrierten x86-Treiber separat prüfen.";

    public static string Summary(DriverInspectionResult report)
    {
        if (report.SandboxObservation is {} observed)
        {
            string next=SandboxNext(report);
            return $"GD101 V2.3 erkannt · x86 · SHA-256 {report.Sha256}\n"+
                $"Windows-Sandbox vom {observed.StartedUtc:dd.MM.yyyy} · {observed.ResolvedTargets} von 10 Exporten aufgelöst. DLL geladen und entladen.\n"+
                "Adapterprobe · "+string.Join(", ",report.ProbeExports!.Entries.Select(e=>e.Name))+"\n"+
                "Roh-CAN · "+string.Join(", ",report.CanExports!.Entries.Select(e=>e.Name))+"\n"+
                "Datei stimmt mit dem früheren Ladebefund überein. Kein J2534-Aufruf im Ladetest.\n"+
                next+"\nAdapterkommunikation und Audi-Kanal offen · keine Live-Freigabe.";
        }
        var exports=report.ProbeExports;
        static string Describe(string state) => state switch
            {
                "named"=>"deklariert", "forwarded"=>"weitergeleitet, Ziel offen", "missing"=>"fehlt",
                "virtual-executable-target"=>"Ziel im ausführbaren virtuellen Bereich ohne Dateidaten",
                "invalid-target"=>"ungültiger Verweis", _=>"nicht auswertbar"
            };
        string entries=exports is null?"Keine DLL-Exportdaten.":string.Join("\n",exports.Entries.Select(x=>
            x.Name+(x.Required?"":" (Spannungsabfrage)")+" · "+Describe(x.State)));
        string review = "";
        if (report.LoaderEvidence == Gd101LoaderReview.Evidence && report.ProbeCandidate)
            review = "\nGD101 V2.3 erkannt. Alle vier Ziele wurden in der Windows-Sandbox aufgelöst. " +
                "Der Worker prüft sie nach deiner Bestätigung erneut, bevor er den Adapter öffnet.";
        else if (exports?.Entries.Any(x => x.State == "virtual-executable-target") == true)
            review = "\nAdapterprobe gesperrt. Die Datei enthält an diesen Zieladressen keinen statisch prüfbaren Einstiegspunkt.";
        string can="";
        if (report.CanExports is {Entries.Count:6} metadata)
        {
            var groups=metadata.Entries.GroupBy(e=>e.State).Select(g=>
                Describe(g.Key)+" · "+string.Join(", ",g.Select(e=>e.Name)));
            can="\nRoh-CAN · 6 separate Prüfungen · keine Live-Freigabe\n"+string.Join("\n",groups);
        }
        return report.Detail+"\nPE "+report.PeArchitecture+" · "+(report.IsDll?"DLL":"kein DLL-Abbild")+" · API "+(report.Api=="unregistered"?"unregistriert":report.Api)+
            "\nSHA-256 "+(report.Sha256??"unbekannt")+"\n"+entries+review+can+
            "\nHerstellervertrauen, tatsächliche Treiber-ABI und Adapter bleiben separat zu prüfen.";
    }
}
