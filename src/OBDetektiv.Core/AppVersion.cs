namespace OBDetektiv.Core;
public static class AppVersion
{
    public static string Value {get;} = typeof(AppVersion).Assembly.GetName().Version?.ToString(3) ?? "unknown";
}
