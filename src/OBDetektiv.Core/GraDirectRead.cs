using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Normalized, single-module CAN recording. Never passed to a native driver or serial link.
public sealed record GraCanReply(int ElapsedMs, string[] Frames);
public sealed record GraCanExchange(int StartMs, decimal? Voltage, string RequestFrame, GraCanReply[] Replies);
public sealed record GraDirectCapture(string Schema, ReferenceScanCapture Reference, string Address,
    string Scope, string RequestId, string ResponseId, GraCanExchange[] Exchanges);
public sealed record GraReadStep(string Field, string? Request, int StartMs, decimal? Voltage, string Outcome,
    string? Value, int? ResponseMs);
public sealed record GraDirectReport(string Schema, ReferenceScanCapture Reference, string Address, string Scope,
    string RequestId, string ResponseId, string Outcome, string Detail, IReadOnlyList<GraReadStep> Steps,
    int UnusedExchanges, GraModuleResult? Faults)
{
    public bool LiveAllowed => false;
    public string Limit => "Offline · CAN-Zuordnung und ASCII-Darstellung ungeprüft. Keine Freigabe für den GD101.";
}

public static class GraDirectRead
{
    public const string Schema = "autodiag.gra-direct.v1";
    private static readonly JsonSerializerOptions Strict = new(ReportJson.Options) {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false, RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict, MaxDepth = 12
    };
    private static readonly UdsReadOperation[] Sequence =
        [UdsReadOperation.PartNumber, UdsReadOperation.SoftwareVersion, UdsReadOperation.FaultStatus];

    public static GraDirectReport Load(string path) => Parse(ReferenceScans.ReadText(path));

    public static GraDirectReport Parse(string text)
    {
        try
        {
            using var doc = ReferenceScans.ReadDocument(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("reference", out var reference))
                throw new InvalidDataException("Referenz der Direktabfrage fehlt.");
            var scan = ReferenceScans.Parse(reference.GetRawText());
            var input = root.DeserializeRequired<GraDirectCapture>(Strict, "Aufnahme fehlt.");
            return Replay(input with { Reference = scan });
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültige Aufnahme der Direktabfrage.", ex); }
    }

    internal static bool ValidId(string? id) => id is { Length: 3 } && id.All(Uri.IsHexDigit)
        && Convert.ToInt32(id, 16) is > 0 and <= 0x7FF and not (>= 0x7DF and <= 0x7EF);

    private static void Validate(GraDirectCapture c)
    {
        if (c is null || c.Schema != Schema || c.Address is not ("03" or "16") ||
            c.Scope is not ("identity" or "faults") || !ValidId(c.RequestId) || !ValidId(c.ResponseId) ||
            c.RequestId.Equals(c.ResponseId, StringComparison.OrdinalIgnoreCase) ||
            c.Exchanges is null || c.Exchanges.Length > (c.Scope == "identity" ? 2 : 3))
            throw new InvalidDataException("Modul, Umfang oder CAN-Paar ungültig. Keine Standard-OBD-Route zulässig.");
        ReferenceScans.Validate(c.Reference);
        int last = -1;
        foreach (var e in c.Exchanges)
        {
            if (e is null || e.StartMs <= last || e.StartMs > 25000 || e.RequestFrame is not { Length: >= 1 and <= 40 }
                || e.Replies is null || e.Replies.Length > 10)
                throw new InvalidDataException("Ungültige oder überlappende Aufzeichnung.");
            last = e.StartMs;
            foreach (var r in e.Replies)
            {
                if (r is null || r.ElapsedMs is < 0 or > 60000 || e.StartMs + r.ElapsedMs < last ||
                    r.Frames is not { Length: >= 1 and <= 74 } || r.Frames.Any(f => f is not { Length: >= 1 and <= 40 }))
                    throw new InvalidDataException("Ungültiger Antwortzeitpunkt oder CAN-Rahmenumfang.");
                last = e.StartMs + r.ElapsedMs;
            }
        }
    }

    // Only the predefined UDS operations can advance the state machine. Imported request
    // frames must match the generated request. They are never used as commands.
    public static GraDirectReport Replay(GraDirectCapture c) => Execute(c, null);

    internal static bool GatewayReady(ReferencePlanItem item) =>
        item.State == "reference-response" && item.Identity?.State == "reported-complete";

    internal static ReferenceIdentity? UdsIdentity(ReferencePlanItem item) =>
        item.Identity?.Protocol == "uds" ? item.Identity : null;

    internal static GraDirectReport Execute(GraDirectCapture c, GraDirectLab.VirtualModule? simulated)
    {
        Validate(c);
        var plan = ReferenceScanPlan.Build(c.Reference, "cruise");
        var target = plan.Items.Single(i => i.Address == c.Address);
        var gateway = plan.Items.Single(i => i.Address == "19");
        var steps = new List<GraReadStep>();
        GraDirectReport Finish(string outcome, string detail, GraModuleResult? faults = null) =>
            new("autodiag.gra-direct-report.v1", c.Reference, c.Address, c.Scope, c.RequestId, c.ResponseId,
                outcome, detail, steps.ToArray(), c.Exchanges.Length - steps.Count, faults);
        if (!GatewayReady(gateway) ||
            c.Reference.Modules.Single(m => m.Address == "19").Installation != "reported-present")
            return Finish("gateway-open", "Identität und Verbauangabe des Gateways 19 zuerst klären.");
        if (target.State != "reference-response" ||
            c.Reference.Modules.Single(m => m.Address == c.Address).Installation != "reported-present")
            return Finish("target-open", "Verbau und Antwort des ausgewählten Moduls sind nicht eindeutig dokumentiert.");
        if (UdsIdentity(target) is not { } identity)
            return Finish("protocol-open", "UDS ist für dieses Modul nicht dokumentiert. Kein Wechsel auf ein anderes Protokoll.");

        // Identity captures end after the fixed pair, before any fault-status step.
        var operations = c.Scope == "identity" ? Sequence.AsSpan(0, 2) : Sequence.AsSpan();
        foreach (var op in operations)
        {
            if (op == UdsReadOperation.FaultStatus && identity.State != "reported-complete")
                return Finish("reference-incomplete", "Teilenummer oder Softwareversion zum Abgleich fehlt. Fehlerspeicher offen.");
            if (steps.Count == c.Exchanges.Length)
                return Finish("missing-step", $"Aufzeichnung endet vor {Label(op)}. Fehlerspeicher offen.");
            var e = c.Exchanges[steps.Count];
            string? matchedRequest = null;
            void Record(string outcome, string? value = null, int? responseMs = null) =>
                steps.Add(new(Label(op), matchedRequest, e.StartMs, e.Voltage, outcome, value, responseMs));
            GraDirectReport Stop(string state, string detail, string? value = null, int? at = null)
            {
                Record(state, value, at);
                return Finish(state, $"{Label(op)} · {detail}");
            }
            if (e.Voltage is null || GraFollowUp.OutsideSupplyRange(e.Voltage))
                return Stop("supply-stop", "Spannung fehlt oder liegt außerhalb des Prüfbereichs.");
            TimedReply[] replies;
            try
            {
                var request = UdsRead.Request(op);
                if (simulated != null) e = simulated.Exchange(c.RequestId, op, e);
                if (!ElmFaults.DecodeCanPayload([e.RequestFrame], c.RequestId).SequenceEqual(request))
                    return Stop("wrong-request", "Aufgezeichnete Anfrage weicht vom festen Ablauf ab.");
                matchedRequest = Convert.ToHexString(request);
                replies = e.Replies.Select(r => new TimedReply(r.ElapsedMs,
                    Convert.ToHexString(ElmFaults.DecodeCanPayload(r.Frames, c.ResponseId)))).ToArray();
            }
            catch (InvalidDataException ex) { return Stop("invalid-frame", ex.Message); }
            if (replies.Any(r => r.ElapsedMs > 4000 || e.StartMs + r.ElapsedMs > 25000))
                return Stop("timeout", "Zeitbudget überschritten.");
            int? at = replies.LastOrDefault()?.ElapsedMs;
            if (op == UdsReadOperation.FaultStatus)
            {
                var result = GraModuleFaults.Evaluate(target, new(c.Address, "uds-1902ff", Replies: replies), c.Reference.Source);
                Record(result.Outcome, responseMs: at);
                return Finish(result.Outcome, result.Detail, result);
            }

            var trace = OfflineUdsTrace.Evaluate(op, new ScriptedReadTransport(replies));
            if (trace.Outcome == "pending-limit") return Stop("pending-limit", "Zu viele Zwischenantworten.");
            if (trace.Events.Count != replies.Length || trace.Events.Any(item => item.Reply.Kind == UdsReplyKind.Unrelated))
                return Stop("ambiguous", "Falsches Identitätsfeld oder zusätzliche Antwort.");
            if (trace.Outcome == "no-final-response")
                return replies.Length == 0 ? Stop("no-response", "Keine Antwort.") : Stop("pending", "Abschluss fehlt.");
            if (OfflineUdsTrace.Negative(trace) is { } rejected)
                return Stop(rejected.NegativeCode is 0x11 or 0x12 ? "unsupported" : "negative",
                    $"NRC {rejected.NegativeCode:X2} · {rejected.Detail}", at: at);
            if (OfflineUdsTrace.IdentityText(trace) is not { } actual)
                return Stop("invalid-identity", "Kein eindeutiger druckbarer Identitätswert.");
            var expected = op == UdsReadOperation.PartNumber ? identity.PartNumber : identity.SoftwareVersion;
            if (expected is not null && actual != expected)
                return Stop("identity-mismatch", $"Abweichung von der Referenz {expected}. Fehlerspeicher offen.", actual, at);
            Record(expected == null ? "observed" : "match", actual, at);
        }
        return Finish("identity-only", "Identifikation abgeschlossen. Nur die beiden Identitätsfelder wurden ausgewertet.");
    }

    internal static string Label(UdsReadOperation op) => op switch {
        UdsReadOperation.PartNumber => "Teilenummer",
        UdsReadOperation.SoftwareVersion => "Softwareversion",
        UdsReadOperation.FaultStatus => "Fehlerspeicher",
        _ => throw new ArgumentOutOfRangeException(nameof(op))
    };
}
