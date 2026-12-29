using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Only presentation preferences. Never persist diagnostic permissions, driver paths or evidence.
public sealed record UiPreferences(
    [property:JsonRequired] string Schema,
    [property:JsonRequired] string Theme,
    [property:JsonRequired] string Language,
    [property:JsonRequired] int Width,
    [property:JsonRequired] int Height,
    [property:JsonRequired] bool ShowCruise,
    [property:JsonRequired] bool ShowHardware,
    [property:JsonRequired] bool ShowHistory,
    bool ExpertMode = false,
    bool AutoSaveHistory = true)
{
    public static UiPreferences Default { get; } = new("autodiag.ui.v1", "dark", "de", 1180, 790, true, true, true);
}

public sealed record PreferenceLoad(UiPreferences Value, string Status);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(UiPreferences))]
internal partial class UiPreferencesJson : JsonSerializerContext;

public static class UiPreferenceStore
{
    public const int MaxBytes = 8192;
    public static string DefaultPath => AppPaths.Combine("ui.user.json");
    public static void Validate(UiPreferences value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Schema != "autodiag.ui.v1" || value.Theme is not ("dark" or "light" or "system") ||
            value.Language is not ("de" or "en") || value.Width is < 900 or > 2400 || value.Height is < 650 or > 1600)
            throw new InvalidDataException("Invalid UI preferences.");
    }
    public static UiPreferences Parse(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaxBytes) throw new InvalidDataException("UI preferences exceed size limit.");
        try
        {
            var value = JsonSerializer.Deserialize(json, UiPreferencesJson.Default.UiPreferences)
                ?? throw new InvalidDataException("Empty UI preferences.");
            Validate(value);
            return value;
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid UI preference JSON.", ex); }
    }
    public static PreferenceLoad Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var buffer = new byte[MaxBytes + 1];
            int count = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream:false);
            return new(Parse(buffer.AsSpan(0,count)), "loaded");
        }
        catch (FileNotFoundException) { return new(UiPreferences.Default,"default"); }
        catch (DirectoryNotFoundException) { return new(UiPreferences.Default,"default"); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException)
        { return new(UiPreferences.Default,"invalid-or-unreadable"); }
    }
    public static void Save(string path, UiPreferences value)
    {
        Validate(value);
        path = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory,".ui-"+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using (var stream = new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, UiPreferencesJson.Default.UiPreferences);
                stream.Flush(flushToDisk:true);
            }
            File.Move(temporary,path,overwrite:true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public static class FaultSearch
{
    public static IReadOnlyList<string> FilterCodes(IReadOnlyList<string> codes,string? query)
    {
        var text=query?.Trim();
        if(string.IsNullOrEmpty(text))return codes;
        return codes.Where(code=>code.Contains(text,StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public static IReadOnlyList<Fault> Filter(IReadOnlyList<Fault> faults, string? query)
    {
        var text = query?.Trim();
        if (string.IsNullOrEmpty(text)) return faults;
        return faults.Where(f => f.Address.Contains(text,StringComparison.OrdinalIgnoreCase) ||
            f.Code.Contains(text,StringComparison.OrdinalIgnoreCase) || f.Description.Contains(text,StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}
