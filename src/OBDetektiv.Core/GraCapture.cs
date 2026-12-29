using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// A single stationary recording. No command, transmit address or driver handle in this format.
public sealed record GraReply(string Responder, string Hex);
public sealed record GraModule(string Module, string Responder, GraReply? Part, GraReply? Software, GraReply? Version);
public sealed record GraPhase(int Milliseconds, string Outcome, GraReply? Reply);
public sealed record GraBinding(string Step, string DefinitionId, bool ActiveHigh);
public sealed record GraSequence(string Module, GraBinding[] Bindings, GraPhase[] Phases);
public sealed record GraCapture(string Schema, string Source, string? CapturedUtc, GraModule[] Modules, GraSequence[] Sequences);

public sealed record GraField(string Quality, string? Text, string? Hex);
public sealed record GraIdentity(string Module, string Responder, GraField Part, GraField Software, GraField Version,
    EcuFingerprint? Candidate, string Match);
public sealed record GraPoint(int Milliseconds, string Quality, bool? Active, string? Hex);
public sealed record GraTrack(SignalEvidence Signal, string State, GraBinding Binding, SignalDefinition? Definition, GraPoint[] Points);
public sealed record GraReview(string Schema, string Source, string? CapturedUtc, GraIdentity[] Identities,
    GraTrack[] Tracks, SignalFinding[] Findings, string BrakeComparison, string NextCheck, string Limit)
{
    public string[] BrakeDifferences { get; init; } = [];
}

public static class GraRecording
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 10, AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static GraCapture ReadCapture(string path) => Parse(OfflineEvidenceFiles.ReadJson(path,512_000));
    public static GraReview Load(string path, string? definitions = null) =>
        Review(ReadCapture(path), LoadCatalog(definitions));

    public static DefinitionCatalog? LoadCatalog(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : MeasurementDefinitions.Load(OfflineEvidenceFiles.JsonPath(path));

    public static GraReview MotorPreview(string responder, string? part, string? software, string? version, string? definitions=null)
    {
        GraReply? Reply(string? hex) => string.IsNullOrWhiteSpace(hex) ? null : new(responder,hex);
        var motor=new GraModule("01",responder,Reply(part),Reply(software),Reply(version));
        if(motor is { Part:null, Software:null, Version:null })
            throw new InvalidDataException("Mindestens eine gespeicherte Antwort erforderlich.");
        return Review(new("autodiag.gra-capture.v1","offline-unverified",null,[motor],[]),LoadCatalog(definitions));
    }

    public static GraCapture Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > 512_000) throw new InvalidDataException("Aufzeichnung zu groß.");
        if (bytes.StartsWith(System.Text.Encoding.UTF8.Preamble)) bytes = bytes[3..];
        try
        {
            return JsonSerializer.Deserialize<GraCapture>(bytes, Options) ?? throw new InvalidDataException("Leere Aufnahme.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültige Aufnahme bei " + ex.Path, ex); }
    }

    private static byte[] Payload(GraReply reply, string responder)
    {
        if (reply.Responder != responder || reply.Hex is null || reply.Hex.Length > 16000)
            throw new InvalidDataException("Antwort-ID oder Größe passt nicht zur Aufzeichnung.");
        var hex = string.Concat(reply.Hex.Where(c => !char.IsWhiteSpace(c)));
        if (hex.Length is < 2 or > 8190 || hex.Length % 2 != 0 || !hex.All(Uri.IsHexDigit))
            throw new InvalidDataException("Ungültige Antwortbytes.");
        return Convert.FromHexString(hex);
    }

    internal static string Rejection(UdsReply r) => r.Kind switch
    {
        UdsReplyKind.Pending => "pending",
        UdsReplyKind.Negative when r.NegativeCode is 0x11 or 0x12 => "unsupported",
        UdsReplyKind.Negative => $"negative-{r.NegativeCode:X2}",
        UdsReplyKind.Unrelated => "unrelated",
        _ => "invalid"
    };

    private static GraIdentity Identify(GraModule module, string protocol, DefinitionCatalog? catalog)
    {
        GraField Read(GraReply? reply, UdsReadOperation op)
        {
            if (reply is null) return new("missing", null, null);
            var result = UdsRead.Classify(op, Payload(reply, module.Responder));
            if (result.Kind != UdsReplyKind.Positive) return new(Rejection(result), null, result.Hex);
            var text = UdsEvidence.Identity(result.Hex).PrintableAscii;
            return string.IsNullOrWhiteSpace(text) || text.Length > 200
                ? new("raw-only", null, result.Hex) : new("ascii-preview", text, result.Hex);
        }
        var part = Read(module.Part, UdsReadOperation.PartNumber);
        var software = Read(module.Software, UdsReadOperation.SoftwareNumber);
        var version = Read(module.Version, UdsReadOperation.SoftwareVersion);
        EcuFingerprint? candidate = part.Text is null || version.Text is null
            ? null : new(module.Module, part.Text, version.Text, protocol);
        var match = candidate is null ? "incomplete" : catalog is null ? "no-catalog" :
            catalog.Signals.Any(s => s.Ecu == candidate) ? "exact-candidate" : "identity-mismatch";
        return new(module.Module, module.Responder, part, software, version, candidate, match);
    }

    public static GraReview Review(GraCapture capture, DefinitionCatalog? catalog = null)
    {
        if (capture.Schema != "autodiag.gra-capture.v1" || capture.Source is not ("simulation" or "offline-unverified") ||
            capture.Modules is not { Length: 1 or 2 } || capture.Sequences is not { Length: <= 16 } ||
            capture.CapturedUtc is {} utc && (!utc.EndsWith('Z') || !DateTimeOffset.TryParseExact(utc,
                ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"], System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var stamp) || stamp == DateTimeOffset.MinValue))
            throw new InvalidDataException("Schema, Quelle, UTC-Zeit oder Umfang ungültig.");
        if (catalog != null) MeasurementDefinitions.Validate(catalog);
        var protocol = capture.Source == "simulation" ? "synthetic" : "uds";
        var modules = new Dictionary<string, GraIdentity>();
        foreach (var m in capture.Modules)
        {
            if (m is null || m.Module is not ("01" or "16") || m.Responder is not { Length: 3 } ||
                !m.Responder.All(Uri.IsHexDigit) || m.Responder.ToUpperInvariant() != m.Responder ||
                Convert.ToInt32(m.Responder,16) > 0x7FF || modules.ContainsKey(m.Module) ||
                modules.Values.Any(x => x.Responder == m.Responder))
                throw new InvalidDataException("Eindeutige Module mit verschiedenen 11-Bit-Antwort-IDs erforderlich.");
            modules.Add(m.Module, Identify(m, protocol, catalog));
        }

        var rows = new List<GraTrack>();
        string brake = "not-paired";
        string[] differences = [];
        foreach (var seq in capture.Sequences)
        {
            if (seq is null || seq.Module is null || !modules.TryGetValue(seq.Module, out var module) ||
                seq.Bindings is not { Length: 1 or 2 } || seq.Phases is not { Length: 3 } ||
                seq.Bindings.Any(b => b is null || !DigitalSignals.Steps.Contains(b.Step) || b.Step == "clutch" ||
                    DigitalSignals.Pedal(b.Step) && seq.Module != "01" || string.IsNullOrWhiteSpace(b.DefinitionId) ||
                    b.DefinitionId.Length > 80 || b.DefinitionId.Any(char.IsControl)) ||
                seq.Bindings.Length == 2 && !seq.Bindings.Select(b => b.Step).ToHashSet().SetEquals(["brake-light","brake-pedal"]))
                throw new InvalidDataException("Ungültige Signalzuordnung für die Automatik-Prüfung.");
            int prior = -1;
            foreach (var phase in seq.Phases)
            {
                if (phase is null || phase.Milliseconds <= prior || phase.Milliseconds > DigitalSignals.MaxMilliseconds ||
                    phase.Outcome is not ("reply" or "missing" or "timeout" or "unsupported") ||
                    (phase.Outcome == "reply") != (phase.Reply != null))
                    throw new InvalidDataException("Ungültige Phase oder Reihenfolge.");
                prior = phase.Milliseconds;
            }
            SignalDefinition? firstDefinition = null;
            foreach (var binding in seq.Bindings)
            {
                if (rows.Any(r => r.Signal.Channel == seq.Module && r.Signal.Step == binding.Step))
                    throw new InvalidDataException("Doppelter Prüfschritt.");
                var def = catalog?.Signals.SingleOrDefault(s => s.Id == binding.DefinitionId);
                if (def != null && def.Bit == null) throw new InvalidDataException("Bitdefinition erforderlich.");
                if (def != null && def.Ecu == module.Candidate)
                {
                    if (protocol == "uds" && Prefix(def) is "62F187" or "62F188" or "62F189")
                        throw new InvalidDataException("Identitätsfelder sind keine Schaltsignale.");
                    if (firstDefinition != null && (Prefix(firstDefinition) != Prefix(def) || firstDefinition.PayloadBytes != def.PayloadBytes))
                        throw new InvalidDataException("Getrennte Antworten erfordern getrennte Bremssequenzen.");
                    firstDefinition = def;
                    foreach (var priorRow in rows)
                    {
                        if (priorRow.Definition?.Ecu != def.Ecu) continue;
                        bool sameControl = (priorRow.Signal.Step is "on" or "off") && (binding.Step is "on" or "off");
                        if (SameBit(priorRow.Definition!, def) && (!sameControl || priorRow.Binding.ActiveHigh != binding.ActiveHigh))
                            throw new InvalidDataException("Dasselbe Bit kann keine unabhängigen Signale belegen.");
                    }
                }
                GraPoint Decode(GraPhase phase)
                {
                    if (phase.Reply is null) return new(phase.Milliseconds, phase.Outcome, null, null);
                    var bytes = Payload(phase.Reply, module.Responder);
                    GraPoint Unknown(string quality) => new(phase.Milliseconds, quality, null, Convert.ToHexString(bytes));
                    if (bytes[0] == 0x7F && protocol == "uds")
                        return Unknown(Rejection(UdsRead.Classify(UdsReadOperation.PartNumber, bytes)));
                    if (module.Candidate is null) return Unknown("identity-incomplete");
                    if (def == null) return Unknown("definition-missing");
                    var decoded = MeasurementDefinitions.DecodeValidated(def, module.Candidate, bytes);
                    return new(phase.Milliseconds, decoded.Quality, decoded.Value is null ? null :
                        (decoded.Value == 1) == binding.ActiveHigh, decoded.RawHex);
                }
                var points = seq.Phases.Select(Decode).ToArray();
                var evidence = new SignalEvidence(binding.Step, seq.Module, points[0].Active, points[1].Active, points[2].Active);
                rows.Add(new(evidence, SignalMatrix.State(evidence), binding, def, points));
            }
            if (seq.Bindings.Length == 2)
            {
                var a = rows[^2].Points;
                var b = rows[^1].Points;
                differences = DigitalSignals.Phases.Where((_, i) =>
                    a[i].Active is bool left && b[i].Active is bool right && left != right).ToArray();
                brake = rows[^1].State == "missing" || rows[^2].State == "missing" ? "incomplete" :
                    differences.Length == 0 ? "agree" : "disagree";
            }
        }
        var matrix = SignalMatrix.Analyze(SignalMatrix.Serialize(rows.Select(r => r.Signal)));
        var findings = matrix.Findings.Where(f => rows.Count(r => r.Signal.Step == f.Step) == (DigitalSignals.Pedal(f.Step) ? 1 : 2)).ToArray();
        return new("autodiag.gra-review.v1", capture.Source, capture.CapturedUtc, modules.Values.ToArray(),
            rows.ToArray(), findings, brake, Next(modules.GetValueOrDefault("01"), rows, brake, differences),
            "Nur offline. ASCII-Vorschau und Zuordnung ungeprüft. Keine bestätigte Route, Synchronität der Module, GRA-Freigabe oder Bauteildiagnose.")
            { BrakeDifferences = differences };
    }

    private static string Prefix(SignalDefinition d) => string.Concat(d.ResponsePrefixHex.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    internal static bool SameBit(SignalDefinition a, SignalDefinition b)
    {
        static (int Index, int Bit) Position(SignalDefinition d)
        {
            int bit = d.Bit ?? throw new InvalidDataException("Bitdefinition erforderlich.");
            int index = d.ByteOrder == "little" ? bit / 8 : d.Width - 1 - bit / 8;
            return (d.Offset + index, bit % 8);
        }
        return Position(a) == Position(b) && Prefix(a) == Prefix(b);
    }

    private static string Next(GraIdentity? engine, List<GraTrack> rows, string brake, string[] differences)
    {
        if (engine?.Candidate is null)
        {
            string missing=engine?.Part.Text != null ? "Softwareversion F189" :
                engine?.Version.Text != null ? "Teilenummer F187" : "Teilenummer F187 und Softwareversion F189";
            return $"Motor 01 · Noch offen für den Profilabgleich — {missing}.";
        }
        if (engine.Match != "exact-candidate") return "Motor 01 · Exakt passenden Katalog und Herkunft der Signalzuordnung prüfen.";
        if (rows.Count==0) return "Profil passt formal. Herkunft, Signalbelegung und Polarität vor der Auswertung prüfen. Keine Live-Freigabe.";
        if (differences.Length > 0)
        {
            var phases = string.Join(", ", differences.Select(p => p switch
                { "before" => "vorher", "during" => "während der Betätigung", _ => "danach" }));
            return $"Bremslicht und Bremspedal weichen ab ({phases}). Polarität und Zuordnung prüfen." +
                (brake == "incomplete" ? " Fehlende Bremsphasen bleiben offen." : "");
        }
        string? State(string step, string module) => rows.Find(r => r.Signal.Step == step && r.Signal.Channel == module)?.State;
        foreach (var step in new[]{"brake-light","brake-pedal","on","set","resume","cancel","off","plus","minus"})
        {
            var state = State(step, "01");
            var column = State(step, "16");
            if (state == "expected" && column is "unchanged" or "unexpected")
                return $"{step.ToUpperInvariant()} · Motorwert reagiert wie erwartet, Lenksäule 16 " +
                    (column == "unchanged" ? "bleibt unverändert." : "zeigt einen abweichenden Verlauf.") +
                    " Signalzuordnung und Bedienphasen beider Aufnahmen prüfen.";
            if (state == "unchanged" && column == "expected")
                return $"{step.ToUpperInvariant()} · Lenksäule reagiert, Motorwert unverändert. Zuordnung, Signalweg und Freigabe prüfen.";
            if (state is "unchanged" or "unexpected") return $"Motor 01 · Verlauf für {step} auffällig. Bedienfolge und Polarität prüfen.";
        }
        if (brake != "agree") return "Beide Bremskanäle aus denselben drei Antworten für einen direkten Vergleich ergänzen.";
        if (new[]{"on","set","resume","cancel","off"}.Any(s => State(s,"01") != "expected") || rows.Any(r => r.State == "missing"))
            return "Fehlende Hebelphasen, Definitionen und Antwortqualität prüfen. Unbekannt bleibt offen.";
        return "GRA-Freigabe und Sperrgrund separat prüfen. Bei sporadischem Ausfall zwei getrennte Fahrzyklen vergleichen.";
    }
}
