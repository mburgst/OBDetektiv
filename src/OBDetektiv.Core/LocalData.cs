using System.Globalization;
using System.IO.Compression;

namespace OBDetektiv.Core;

// Overview, export and deletion of the history files OBDetektiv keeps on this PC. Only the two
// history stores are touched; nothing outside their own folder or file is ever deleted.
public sealed record LocalDataItem(string Name, string Path, int Entries, long Bytes, bool Exists);

public static class LocalData
{
    // The general folder plus one subfolder per vehicle profile; nothing deeper and no other files.
    private static IEnumerable<string> ReadingFiles(string root)
    {
        if (!Directory.Exists(root)) return [];
        var dirs = new[] { root }.Concat(Directory.EnumerateDirectories(root).Where(d => VehicleHistoryStore.IsProfileFolder(Path.GetFileName(d)) && new DirectoryInfo(d).LinkTarget == null));
        return dirs.SelectMany(d => Directory.EnumerateFiles(d, "*.json", SearchOption.TopDirectoryOnly)).Order(StringComparer.Ordinal).ToArray();
    }

    public static IReadOnlyList<LocalDataItem> Inventory(string vehicleHistoryDir, string batteryHistoryPath)
    {
        var files = ReadingFiles(vehicleHistoryDir).Select(f => new FileInfo(f)).ToArray();
        int batteryCount = 0;
        try { batteryCount = BatteryHistory.Load(batteryHistoryPath).Count; } catch (InvalidDataException) { batteryCount = -1; }
        var battery = new FileInfo(batteryHistoryPath);
        return [
            new("Fahrzeugdaten-Verlauf", vehicleHistoryDir, files.Length, files.Sum(f => f.Length), files.Length > 0),
            new("Batterie-Verlauf", batteryHistoryPath, batteryCount, battery.Exists ? battery.Length : 0, battery.Exists)
        ];
    }

    public static string Describe(IReadOnlyList<LocalDataItem> items)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        return string.Join("\n", items.Select(i => i.Exists
            ? $"{i.Name}: {(i.Entries < 0 ? "Datei beschädigt" : $"{i.Entries} Einträge")}, {(i.Bytes / 1024.0).ToString("0.#", de)} KB · {i.Path}"
            : $"{i.Name}: leer · {i.Path}"));
    }

    // ZIP with the vehicle-data readings and the battery history. Refuses to overwrite.
    public static int Export(string zipPath, string vehicleHistoryDir, string batteryHistoryPath)
    {
        if (!Path.GetExtension(zipPath).Equals(".zip", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("ZIP-Dateiendung erforderlich.");
        if (File.Exists(zipPath)) throw new IOException("Datei existiert bereits.");
        int n = 0;
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var f in ReadingFiles(vehicleHistoryDir))
        { zip.CreateEntryFromFile(f, "vehicle-data/" + Path.GetRelativePath(vehicleHistoryDir, f).Replace('\\', '/')); n++; }
        if (File.Exists(batteryHistoryPath)) { zip.CreateEntryFromFile(batteryHistoryPath, "battery-history.json"); n++; }
        return n;
    }

    public static int DeleteVehicleHistory(string vehicleHistoryDir)
    {
        int n = 0;
        foreach (var f in ReadingFiles(vehicleHistoryDir)) { File.Delete(f); n++; }
        return n;
    }

    public static bool DeleteBatteryHistory(string batteryHistoryPath)
    {
        if (!File.Exists(batteryHistoryPath)) return false;
        File.Delete(batteryHistoryPath);
        return true;
    }
}
