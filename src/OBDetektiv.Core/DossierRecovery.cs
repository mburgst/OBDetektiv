namespace OBDetektiv.Core;

// Opt-in recovery, isolated per application instance. Never opens hardware or restores automatically.
// A successful commit alternates two slots; the previous complete file remains available.
public sealed class DossierRecovery
{
    private readonly string _directory;
    private int _next;
    public string DirectoryPath=>_directory;
    public static string DefaultRoot=>AppPaths.Combine("recovery");
    public DossierRecovery(string root)
    {
        _directory=Path.Combine(Path.GetFullPath(root),DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss",System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N"));
    }
    public string Save(DossierInput input)
    {
        Directory.CreateDirectory(_directory);
        string pending=Path.Combine(_directory,"pending-"+Guid.NewGuid().ToString("N")+".tmp");
        string target=Path.Combine(_directory,$"checkpoint-{_next}.autodiag-case.json");
        try
        {
            DiagnosticDossier.SaveNew(pending,input);
            // Publish only a fully written file, within the same private session directory.
            File.Move(pending,target,overwrite:true);
            _next=1-_next;
            return target;
        }
        finally { if(File.Exists(pending))File.Delete(pending); }
    }
}
