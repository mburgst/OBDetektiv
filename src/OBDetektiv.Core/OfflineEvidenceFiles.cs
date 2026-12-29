namespace OBDetektiv.Core;

public static class OfflineEvidenceFiles
{
    // The full path was normalized by the host. Only Windows has a drive prefix.
    internal static bool HasNonDriveColon(string full, bool windows) => full.AsSpan(windows ? 2 : 0).Contains(':');

    private static string LocalPath(string path, string extension)
    {
        var full = Path.GetFullPath(path);
        // Unix treats backslashes as filename characters and normalizes a leading //.
        // Check the original spelling too, and allow a colon only in a native drive prefix.
        if (!full.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) ||
            full.StartsWith(@"\\", StringComparison.Ordinal) || HasNonDriveColon(full, OperatingSystem.IsWindows()) ||
            OperatingSystem.IsWindows() && System.Text.RegularExpressions.Regex.IsMatch(full,
                @"(?i)(^|\\)(con|aux|nul|prn|com[0-9¹²³]|lpt[0-9¹²³]) *[.\\]"))
            throw new InvalidDataException($"Lokale {extension}-Datei erforderlich.");
        return full;
    }

    public static byte[] ReadJson(string path, int maxBytes)
    {
        using var stream = File.OpenRead(JsonPath(path));
        return BoundedSnapshot.Read(stream, maxBytes, "Aufzeichnung leer oder zu groß.",
            "Dateigröße geändert.", minBytes: 1);
    }

    public static string JsonPath(string path) => LocalPath(path,".json");
    public static void SaveHtml(string path,string html) => DiagnosticDossier.SaveNewText(LocalPath(path,".html"),html);
}
