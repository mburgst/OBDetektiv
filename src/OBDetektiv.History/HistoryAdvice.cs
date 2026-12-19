using System.Text.Json;
using OBDetektiv.Core;
namespace OBDetektiv.History;

public record HistoricalAdvice(string Schema,string EntryId,DateTimeOffset CapturedAt,bool Historical,AgentReport Report,string Limitation);

// A historical entry is analyzed independently. Never joins historical and current evidence.
public static class HistoryAdvice
{
    public static HistoricalAdvice Review(HistoryStore store,string entryId,string topic)
    {
        var entry=store.Get(entryId);
        T Read<T>() where T:class=>JsonSerializer.Deserialize<T>(entry.Payload,ReportJson.Options)??throw new InvalidDataException("Leere Sitzung.");
        AgentReport result=(entry.Item.Kind,topic) switch
        {
            ("telemetry","coolant" or "battery")=>AdaptiveDiagnosis.TelemetryReview(topic,Read<TelemetryRecording>()),
            ("cruise","cruise")=>AdaptiveDiagnosis.CruiseDemo(ReportJson.Parse(entry.Payload)),
            ("faults","faults")=>AdaptiveDiagnosis.Faults(Read<ObdFaultReport>()),
            _=>throw new InvalidDataException("Thema passt nicht zur Sitzungsart. Wartungsnotizen sind keine Messdaten.")
        };
        return new("autodiag.historical-agent.v1",entry.Item.Id,entry.Item.CapturedAt,true,result,"Historische, manuell zugeordnete Daten; keine aktuelle Messung oder Fahrzeugidentifikation. Nicht automatisch mit anderen Sitzungen vermischt. Privater Export.");
    }
}
