namespace OBDetektiv.Desktop;

internal static class DesktopFiles
{
    private static readonly string? ExportFolder=FindExportFolder();

    public static string DefaultPath(string fileName)=>ExportFolder is {} folder?Path.Combine(folder,fileName):"";

    public static string PrepareExport(string path)
    {
        string target=Path.GetFullPath(path);
        if(ExportFolder is {} folder&&string.Equals(Path.GetDirectoryName(target),folder,
            OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))
            Directory.CreateDirectory(folder);
        return target;
    }

    private static string? FindExportFolder()
    {
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.IsPathFullyQualified(local)?OBDetektiv.Core.AppPaths.Combine("private"):null;
    }
}
