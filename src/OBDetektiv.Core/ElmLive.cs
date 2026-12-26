using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Live values over ELM327 (SAE J1979 service 01) from the engine responder 7E8.
// The worker records raw wire evidence only; the supervisor decodes it again (same rule as for DTCs).
public interface IElmLiveLink : IElmFaultLink
{
    // Only "01" + one of ElmLive.AllowedPids. No free text.
    void SendPid(byte pid);
}

public sealed record ElmLivePlan(int Samples, int IntervalSeconds, bool Extended = false)
{
    public const int MaxSamples = 300;
    public const int MaxIntervalSeconds = 10;
    // The extended set needs about twice the requests per sample, so it needs at least 2 s between samples.
    public bool Valid => Samples is >= 1 and <= MaxSamples && IntervalSeconds is >= 1 and <= MaxIntervalSeconds && (!Extended || IntervalSeconds >= 2);
    public TimeSpan Duration => TimeSpan.FromSeconds((Samples - 1) * IntervalSeconds);
}

public sealed record ElmLiveTrace(ElmReading Adapter, ElmLivePlan Plan, ElmExchange[] Setup, ElmExchange[] Bitmaps, ElmExchange[][] Samples);

public sealed record ElmLiveResult(ElmLiveTrace Trace, string State, string Message, decimal? SecondVoltage,
    string[] Supported, string[] Unsupported, TelemetryRecording? Recording)
{
    public int CompleteSamples => Recording?.Frames.Count ?? 0;
}

public static class ElmLive
{
    // Passive recording while driving (approved by the owner on 2026-12-20): the same bounded Mode 01
    // reads as in the stationary case, started and confirmed while parked, no input during the drive.
    public const string DriveConsent = "--confirm-drive-passive";

    public const string Source = "elm-mode01-experimental";
    public const string SimulationSource = "simulation-elm";
    private const int SetupBudgetMs = 25000;

    private static readonly ElmFaultStep[] SetupSteps = [
        ElmFaultStep.Defaults, ElmFaultStep.NoMemory, ElmFaultStep.Can11, ElmFaultStep.Protocol,
        ElmFaultStep.Formatting, ElmFaultStep.FlowMode, ElmFaultStep.Flow, ElmFaultStep.Headers,
        ElmFaultStep.Target, ElmFaultStep.Filter, ElmFaultStep.Route, ElmFaultStep.Supply];

    public static IReadOnlySet<byte> AllowedPids { get; } =
        new HashSet<byte>(ObdMode01.Pids.Concat(ObdMode01.Extra).Select(p => p.Id).Concat([(byte)0x20, (byte)0x40]));

    public static string PidCommand(byte pid) =>
        AllowedPids.Contains(pid) ? "01" + pid.ToString("X2") : throw new ArgumentOutOfRangeException(nameof(pid));

    // Generous: setup, bitmaps and per-sample time with eight values of up to 4 s each would be far longer,
    // but a stop on the first timeout keeps the real run short. The worker never waits past this limit.
    public static int WorkerSeconds(ElmLivePlan plan) => 45 + (int)plan.Duration.TotalSeconds + plan.Samples * (plan.Extended ? 6 : 3);

    public static ElmLiveTrace Read(IElmLiveLink link, ElmPort selected, ElmLivePlan plan)
    {
        if (!selected.Valid()) throw new ArgumentException("Ungültiger GD101-Anschluss.");
        return Run(link, selected.Port, plan, false);
    }

    internal static ElmLiveTrace Run(IElmLiveLink link, string port, ElmLivePlan plan, bool simulation)
    {
        if (!plan.Valid) throw new ArgumentOutOfRangeException(nameof(plan), "1–300 Messungen, 1–10 s Abstand.");
        var setup = new List<ElmExchange>();
        var bitmaps = new List<ElmExchange>();
        var samples = new List<ElmExchange[]>();
        long start = link.Milliseconds;
        var adapter = Elm327.Run(link, port, simulation, () =>
        {
            foreach (var step in SetupSteps)
            {
                var item = Exchange(link, ElmFaults.Command(step), () => link.Send(step),
                    simulation, link.Milliseconds - start >= SetupBudgetMs);
                setup.Add(item);
                if (DecodeSetup(step, item).State != "ok") return;
            }
            // Bitmap 00 was already read as the route check. Follow the documented chain only as far as needed.
            byte[] page0 = Payload(setup[^2])!;
            bool needs20 = ObdMode01.Live(plan.Extended).Any(p => p.Id > 0x20);
            if (needs20 && ObdMode01.Supports(0x00, page0, 0x20))
            {
                var p20 = Exchange(link, PidCommand(0x20), () => link.SendPid(0x20), simulation, false);
                bitmaps.Add(p20);
                if (DecodePid(p20, 0x20).State != "ok") return;
                if (ObdMode01.Supports(0x20, Payload(p20)!, 0x40))
                {
                    var p40 = Exchange(link, PidCommand(0x40), () => link.SendPid(0x40), simulation, false);
                    bitmaps.Add(p40);
                    if (DecodePid(p40, 0x40).State != "ok") return;
                }
            }
            var supported = SupportedPids(page0, bitmaps.Select(Payload).ToArray(), plan.Extended);
            if (supported.Count == 0) return;
            long sampleStart = link.Milliseconds;
            for (int i = 0; i < plan.Samples; i++)
            {
                // Fixed schedule from the start; never catch up by sending faster.
                long due = sampleStart + (long)i * plan.IntervalSeconds * 1000;
                while (link.Milliseconds < due) link.Wait();
                var row = new List<ElmExchange>();
                foreach (var pid in supported)
                {
                    var item = Exchange(link, PidCommand(pid.Id), () => link.SendPid(pid.Id), simulation, false);
                    row.Add(item);
                    if (DecodePid(item, pid.Id).State != "ok") break;
                }
                samples.Add(row.ToArray());
                if (row.Count != supported.Count || DecodePid(row[^1], row[^1].Command).State != "ok") return;
            }
        });
        return new(adapter, plan, setup.ToArray(), bitmaps.ToArray(), samples.ToArray());
    }

    private static ElmExchange Exchange(IElmLink link, string command, Action send, bool simulation, bool deadline)
    {
        var bytes = new List<byte>();
        string outcome;
        try
        {
            if (deadline) outcome = "deadline";
            else
            {
                send();
                outcome = Elm327.Receive(link, bytes) ? "received" : "incomplete";
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
        {
            outcome = "interrupted";
        }
        return new(command, outcome, Convert.ToHexString(bytes.ToArray()),
            simulation || outcome != "received" ? null : DateTimeOffset.UtcNow);
    }

    private sealed record Decoded(string State, string Message, byte[]? Payload = null, decimal? Voltage = null);

    // Shared line handling: ASCII only, exactly one final prompt, optional echo.
    private static Decoded Lines(ElmExchange item, out string[] lines)
    {
        lines = [];
        if (item.Hex.Length % 2 != 0 || item.Hex.Length >= 2 * Elm327.MaxBytes || !item.Hex.All(Uri.IsHexDigit))
            throw new InvalidDataException("Antwortlänge passt nicht zum ELM-Ablauf.");
        if (item.Outcome == "interrupted") return new("interrupted", "Kommunikation unterbrochen.");
        if (item.Outcome == "deadline") return new("deadline", "Zeitbudget vor dem Schritt erschöpft.");
        if (item.Outcome == "incomplete")
            return item.Hex.Length == 0 ? new("timeout", "Zeitlimit ohne Antwort.") : new("incomplete", "Antwort unvollständig oder zu lang.");
        if (item.Outcome != "received") throw new InvalidDataException("Ungültiger Empfangsstatus.");
        byte[] raw = Convert.FromHexString(item.Hex);
        if (raw.Any(b => b is not (10 or 13 or >= 32 and <= 126))) return new("invalid", "Nicht lesbare Antwortbytes.");
        string body = Encoding.ASCII.GetString(raw).Trim();
        if (body.Length == 0 || body.IndexOf('>') != body.Length - 1) return new("invalid", "Abschlusszeichen fehlt oder ist mehrdeutig.");
        lines = body[..^1].Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length > 0 && lines[0].Equals(item.Command, StringComparison.OrdinalIgnoreCase)) lines = lines[1..];
        if (lines is ["?"]) return new("unsupported", "Befehl vom Adapter nicht unterstützt.");
        if (lines is ["NO DATA"]) return new("no-data", "Keine Steuergeräteantwort.");
        if (lines.Length == 0) return new("missing", "Leere Antwort.");
        return new("ok", "");
    }

    private static Decoded DecodeSetup(ElmFaultStep step, ElmExchange item)
    {
        if (item.Command != ElmFaults.Command(step)) throw new InvalidDataException("Schritt passt nicht zum ELM-Ablauf.");
        var basic = Lines(item, out var lines);
        if (basic.State != "ok") return basic;
        if (step == ElmFaultStep.Supply)
        {
            var (state, volts) = Elm327.ReadVoltage([.. Convert.FromHexString(item.Hex)]);
            return state == "within-development-limits" ? new("ok", "", null, volts)
                : new(state, "Versorgung vor den Messwerten unklar oder außerhalb des Prüfbereichs.", null, volts);
        }
        if (step == ElmFaultStep.Route) return DecodePid(item, 0x00);
        return lines.Length == 1 && lines[0] == (step == ElmFaultStep.Protocol ? "6" : "OK")
            ? new("ok", "") : new("setup", "Adaptereinstellung nicht eindeutig bestätigt.");
    }

    private static Decoded DecodePid(ElmExchange item, string command) =>
        command.Length == 4 && command.StartsWith("01", StringComparison.Ordinal)
            ? DecodePid(item, Convert.FromHexString(command[2..])[0])
            : throw new InvalidDataException("Unerwarteter Befehl.");

    private static Decoded DecodePid(ElmExchange item, byte pid)
    {
        if (item.Command != (pid == 0 ? "0100" : PidCommand(pid))) throw new InvalidDataException("Befehl passt nicht zur Messung.");
        var basic = Lines(item, out var lines);
        if (basic.State != "ok") return basic;
        try
        {
            byte[] data = ElmFaults.DecodeCanPayload(lines, "7E8");
            if (data is [0x7F, 0x01, var reason])
                return new(reason is 0x11 or 0x12 or 0x31 ? "unsupported" : reason == 0x78 ? "pending" : "rejected",
                    $"Negative Antwort 7E8 · NRC {reason:X2}.");
            if (data.Length < 2 || data[0] != 0x41 || data[1] != pid) return new("invalid", "Antwort gehört nicht zur angefragten Messung.");
            if (pid % 0x20 == 0)
            {
                if (data.Length != 6) return new("invalid", "Ungültige PID-Bitmap.");
                if (pid == 0 && data.AsSpan(2).IndexOfAnyExcept((byte)0) < 0) return new("route-invalid", "Keine verwertbare PID-00-Antwort von 7E8.");
            }
            else if (data.Length != ObdMode01.Live(true).Single(p => p.Id == pid).Bytes + 2) return new("invalid", "Falsche Länge der Messwertantwort.");
            return new("ok", "", data);
        }
        catch (InvalidDataException ex) { return new("invalid", ex.Message); }
    }

    private static byte[]? Payload(ElmExchange item) =>
        item.Command == "0100" ? DecodePid(item, 0x00).Payload : DecodePid(item, item.Command).Payload;

    private static List<ObdMode01.Pid> SupportedPids(byte[] page0, byte[]?[] pages, bool extended)
    {
        byte[]? page20 = pages.FirstOrDefault(p => p is [_, 0x20, ..]);
        byte[]? page40 = pages.FirstOrDefault(p => p is [_, 0x40, ..]);
        return ObdMode01.Live(extended).Where(p => p.Id switch
        {
            < 0x20 => ObdMode01.Supports(0x00, page0, p.Id),
            < 0x40 => page20 != null && ObdMode01.Supports(0x20, page20, p.Id),
            _ => page40 != null && ObdMode01.Supports(0x40, page40, p.Id)
        }).ToList();
    }

    // Supervisor side: replay the exact decision chain on the recorded bytes and build the recording.
    internal static ElmLiveResult Review(ElmLiveTrace trace, bool simulation)
    {
        var a = trace.Adapter;
        if (trace.Plan is null || !trace.Plan.Valid) throw new InvalidDataException("Ungültiger Messplan.");
        if (trace.Setup.Length > SetupSteps.Length || trace.Bitmaps.Length > 2 || trace.Samples.Length > trace.Plan.Samples)
            throw new InvalidDataException("Zu viele ELM-Antworten.");
        DateTimeOffset? previous = a.VoltageUtc;
        void Time(ElmExchange item)
        {
            if (item == null || (item.ReceivedUtc != null) != (!simulation && item.Outcome == "received") ||
                item.ReceivedUtc is { } utc && (utc.Offset != TimeSpan.Zero || utc < previous))
                throw new InvalidDataException("ELM-Reihenfolge oder Zeit widersprüchlich.");
            previous = item.ReceivedUtc ?? previous;
        }
        ElmLiveResult Stop(string state, string message, decimal? volts, string[]? supported = null, string[]? unsupported = null,
            TelemetryRecording? recording = null) =>
            a.Opened && !a.Closed
                ? new(trace, "close-failed", "Anschlussfreigabe ungeklärt. Adapter manuell prüfen.", volts, supported ?? [], unsupported ?? [], null)
                : new(trace, state, message, volts, supported ?? [], unsupported ?? [], recording);

        bool proceed = a.State == "within-development-limits" && a.Opened;
        if (!proceed)
        {
            if (trace.Setup.Length + trace.Bitmaps.Length + trace.Samples.Length != 0) throw new InvalidDataException("Antworten nach Adapterstopp.");
            return Stop(a.State, a.Advice, null);
        }
        decimal? volts = null;
        for (int i = 0; i < trace.Setup.Length; i++)
        {
            if (!proceed) throw new InvalidDataException("Antworten nach Stopp.");
            Time(trace.Setup[i]);
            var d = DecodeSetup(SetupSteps[i], trace.Setup[i]);
            if (SetupSteps[i] == ElmFaultStep.Supply) volts = d.Voltage;
            if (d.State != "ok") { proceed = false; if (i != trace.Setup.Length - 1) throw new InvalidDataException("Antworten nach Stopp."); }
            if (!proceed)
            {
                if (trace.Bitmaps.Length + trace.Samples.Length != 0) throw new InvalidDataException("Antworten nach Stopp.");
                return Stop(d.State, $"Stopp bei {trace.Setup[i].Command} · {d.Message}", volts);
            }
        }
        if (trace.Setup.Length != SetupSteps.Length) throw new InvalidDataException("ELM-Ablauf abgebrochen.");

        byte[] page0 = Payload(trace.Setup[^2])!;
        var expected = new List<byte>();
        var livePids = ObdMode01.Live(trace.Plan.Extended);
        if (livePids.Any(p => p.Id > 0x20) && ObdMode01.Supports(0x00, page0, 0x20)) expected.Add(0x20);
        var pages = new List<byte[]?>();
        for (int i = 0; i < trace.Bitmaps.Length; i++)
        {
            if (i >= expected.Count || trace.Bitmaps[i].Command != PidCommand(expected[i])) throw new InvalidDataException("Unerwartete Bitmap-Abfrage.");
            Time(trace.Bitmaps[i]);
            var d = DecodePid(trace.Bitmaps[i], expected[i]);
            if (d.State != "ok")
            {
                if (i != trace.Bitmaps.Length - 1 || trace.Samples.Length != 0) throw new InvalidDataException("Antworten nach Stopp.");
                return Stop(d.State, $"Stopp bei {trace.Bitmaps[i].Command} · {d.Message}", volts);
            }
            pages.Add(d.Payload);
            if (expected[i] == 0x20 && ObdMode01.Supports(0x20, d.Payload!, 0x40)) expected.Add(0x40);
        }
        if (trace.Bitmaps.Length != expected.Count) throw new InvalidDataException("Bitmap-Abfrage unvollständig.");
        var supported = SupportedPids(page0, pages.ToArray(), trace.Plan.Extended);
        string[] supportedKeys = supported.Select(p => p.Key).ToArray();
        string[] unsupportedKeys = livePids.Where(p => !supported.Contains(p)).Select(p => p.Key).ToArray();
        if (supported.Count == 0)
        {
            if (trace.Samples.Length != 0) throw new InvalidDataException("Messungen ohne unterstützte Werte.");
            return Stop("no-supported-values", "7E8 meldet keinen der vorgesehenen Messwerte als unterstützt.", volts, supportedKeys, unsupportedKeys);
        }

        var frames = new List<TelemetryFrame>();
        string state = "ok", message = "";
        RecordingStop? stop = null;
        for (int s = 0; s < trace.Samples.Length; s++)
        {
            var row = trace.Samples[s];
            if (row is null || row.Length == 0 || row.Length > supported.Count) throw new InvalidDataException("Ungültige Messreihe.");
            var values = new Dictionary<string, Measurement>();
            Decoded last = new("ok", "");
            for (int i = 0; i < row.Length; i++)
            {
                if (last.State != "ok") throw new InvalidDataException("Antworten nach Stopp.");
                if (row[i].Command != PidCommand(supported[i].Id)) throw new InvalidDataException("Unerwartete Messwertabfrage.");
                Time(row[i]);
                last = DecodePid(row[i], supported[i].Id);
                if (last.State == "ok") values[supported[i].Key] = ObdMode01.Decode(supported[i], last.Payload!) with { ReceivedUtc = row[i].ReceivedUtc };
            }
            bool complete = row.Length == supported.Count && last.State == "ok";
            if (!complete)
            {
                if (s != trace.Samples.Length - 1) throw new InvalidDataException("Antworten nach Stopp.");
                state = last.State == "ok" ? "incomplete" : last.State;
                // Keep the failure reason without constructing a partial frame or a missing measurement time.
                int failed = last.State == "ok" ? row.Length : row.Length - 1;
                stop = new(supported[failed].Key, state);
                message = $"Stopp bei Messung {s + 1} ({row[^1].Command}) · {last.Message}";
                break;
            }
            // A frame time is the time of its last answer; simulations keep a synthetic schedule.
            DateTimeOffset at = simulation
                ? DateTimeOffset.UnixEpoch.AddSeconds((long)s * trace.Plan.IntervalSeconds)
                : row[^1].ReceivedUtc!.Value;
            frames.Add(new(at, livePids.Select(p => values.TryGetValue(p.Key, out var m) ? m
                : ObdMode01.Missing(p, supported.Contains(p) ? "no-response" : "unsupported")).ToArray()));
        }
        if (state == "ok" && frames.Count != trace.Plan.Samples) throw new InvalidDataException("Messreihe vorzeitig beendet.");
        TelemetryRecording? recording = frames.Count == 0 ? null : new("autodiag.telemetry.v1",
            simulation ? SimulationSource : Source, "Nicht verifiziertes Fahrzeug (ELM327, Antwortgeber 7E8)", frames.ToArray()) { Stop = stop };
        if (recording != null) Telemetry.Validate(recording);
        if (state == "ok")
            message = $"{frames.Count} Messungen mit {supported.Count} Werten von 7E8 aufgezeichnet.";
        return Stop(state, message, volts, supportedKeys, unsupportedKeys, recording);
    }

    private sealed record Envelope(JsonElement Adapter, ElmLivePlan Plan, ElmExchange[] Setup, ElmExchange[] Bitmaps, ElmExchange[][] Samples);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false, MaxDepth = 8,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static ElmLiveResult ParseWorker(string json, ElmPort selected, ElmLivePlan plan)
    {
        if (json.Length > 1_500_000) throw new InvalidDataException("ELM-Messreihe zu groß.");
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(json, Options) ?? throw new InvalidDataException("ELM-Messreihe fehlt.");
            if (envelope.Plan != plan) throw new InvalidDataException("Messplan der Antwort weicht von der Anforderung ab.");
            var adapter = ElmEvidence.ParseWorker(envelope.Adapter.GetRawText(), selected);
            return Review(new(adapter, envelope.Plan, envelope.Setup, envelope.Bitmaps, envelope.Samples), false);
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültige ELM-Messreihe.", ex); }
    }
}
