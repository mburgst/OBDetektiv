namespace OBDetektiv.Core;
public static class AppVersion
{
    public static string Value { get; } = Display(typeof(AppVersion).Assembly.GetName().Version);

    internal static string Display(Version? version) =>
        version is { Build: >= 0 } ? version.ToString(3) : "unknown";
}
