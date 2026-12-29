using System.Text.Json;
using System.Text.Json.Serialization;
using OBDetektiv.Core;
using OBDetektiv.History;

internal static class OfflineImportContractChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var strict = new JsonSerializerOptions(ReportJson.Options) {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            PropertyNameCaseInsensitive = false
        };
        using var document = JsonDocument.Parse("""
            [null, {"header":"X","metric":"rpm","unit":"1/min"},
             {"header":"X","metric":"rpm","unit":"1/min","unexpected":true},
             {"Header":"X","metric":"rpm","unit":"1/min"}, {"header":"X"}]
            """);
        var root = document.RootElement;
        try { root[0].DeserializeRequired<CsvColumn>(strict, "empty column"); check(false, "accepted JSON null"); }
        catch (InvalidDataException ex) { check(ex.Message == "empty column", "null keeps the format-specific error"); }
        var column = root[1].DeserializeRequired<CsvColumn>(strict, "empty column");
        check(column == new CsvColumn("X", "rpm", "1/min"), "required JSON fields are preserved");
        for (int i = 2; i < root.GetArrayLength(); i++)
        {
            try { root[i].DeserializeRequired<CsvColumn>(strict, "empty column"); check(false, "accepted wrong keys"); }
            catch (JsonException) { check(true, "respect unmapped, case-sensitive and mandatory keys " + i); }
        }
        check(AppVersion.Display(null) == "unknown" && AppVersion.Display(new Version(1,2)) == "unknown" &&
            AppVersion.Display(new Version(1,2,3,4)) == "1.2.3", "incomplete version metadata has no implied build number");
        try { HistorySchema.ReadResource("missing.sql"); check(false, "accepted absent schema"); }
        catch (InvalidOperationException ex) { check(ex.Message.Contains("Datenbankschema"), "refuse missing schema before execution"); }

        var mapping = new CsvMapping("autodiag.csv-mapping.v1", ";", ".", "t", "elapsed-seconds",
            DateTimeOffset.UnixEpoch, [column]);
        ExternalMeasurements.Validate(mapping);
        foreach (var missing in new DateTimeOffset?[] { null, DateTimeOffset.MinValue })
        {
            try { ExternalMeasurements.Validate(mapping with { Start = missing }); check(false, "accepted missing start"); }
            catch (InvalidDataException) { check(true, "elapsed seconds need a known start time"); }
        }
    }
}
