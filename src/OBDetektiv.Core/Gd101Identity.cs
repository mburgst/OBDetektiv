using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// A bounded, single-target transcript, never a serial port or transport configuration.
public sealed record IdExchange(string Command, string Reply, int StartMs, int ElapsedMs);
public sealed record Gd101IdCapture(string Schema, string Source, string VehicleAlias, DateTimeOffset CapturedAt,
    string Address, string Protocol, string Transport, string? RouteEvidence, string? RequestId, string? ResponseId,
    string Initial, IdExchange[] Exchanges, bool Closed);
public sealed record IdObservation(string Field, string Raw, string Value, int ReplyMs);
public sealed record Gd101IdReport(string Schema, string Source, string VehicleAlias, DateTimeOffset CapturedAt,
    string Address, string Name, string Protocol, string Transport, string? RouteEvidence,
    string? RequestId, string? ResponseId, string? Adapter, decimal? Voltage, decimal? SecondVoltage,
    string State, string Detail, IReadOnlyList<IdObservation> Observations, string[] MatchedCommands, bool? Closed)
{
    public bool Complete => State == "observed" && Observations.Count == 2 && Closed == true;
    public bool LiveAllowed => false;
    public string Limit => "Offline · Identitätskandidat. Keine bestätigte Zuordnung, Verbauliste oder Freigabe für Fehlerabfragen.";
}

public static class Gd101Identity
{
    public const string Schema = "autodiag.gd101-id.v1";
    private static readonly JsonSerializerOptions Strict = new(ReportJson.Options) {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false, RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict, MaxDepth = 8
    };

    public static Gd101IdReport Load(string path) => Parse(ReferenceScans.ReadText(path));
    public static Gd101IdReport Parse(string text) => Review(ReadCapture<Gd101IdCapture>(text));
    internal static T ReadCapture<T>(string text, bool allowUnknownTime=false) where T : class
    {
        try
        {
            using var doc = ReferenceScans.ReadDocument(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("capturedAt",out var stamp) ||
                !(allowUnknownTime && stamp.ValueKind==JsonValueKind.Null) &&
                (stamp.ValueKind != JsonValueKind.String || !HasTimeOffset(stamp.GetString())))
                throw new InvalidDataException("Aufnahmebeginn mit Zeitzone fehlt.");
            return root.DeserializeRequired<T>(Strict, "Aufnahme fehlt.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültige GD101-Identitätsaufnahme.", ex); }
    }

    internal static bool HasTimeOffset(string? time) =>
        time is { } t && (t.EndsWith('Z') || t.Length >= 6 && t[^6] is '+' or '-' && t[^3] == ':');

    private static void Validate(Gd101IdCapture c)
    {
        static bool Text(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s.Length <= max &&
            s == s.Trim() && !s.Any(char.IsControl);
        static bool Serial(string? s, int max) => s != null && s.Length < max &&
            s.All(b => b is '\r' or '\n' or >= ' ' and <= '~');
        if (c is null || c.Schema != Schema || c.Source is not ("simulation" or "manual-unverified") ||
            !Text(c.VehicleAlias,64) || c.CapturedAt == default || c.CapturedAt > DateTimeOffset.UtcNow.AddMinutes(5) ||
            c.Address is not ("19" or "03" or "16") || c.Protocol is not ("uds" or "kwp2000" or "unknown") ||
            c.Transport is not ("elm-can11" or "unknown") || (c.RouteEvidence != null && !Text(c.RouteEvidence,120)) ||
            !Serial(c.Initial,Elm327.MaxBytes) || c.Exchanges is not { Length: <= 15 })
            throw new InvalidDataException("Ungültige Aufnahme der Erstidentifikation.");
        if ((c.RequestId != null && !GraDirectRead.ValidId(c.RequestId)) ||
            (c.ResponseId != null && !GraDirectRead.ValidId(c.ResponseId)) ||
            (c.RequestId != null && c.RequestId.Equals(c.ResponseId,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Unzulässiges CAN-Paar für die Erstidentifikation.");
        int end = -1;
        foreach (var e in c.Exchanges)
        {
            if (e == null || !Text(e.Command,16) || !Serial(e.Reply,4096) ||
                e.StartMs <= end || e.StartMs > 60000 || e.ElapsedMs is < 0 or > 60000)
                throw new InvalidDataException("Ungültiger ELM-Austausch oder überlappende Zeiten.");
            end = e.StartMs + e.ElapsedMs;
        }
    }

    // Only the in-memory link below is accepted. A file can supply responses, never a live route.
    public static Gd101IdReport Review(Gd101IdCapture c)
    {
        Validate(c);
        var observations = new List<IdObservation>();
        var link = new Transcript(c);
        ElmReading? adapter = null;
        decimal? second = null;
        Gd101IdReport Result(string state,string detail) => new("autodiag.gd101-id-report.v1",
            c.Source,c.VehicleAlias,c.CapturedAt,c.Address,VehicleCatalog.Q5.Single(m => m.Address == c.Address).Name,
            c.Protocol,c.Transport,c.RouteEvidence,c.RequestId,c.ResponseId,adapter?.Identity,adapter?.Voltage,second,
            state,detail,observations.ToArray(),link.Matched.ToArray(),adapter?.Closed);

        if (c.Protocol != "uds") return Result("protocol-open","UDS nicht belegt. Kein automatischer Protokollwechsel.");
        if (c.Transport != "elm-can11" || c.RequestId == null || c.ResponseId == null ||
            ReferenceScans.NormalizeContext(c.RouteEvidence) == null)
            return Result("route-open","Diagnoseweg unvollständig. Keine Adresssuche.");
        var state = "not-tested";
        var detail = "Keine Identitätsabfrage.";
        adapter = Elm327.Run(link,"OFFLINE",true,() =>
        {
            try
            {
                foreach (var step in Setup)
                {
                    var command = ElmFaults.Command(step);
                    Require(link,command,step == ElmFaultStep.Protocol ? "6" : "OK");
                }
                Require(link,"ATSH"+c.RequestId.ToUpperInvariant(),"OK");
                Require(link,"ATCRA"+c.ResponseId.ToUpperInvariant(),"OK");
                observations.Add(ReadField(link,c.ResponseId,UdsReadOperation.PartNumber,"Teilenummer"));
                var voltage = Elm327.ReadVoltage(link.Read("ATRV",Elm327.MaxBytes));
                second = voltage.Volts;
                if (voltage.State != "within-development-limits")
                    throw new Stop(voltage.State,"Spannung vor der Softwareversion unklar oder außerhalb des Prüfbereichs.");
                observations.Add(ReadField(link,c.ResponseId,UdsReadOperation.SoftwareVersion,"Softwareversion"));
                state = "observed";
                detail = "Beide Identitätsfelder als ASCII-Vorschau erfasst. Verbau bleibt offen.";
            }
            catch (Stop stop) { state = stop.State; detail = stop.Message; }
            catch (InvalidDataException ex) { state = "invalid-frame"; detail = ex.Message; }
        });
        if (!adapter.Closed) return Result("close-failed","Schließen ungeklärt. Keine vollständige Identifikation.");
        if (link.Error is {} error) return Result(error.State,error.Message);
        if (adapter.Stop) return Result(adapter.State,adapter.Advice);
        (state, detail) = CompleteTranscript(state, detail, link.Matched.Count, c.Exchanges.Length);
        return Result(state,detail);
    }

    // A prior stop keeps its specific reason even when the capture has an unused tail.
    internal static (string State, string Detail) CompleteTranscript(string state, string detail, int matched, int recorded) =>
        state == "observed" && matched != recorded ? ("extra", "Mehrdeutiger Abschluss.") : (state, detail);

    private static readonly ElmFaultStep[] Setup = [ElmFaultStep.Defaults,ElmFaultStep.NoMemory,
        ElmFaultStep.Can11,ElmFaultStep.Protocol,ElmFaultStep.Formatting,ElmFaultStep.FlowMode,
        ElmFaultStep.Flow,ElmFaultStep.Headers];

    private static void Require(Transcript link,string command,string expected)
    {
        if (Elm327.Body(link.Read(command,Elm327.MaxBytes),command) != expected)
            throw new Stop("setup","Adapter bestätigt die Einstellung nicht eindeutig.");
    }

    internal static bool CompletePrompt(string body) => body.Length > 0 && body.IndexOf('>') == body.Length - 1;

    internal static string AdapterCommand(ElmRequest request) => request switch {
        ElmRequest.Identify => "ATI", ElmRequest.ReadVoltage => "ATRV", _ => throw new InvalidOperationException()
    };

    private static IdObservation ReadField(Transcript link,string id,UdsReadOperation operation,string field)
    {
        string command = Convert.ToHexString(UdsRead.Request(operation));
        var raw = link.Read(command,4096);
        string body = Encoding.ASCII.GetString(raw.ToArray()).Trim();
        if (!CompletePrompt(body))
            throw new Stop("invalid-prompt","Abschlusszeichen fehlt oder ist mehrdeutig.");
        var lines = body[..^1].Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length > 0 && lines[0].Equals(command,StringComparison.OrdinalIgnoreCase)) lines = lines[1..];
        if (lines is ["NO DATA"]) throw new Stop("no-response",$"{field} · Keine Antwort.");
        if (lines is ["?"]) throw new Stop("unsupported","Adapter unterstützt die Abfrage nicht.");
        byte[] payload = ElmFaults.DecodeCanPayload(lines,id);
        var reply = UdsRead.Classify(operation,payload);
        if (reply.Kind != UdsReplyKind.Positive)
            throw new Stop(reply.Kind switch {
                UdsReplyKind.Negative when reply.NegativeCode is 0x11 or 0x12 => "unsupported",
                UdsReplyKind.Negative => "negative", UdsReplyKind.Pending => "pending",
                UdsReplyKind.Unrelated => "unrelated", _ => "invalid"
            }, $"{field} · " + (reply.Kind == UdsReplyKind.Pending ? "Zwischenantwort ohne Abschluss." : reply.Detail));
        var identity = UdsEvidence.Identity(reply.Hex);
        if (UdsEvidence.ExactIdentity(identity.PrintableAscii) is not { } value)
            throw new Stop("invalid-identity",$"{field} · Kodierung der Antwort ungeklärt.");
        return new(field,reply.Hex,value,link.ReplyMs);
    }

    private sealed class Stop(string state,string message) : Exception(message)
    {
        public string State { get; } = state;
    }

    private sealed class Transcript(Gd101IdCapture capture) : IElmLink
    {
        private Queue<byte> bytes = new(Encoding.ASCII.GetBytes(capture.Initial));
        public List<string> Matched { get; } = [];
        public Stop? Error { get; private set; }
        public long Milliseconds { get; private set; }
        public int ReplyMs { get; private set; }
        public void Open() { }
        public void Close() { if (!capture.Closed) throw new IOException(); }
        public void Wait() => Milliseconds += 10;
        public int ReadAvailableByte() => bytes.TryDequeue(out var b) ? b : -1;
        public void Send(ElmRequest request) => Match(AdapterCommand(request));
        private void Match(string expected)
        {
            if (Matched.Count == capture.Exchanges.Length)
                Error = new("missing","Aufzeichnung vor dem nächsten Schritt beendet.");
            else
            {
                var e = capture.Exchanges[Matched.Count];
                if (!expected.Equals(e.Command,StringComparison.OrdinalIgnoreCase))
                    Error = new("wrong-command","Ziel, Filter oder Anfrage weicht vom festen Ablauf ab.");
                else if (e.ElapsedMs >= 4000 || e.StartMs + e.ElapsedMs > 25000)
                    Error = new("timeout","Zeitbudget überschritten.");
                else
                {
                    Matched.Add(expected);
                    ReplyMs = e.StartMs + e.ElapsedMs;
                    bytes = new(Encoding.ASCII.GetBytes(e.Reply));
                    return;
                }
            }
            throw new IOException(Error.Message);
        }
        public List<byte> Read(string command,int limit)
        {
            Match(command);
            var raw = new List<byte>();
            if (!Elm327.Receive(this,raw,limit:limit))
                throw new Stop(raw.Count == 0 ? "timeout" : "incomplete","Antwort fehlt oder ist unvollständig.");
            return raw;
        }
    }
}
