namespace OBDetektiv.Core;

public static class OfflineEvidenceFiles
{
    private static string LocalPath(string path, string extension)
    {
        var full = Path.GetFullPath(path);
        // Unix treats backslashes as filename characters and normalizes a leading //.
        // Check the original spelling too, and allow a colon only in a native drive prefix.
        var local = full.AsSpan(OperatingSystem.IsWindows() ? 2 : 0);
        if (!full.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) ||
            full.StartsWith(@"\\", StringComparison.Ordinal) || local.Contains(':') ||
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
