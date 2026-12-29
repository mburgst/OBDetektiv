namespace OBDetektiv.Core;

// Local data folder of the application. Until v0.9.27 the project was called AutoDiag and
// stored its data under %LocalAppData%\AutoDiag. On first use the old folder is copied once
// into the new folder. The old folder stays untouched as a fallback; nothing is deleted.
public static class AppPaths
{
    public const string FolderName = "OBDetektiv";
    public const string LegacyFolderName = "AutoDiag";

    // Kept from the AutoDiag era on purpose: old and renamed builds must exclude each other
    // when they access the same adapter.
    public const string AdapterMutex = "AutoDiag.J2534.Probe.v1";

    // Test runs (UI smoke test) set this to an empty temporary folder so that they never read
    // or change the real data of the user. Only an absolute path is accepted; no migration runs.
    public const string DataRootVariable = "OBDETEKTIV_DATA_ROOT";

    private static string? OverrideRoot =>
        Environment.GetEnvironmentVariable(DataRootVariable) is { Length: > 0 } path && Path.IsPathFullyQualified(path)
            ? path : null;

    public static bool IsOverridden => OverrideRoot is not null;

    // Do not even resolve the user's profile when an isolated root was supplied.
    internal static string ResolveRoot(Func<string> getLocalAppData) => OverrideRoot ?? PrepareRoot(getLocalAppData());

    private static readonly Func<string> ReadLocalAppData =
        () => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly Lazy<string> MigratedRoot = new(() => ResolveRoot(ReadLocalAppData));

    // %LocalAppData%\OBDetektiv, with the one-time migration applied.
    public static string Root => MigratedRoot.Value;

    public static string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    public static string? MigrationNote { get; private set; }

    public static string PrepareRoot(string localAppData)
    {
        string root = Path.Combine(localAppData, FolderName);
        if (!Path.IsPathFullyQualified(localAppData)) return root;
        string legacy = Path.Combine(localAppData, LegacyFolderName);
        if (Directory.Exists(root) || !Directory.Exists(legacy)) return root;
        string staging = Path.Combine(localAppData, FolderName + ".migrating-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyTree(legacy, staging);
            File.WriteAllText(Path.Combine(staging, "MIGRATED-FROM-AUTODIAG.txt"),
                $"Kopiert aus {legacy} am {DateTimeOffset.UtcNow:O}. Der alte Ordner bleibt unverändert erhalten.{Environment.NewLine}");
            Directory.Move(staging, root);
            MigrationNote = $"Daten aus {legacy} nach {root} übernommen. Der alte Ordner bleibt erhalten.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Leave no half-copied folder behind; a later start tries again.
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            MigrationNote = $"Übernahme aus {legacy} fehlgeschlagen: {ex.Message} Alte Daten bleiben dort erhalten.";
        }
        return root;
    }

    private static void CopyTree(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: false);
        foreach (var dir in Directory.EnumerateDirectories(source))
        {
            // Do not follow links or junctions out of the data folder.
            if (new DirectoryInfo(dir).LinkTarget != null) continue;
            CopyTree(dir, Path.Combine(target, Path.GetFileName(dir)));
        }
    }
}
