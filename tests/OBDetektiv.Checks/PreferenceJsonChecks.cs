using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using OBDetektiv.Core;

internal static class PreferenceJsonChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var context = UiPreferencesJson.Default;
        var value = UiPreferences.Default with { Theme = "light", Language = "en", ExpertMode = true, AutoSaveHistory = false };
        check(ReferenceEquals(context.Boolean, context.Boolean) && ReferenceEquals(context.Int32, context.Int32) &&
            ReferenceEquals(context.String, context.String) && ReferenceEquals(context.UiPreferences, context.UiPreferences),
            "Generated preference metadata is reused within one context");
        check(JsonSerializer.Deserialize("true", context.Boolean) &&
            JsonSerializer.Deserialize("1180", context.Int32) == value.Width &&
            JsonSerializer.Deserialize("\"light\"", context.String) == value.Theme,
            "Generated boolean, integer and text contracts accept the stored field values");
        check(context.GetTypeInfo(typeof(PreferenceLoad)) is null,
            "Unregistered settings types do not acquire a reflection contract");

        byte[] Write(UiPreferences? preferences)
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
                context.UiPreferences.SerializeHandler!(writer, preferences!);
            return stream.ToArray();
        }

        var bytes = Write(value);
        check(UiPreferenceStore.Parse(bytes) == value, "Generated fast writer round-trips the strict preferences model");
        using var doc = JsonDocument.Parse(bytes);
        check(doc.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).SequenceEqual(new[]
            { "autoSaveHistory", "expertMode", "height", "language", "schema", "showCruise", "showHardware", "showHistory", "theme", "width" }),
            "The fast writer persists presentation settings only");
        var empty = Write(null);
        check(Encoding.UTF8.GetString(empty) == "null", "Null settings are written as a JSON null");
        try { UiPreferenceStore.Parse(empty); check(false, "Accepted null preferences"); }
        catch (InvalidDataException) { check(true, "Null settings cannot become a valid preference file"); }

        // Exercise only isolated contexts. No converter is registered on the application's shared options.
        var options = new JsonSerializerOptions();
        options.Converters.Add(JsonMetadataServices.BooleanConverter);
        options.Converters.Add(JsonMetadataServices.Int32Converter);
        options.Converters.Add(JsonMetadataServices.StringConverter);
        var declined = new PreferenceFactory(null, acceptsPreferences: false);
        var selected = new PreferenceFactory(new SyntheticPreferences());
        var shadowed = new PreferenceFactory(null);
        options.Converters.Add(declined);
        options.Converters.Add(selected);
        options.Converters.Add(shadowed);
        var custom = new UiPreferencesJson(options);
        check(JsonSerializer.Serialize(true, custom.Boolean) == "true" &&
            JsonSerializer.Serialize(900, custom.Int32) == "900" &&
            JsonSerializer.Serialize("en", custom.String) == "\"en\"",
            "A converter for another field type is skipped");
        check(JsonSerializer.Serialize(value, custom.UiPreferences) == "\"isolated\"" &&
            JsonSerializer.Deserialize("\"isolated\"", custom.UiPreferences) == UiPreferences.Default,
            "An isolated preferences factory handles both reads and writes");
        check(declined.Creations == 0 && selected.Creations == 1 && shadowed.Creations == 0,
            "Only the first matching factory is expanded and its contract is reused");
        try { UiPreferenceStore.Parse("\"isolated\""u8); check(false, "Accepted a foreign settings format"); }
        catch (InvalidDataException) { check(true, "A custom converter cannot change the application wire format"); }
        check(UiPreferenceStore.Parse(bytes) == value && UiPreferencesJson.Default.Options.Converters.Count == 0,
            "Alternate converters cannot leak into the normal preference store");
        foreach (var factory in new[] { new PreferenceFactory(null), new PreferenceFactory(new PreferenceFactory(null)) })
        {
            var invalid = new UiPreferencesJson(new JsonSerializerOptions { Converters = { factory } });
            try { _ = invalid.UiPreferences; check(false, "Accepted a broken preferences factory"); }
            catch (InvalidOperationException) { check(true, "A factory must return a concrete non-null converter"); }
        }
    }

    private sealed class PreferenceFactory(JsonConverter? result, bool acceptsPreferences = true) : JsonConverterFactory
    {
        public int Creations { get; private set; }
        public override bool CanConvert(Type type) => acceptsPreferences && type == typeof(UiPreferences);
        public override JsonConverter? CreateConverter(Type type, JsonSerializerOptions options)
        {
            Creations++;
            return result;
        }
    }

    private sealed class SyntheticPreferences : JsonConverter<UiPreferences>
    {
        public override UiPreferences Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            reader.GetString() == "isolated" ? UiPreferences.Default : throw new JsonException();

        public override void Write(Utf8JsonWriter writer, UiPreferences value, JsonSerializerOptions options) =>
            writer.WriteStringValue("isolated");
    }
}
