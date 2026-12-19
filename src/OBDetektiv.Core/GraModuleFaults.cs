using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// One reference capture, one logical assignment per module. No physical addresses or transport.
public record GraFaultObservation(string Address, string Kind, IReadOnlyList<string>? Codes = null,
    IReadOnlyList<TimedReply>? Replies = null);
public record GraFaultCapture(string Schema, ReferenceScanCapture Reference, IReadOnlyList<GraFaultObservation> Faults);
public record GraModuleResult(ReferencePlanItem Module, string Outcome, string Detail, IReadOnlyList<string>? Codes,
    UdsDtcEvidence? Uds, string NextCheck);
public record GraModuleReport(string Schema, ReferenceScanCapture Reference, ReferencePlanItem Gateway,
    IReadOnlyList<GraModuleResult> Modules, string NextCheck, string Limit)
{
    public bool LiveAllowed => false;
}

public static class GraModuleFaults
{
    private const string Schema = "autodiag.gra-module-faults.v1";
    private static readonly JsonSerializerOptions Strict = new(ReportJson.Options) {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false, RespectRequiredConstructorParameters = true, MaxDepth = 12
    };

    public static GraModuleReport Load(string path) => Parse(ReferenceScans.ReadText(path));

    public static GraModuleReport Parse(string text)
    {
        try
        {
            using var doc = ReferenceScans.ReadDocument(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out var schema)
                || schema.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Schema der Aufnahme fehlt.");
            if (schema.GetString() == "autodiag.reference-scan.v1")
                return Review(new(Schema, ReferenceScans.Parse(text), []));
            if (schema.GetString() != Schema || !root.TryGetProperty("reference", out var reference))
                throw new InvalidDataException("Referenzscan oder GRA-Modulbefund erwartet.");
            // Reuse the original timestamp, source and identity rules, including an explicit offset.
            var capture = ReferenceScans.Parse(reference.GetRawText());
            var input = root.Deserialize<GraFaultCapture>(Strict) ?? throw new InvalidDataException("Aufnahme fehlt.");
            return Review(input with { Reference = capture });
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültiges JSON für GRA-Modulbefunde.", ex); }
    }

    public static GraModuleReport Review(GraFaultCapture input)
    {
        if (input is null || input.Schema != Schema || input.Faults is null || input.Faults.Count > 2)
            throw new InvalidDataException("Pro Aufnahme höchstens ein Befund je Modul 03 und 16.");
        var plan = ReferenceScanPlan.Build(input.Reference, "cruise");
        ReferencePlanItem Item(string id) => plan.Items.Single(i => i.Address == id);
        var observations = new Dictionary<string, GraFaultObservation>();
        foreach (var f in input.Faults)
        {
            if (f is null || f.Address is not ("03" or "16") || !observations.TryAdd(f.Address, f))
                throw new InvalidDataException("Unzulässige oder doppelte Modulzuordnung.");
        }
        var rows = new[] { "03", "16" }.Select(id =>
            Evaluate(Item(id), observations.GetValueOrDefault(id), input.Reference.Source)).ToArray();
        var gateway = Item("19");
        string next = rows.All(r => r.Codes is not null)
            ? "Beide Listen liegen vor. Brems- und Hebelsignale mit der Wahrnehmung im Motorsteuergerät im selben Zündzyklus abgleichen."
            : "Befund offen für " + string.Join(" und ", rows.Where(r => r.Codes is null).Select(r => r.Module.Address))
              + ". Zuerst den jeweiligen Hinweis prüfen.";
        return new("autodiag.gra-module-report.v1", input.Reference, gateway, rows, next,
            "Offline · Zuordnung ungeprüft. Kein Nachweis einer Route, eines Bauteildefekts oder einer fehlerfreien GRA.");
    }

    internal static GraModuleResult Evaluate(ReferencePlanItem module, GraFaultObservation? observation, string source)
    {
        string focus = module.Address == "03"
            ? "Bremspedalstatus und GRA-Sperrgrund mit dem Motorsteuergerät abgleichen."
            : "Hauptschalter, SET und RES mit dem Eingang im Motorsteuergerät abgleichen.";
        const string verify = "Originalantwort, Modulzuordnung und Umfang der Abfrage prüfen.";
        GraModuleResult Open(string state, string detail, string? next = null) =>
            new(module, state, detail, null, null, next ?? verify);
        if (observation is null)
        {
            if (module.State == "contradiction") return Open("contradiction", module.Reason, module.NextCheck);
            return Open("not-tested", "Kein Fehlerspeicherbefund.",
                module.Identity?.State == "reported-complete" ? "Getrennten Fehlerspeicherbefund dokumentieren." : module.NextCheck);
        }
        if (module.State == "contradiction" || module.State == "reported-absent")
            throw new InvalidDataException($"Verbau und Befund für {module.Address} widersprechen sich.");
        if ((observation.Kind != "uds-1902ff" && observation.Replies is not null) ||
            (observation.Kind != "reported-codes" && observation.Codes is not null))
            throw new InvalidDataException("Antwortdaten passen nicht zum Befundtyp.");
        if (module.State is "unknown" or "reported-present-unchecked")
            throw new InvalidDataException($"Referenzbeobachtung für {module.Address} fehlt.");
        if (observation.Kind == "timeout") return Open("timeout", "Zeitlimit erreicht. Liste unbekannt.");
        if (observation.Kind == "no-response") return Open("no-response", "Keine Antwort. Liste unbekannt.");
        if (module.State != "reference-response" &&
            !(module.State == "reference-negative" && observation.Kind is "negative" or "unsupported"))
            throw new InvalidDataException($"Antwort für {module.Address} ohne passende Referenz.");
        switch (observation.Kind)
        {
            case "negative": return Open("negative", "Abfrage abgelehnt.");
            case "unsupported": return Open("unsupported", "Abfrage laut Referenz nicht unterstützt.");
            case "reported-empty": return new(module, "reported-empty", "Explizit leere Liste laut Referenz.", [], null, focus);
            case "reported-codes":
                var codes = observation.Codes;
                if (codes is not { Count: >= 1 and <= 128 } || codes.Any(c => string.IsNullOrEmpty(c) ||
                    c.Length > 24 || !c.Any(char.IsAsciiDigit) || c.Any(x => !char.IsAsciiLetterOrDigit(x) && x != '-'))
                    || codes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != codes.Count)
                    throw new InvalidDataException("Einzelne, eindeutige Rohcodes ohne Beschreibung erwartet.");
                return new(module, "reported-codes", "Codes laut Referenz, Bedeutung ungeprüft.", codes.ToArray(), null, focus);
            case "uds-1902ff": break;
            default: throw new InvalidDataException("Unbekannter Befundtyp.");
        }

        if (module.Identity?.Protocol != "uds" || observation.Replies is not { } replies)
            throw new InvalidDataException("UDS-Auswertung nur mit passender Protokollangabe und Antwortverlauf.");
        var trace = OfflineUdsTrace.Evaluate(UdsReadOperation.FaultStatus, new ScriptedReadTransport(replies));
        if (trace.Outcome == "deadline-exceeded") return Open("timeout", "Zeitlimit des Offline-Tests überschritten.");
        if (trace.Outcome == "pending-limit") return Open("pending-limit", "Zu viele Zwischenantworten.");
        if (trace.Events.Count != replies.Count || trace.Events.Any(e => e.Reply.Kind == UdsReplyKind.Unrelated))
            return Open("ambiguous", "Fremde oder zusätzliche Antwort. Zuordnung unklar.");
        if (trace.Outcome == "no-final-response") return replies.Count == 0
            ? Open("no-response", "Keine Antwort.") : Open("pending", "Nur Zwischenantwort, Abschluss fehlt.");
        if (trace.Final?.Reply is { Kind: UdsReplyKind.Negative } rejected)
            return Open(rejected.NegativeCode is 0x11 or 0x12 ? "unsupported" : "negative",
                $"NRC {rejected.NegativeCode:X2} · {rejected.Detail}");
        if (trace.Outcome != "positive" || trace.Final?.Faults is not { } evidence)
            return Open("invalid", "Antwort unvollständig oder ungültig.");
        if (evidence.StatusAvailabilityMask == "00" ||
            evidence.Records.Any(d => d.UnsupportedSetBits != "00" || d.SupportedSetFlags.Count == 0))
            return Open("inconclusive-mask", "Statusmaske fehlt oder passt nicht zum Datensatz.");
        var raw = evidence.Records.Select(d => d.RawCode).ToArray();
        return new(module, raw.Length == 0 ? "positive-empty" : "positive",
            raw.Length == 0 ? "Leere Antwort für die unterstützten Statusbits." : "UDS-Rohcodes mit Status.",
            raw, evidence with { Source = source, Limit = "Maske FF laut Eingabe. DTC-Format und Modulzuordnung ungeprüft." }, focus);
    }

    public static GraFaultCapture Demo() => new(Schema, ReferenceScans.Demo(false) with {
        Modules = [new("19","responded","reported-present","DEMO-G","0001","uds"),
                   new("03","responded","reported-present","DEMO-A","0002","uds"),
                   new("16","responded","reported-present","DEMO-L","0003","kwp2000")]
    }, [new("03", "uds-1902ff", Replies: [new(10, "7F1978"), new(150, "59020F12345608")]),
        new("16", "reported-empty")]);
}
