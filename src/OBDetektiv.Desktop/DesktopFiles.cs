namespace OBDetektiv.Desktop;

internal static class DesktopFiles
{
    private static readonly ExportPaths Paths = new(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        () => OBDetektiv.Core.AppPaths.Combine("private"), OperatingSystem.IsWindows());

    public static string DefaultPath(string fileName) => Paths.DefaultPath(fileName);
    public static string PrepareExport(string path) => Paths.PrepareExport(path);
}

// Only the app's own directory may be created implicitly. An explicit path
// still works when the operating system cannot provide a profile location.
internal sealed class ExportPaths(string local, Func<string> resolveFolder, bool windows)
{
    private readonly string? folder = Path.IsPathFullyQualified(local) ? resolveFolder() : null;

    internal string DefaultPath(string fileName) => folder is null ? "" : Path.Combine(folder, fileName);

    internal string PrepareExport(string path)
    {
        string target = Path.GetFullPath(path);
        if (folder != null && string.Equals(Path.GetDirectoryName(target), folder,
            windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            Directory.CreateDirectory(folder);
        return target;
    }
}
