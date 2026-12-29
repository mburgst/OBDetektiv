using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// One read-only snapshot of everything the engine responder 7E8 offers over the standard services:
// service 01 (all supported catalog values incl. readiness), 02 (freeze frame), 06 (on-board test
// results) and 09 (calibration ids, CVN, ECU name; never the VIN). The order of requests follows
// only from earlier answers, and the supervisor replays the same planner on the recorded bytes.
public interface IElmDataLink : IElmFaultLink
{
    // Only commands accepted by ElmVehicleData.Allowed. No free text.
    void SendCommand(string command);
}

public sealed record ElmDataTrace(ElmReading Adapter, ElmExchange[] Setup, ElmExchange[] Requests);

public sealed record DataValue(string Pid, string Key, string Label, double? Value, string Unit, string Quality, string? Text, string? Raw);
public sealed record MonitorTest(string Mid, string Name, string Tid, int Uasid, double Value, double Min, double Max, bool? Passed);
public sealed record VehicleDataSnapshot(string Source, DateTimeOffset? CapturedUtc, ReadinessObservation? Readiness, IReadOnlyList<DataValue> Values,
    string? FreezeFrameDtc, IReadOnlyList<DataValue> FreezeFrame, IReadOnlyList<MonitorTest> Tests,
    IReadOnlyList<string> CalibrationIds, IReadOnlyList<string> Cvns, string? EcuName, IReadOnlyList<string> NotAnswered);

public sealed record ElmDataResult(ElmDataTrace Trace, string State, string Message, decimal? SecondVoltage, VehicleDataSnapshot? Data);

public static class ElmVehicleData
{
    public const string Source = "elm-standard-data-experimental";
    public const string SimulationSource = "simulation-elm";
    public const int MaxRequests = 160, MaxMonitorIds = 40;
    private const int SetupBudgetMs = 25000, TotalBudgetMs = 240000;

    private static readonly ElmFaultStep[] SetupSteps = [
        ElmFaultStep.Defaults, ElmFaultStep.NoMemory, ElmFaultStep.Can11, ElmFaultStep.Protocol,
        ElmFaultStep.Formatting, ElmFaultStep.FlowMode, ElmFaultStep.Flow, ElmFaultStep.Headers,
        ElmFaultStep.Target, ElmFaultStep.Filter, ElmFaultStep.Route, ElmFaultStep.Supply];

    public static int WorkerSeconds => 300;

    public static bool Allowed(string c) => c.Length is 4 or 6 && c.All(Uri.IsHexDigit) && c.ToUpperInvariant() == c && (
        c.Length == 4 && c.StartsWith("01", StringComparison.Ordinal) && (IsBitmap(Convert.ToByte(c[2..], 16)) || ObdCatalog.Find(Convert.ToByte(c[2..], 16)) != null) ||
        c.Length == 6 && c.StartsWith("02", StringComparison.Ordinal) && c.EndsWith("00", StringComparison.Ordinal) && Convert.ToByte(c[2..4], 16) is var f && (f is 0x00 or 0x02 || ObdCatalog.FreezeFramePids.Contains(f)) ||
        c.Length == 4 && c.StartsWith("06", StringComparison.Ordinal) ||
        c is "0900" or "0904" or "0906" or "090A");

    private static bool IsBitmap(byte id) => id % 0x20 == 0 && id <= 0xE0;

    // ---------- planner shared by worker and supervisor ----------
    internal sealed class Planner
    {
        private readonly Queue<string> _queue = new();
        private readonly byte[] _page01 = new byte[0x100 / 8 + 1];
        private readonly List<byte> _ffPids = [], _mids = [];
        private int _stage; // 0 = mode 01 bitmaps, 1 = mode 01 values, 2 = freeze frame, 3 = mode 06, 4 = mode 09, 5 = done
        private bool _ffDtc;
        public int Count { get; private set; }

        public Planner(byte[] page0)
        {
            SetSupport(_page01, 0x00, page0);
            if (Supports(_page01, 0x20)) _queue.Enqueue("0120"); else NextStage();
        }

        public string? Next()
        {
            while (_queue.Count == 0 && _stage < 5) NextStage();
            return Count >= MaxRequests || _queue.Count == 0 ? null : _queue.Peek();
        }

        // Returns false for a fatal state: stop without further requests.
        public bool Feed(string command, Decoded d)
        {
            if (_queue.Count == 0 || _queue.Dequeue() != command) throw new InvalidDataException("Unerwartete Abfrage.");
            Count++;
            if (d.State is not ("ok" or "unsupported" or "no-data")) return false;
            if (d.State != "ok")
            {
                // A missing follow-up bitmap still allows the monitors already announced.
                if (command.StartsWith("06", StringComparison.Ordinal) && IsBitmap(Convert.ToByte(command[2..], 16)))
                    foreach (var m in _mids) _queue.Enqueue("06" + m.ToString("X2"));
                return true;
            }
            var p = d.Payload!;
            switch (command[..2])
            {
                case "01" when _stage == 0:
                    byte page = p[1];
                    SetSupport(_page01, page, p);
                    if (page < 0xC0 && Supports(_page01, (byte)(page + 0x20))) _queue.Enqueue("01" + (page + 0x20).ToString("X2"));
                    break;
                case "01" when p[1] == 0x02:
                    _ffDtc = p[2] != 0 || p[3] != 0;
                    break;
                case "02" when p[1] == 0x00:
                    var ff = new byte[0x100 / 8 + 1];
                    SetSupport(ff, 0x00, [0x41, 0x00, p[3], p[4], p[5], p[6]]);
                    if (Supports(ff, 0x02)) _queue.Enqueue("020200");
                    foreach (var pid in ObdCatalog.FreezeFramePids) if (Supports(ff, pid)) _queue.Enqueue("02" + pid.ToString("X2") + "00");
                    break;
                case "06" when IsBitmap(p[1]):
                    var bits = new byte[0x100 / 8 + 1];
                    SetSupport(bits, p[1], [0x41, p[1], p[2], p[3], p[4], p[5]]);
                    for (int m = p[1] + 1; m < p[1] + 0x20 && m < 0x100; m++)
                        if (Supports(bits, (byte)m) && _mids.Count < MaxMonitorIds) _mids.Add((byte)m);
                    if (p[1] < 0xE0 && Supports(bits, (byte)(p[1] + 0x20))) _queue.Enqueue("06" + (p[1] + 0x20).ToString("X2"));
                    else foreach (var m in _mids) _queue.Enqueue("06" + m.ToString("X2"));
                    break;
                case "09" when p[1] == 0x00:
                    var info = new byte[0x100 / 8 + 1];
                    SetSupport(info, 0x00, [0x41, 0x00, p[2], p[3], p[4], p[5]]);
                    foreach (byte i in new byte[] { 0x04, 0x06, 0x0A }) if (Supports(info, i)) _queue.Enqueue("09" + i.ToString("X2"));
                    break;
            }
            return true;
        }

        private void NextStage()
        {
            _stage++;
            switch (_stage)
            {
                case 1:
                    foreach (var pid in ObdCatalog.Pids) if (Supports(_page01, pid.Id)) _queue.Enqueue("01" + pid.Hex);
                    break;
                case 2:
                    if (_ffDtc) _queue.Enqueue("020000");
                    break;
                case 3:
                    _queue.Enqueue("0600");
                    break;
                case 4:
                    _queue.Enqueue("0900");
                    break;
            }
        }

        private static void SetSupport(byte[] map, byte page, byte[] bitmap)
        {
            for (int bit = 0; bit < 32; bit++)
                if ((bitmap[2 + bit / 8] & (0x80 >> (bit % 8))) != 0)
                {
                    int id = page + bit + 1;
                    if (id < 0x100) map[id / 8] |= (byte)(1 << (id % 8));
                }
        }
        private static bool Supports(byte[] map, byte id) => (map[id / 8] & (1 << (id % 8))) != 0;
    }

    internal sealed record Decoded(string State, string Message, byte[]? Payload = null, decimal? Voltage = null);

    // ---------- worker ----------
    public static ElmDataTrace Read(IElmDataLink link, ElmPort selected)
    {
        if (!selected.Valid()) throw new ArgumentException("Ungültiger GD101-Anschluss.");
        return Run(link, selected.Port, false);
    }

    internal static ElmDataTrace Run(IElmDataLink link, string port, bool simulation)
    {
        var setup = new List<ElmExchange>();
        var requests = new List<ElmExchange>();
        long start = link.Milliseconds;
        var adapter = Elm327.Run(link, port, simulation, () =>
        {
            foreach (var step in SetupSteps)
            {
                var item = Exchange(link, ElmFaults.Command(step), () => link.Send(step), simulation, link.Milliseconds - start >= SetupBudgetMs);
                setup.Add(item);
                if (DecodeSetup(step, item).State != "ok") return;
            }
            var planner = new Planner(Decode(setup[^2]).Payload!);
            while (planner.Next() is { } command)
            {
                var item = Exchange(link, command, () => link.SendCommand(command), simulation, link.Milliseconds - start >= TotalBudgetMs);
                requests.Add(item);
                if (!planner.Feed(command, Decode(item))) return;
            }
        });
        return new(adapter, setup.ToArray(), requests.ToArray());
    }

    private static ElmExchange Exchange(IElmLink link, string command, Action send, bool simulation, bool deadline)
    {
        var bytes = new List<byte>();
        string outcome;
        try
        {
            if (deadline) outcome = "deadline";
            else { send(); outcome = Elm327.Receive(link, bytes) ? "received" : "incomplete"; }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException) { outcome = "interrupted"; }
        return new(command, outcome, Convert.ToHexString(bytes.ToArray()), simulation || outcome != "received" ? null : DateTimeOffset.UtcNow);
    }

    // ---------- decoding ----------
    private static Decoded Lines(ElmExchange item, out string[] lines)
    {
        lines = [];
        if (item.Hex.Length % 2 != 0 || item.Hex.Length >= 2 * Elm327.MaxBytes || !item.Hex.All(Uri.IsHexDigit))
            throw new InvalidDataException("Antwortlänge passt nicht zum ELM-Ablauf.");
        if (item.Outcome == "interrupted") return new("interrupted", "Kommunikation unterbrochen.");
        if (item.Outcome == "deadline") return new("deadline", "Zeitbudget erschöpft.");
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
                : new(state, "Versorgung unklar oder außerhalb des Prüfbereichs.", null, volts);
        }
        if (step == ElmFaultStep.Route)
        {
            var d = Decode(item);
            return d.State == "ok" && d.Payload!.AsSpan(2).IndexOfAnyExcept((byte)0) < 0 ? new("route-invalid", "Keine verwertbare PID-00-Antwort von 7E8.") : d;
        }
        return lines.Length == 1 && lines[0] == (step == ElmFaultStep.Protocol ? "6" : "OK") ? new("ok", "") : new("setup", "Adaptereinstellung nicht eindeutig bestätigt.");
    }

    internal static Decoded Decode(ElmExchange item)
    {
        string c = item.Command;
        if (!Allowed(c)) throw new InvalidDataException("Befehl außerhalb der erlaubten Liste.");
        var basic = Lines(item, out var lines);
        if (basic.State != "ok") return basic;
        try
        {
            byte service = Convert.ToByte(c[..2], 16), id = Convert.ToByte(c[2..4], 16);
            byte[] data = ElmFaults.DecodeCanPayload(lines, "7E8");
            if (data is [0x7F, var s, var reason] && s == service)
                return new(reason is 0x11 or 0x12 or 0x31 ? "unsupported" : reason == 0x78 ? "pending" : "rejected", $"Negative Antwort 7E8 · NRC {reason:X2}.");
            if (data.Length < 2 || data[0] != service + 0x40 || data[1] != id) return new("invalid", "Antwort gehört nicht zur Anfrage.");
            return ValidPayload(service, id, data) ? new("ok", "", data)
                : new("invalid", "Falsche Länge oder Struktur der Antwort.");
        }
        catch (InvalidDataException ex) { return new("invalid", ex.Message); }
    }

    // Only check the response structure here. Allowed() still limits requests
    // and Decode() checks the echoed service and identifier first.
    internal static bool ValidPayload(byte service, byte id, byte[] data) =>
        service switch
        {
            0x01 => IsBitmap(id) ? data.Length == 6 : ObdCatalog.Find(id) is { } pid && (pid.Raw ? data.Length is >= 3 and <= 64 : data.Length == pid.Bytes + 2),
            0x02 => data.Length >= 3 && data[2] == 0 && (id == 0x00 ? data.Length == 7 : id == 0x02 ? data.Length == 5 : ObdCatalog.Find(id) is { } freeze && data.Length == freeze.Bytes + 3),
            0x06 => IsBitmap(id) ? data.Length == 6 : data.Length >= 10 && (data.Length - 1) % 9 == 0 && Enumerable.Range(0, (data.Length - 1) / 9).All(k => data[1 + 9 * k] == id),
            0x09 => id switch
            {
                0x00 => data.Length == 6,
                0x04 => data.Length >= 3 && data[2] is >= 1 and <= 16 && data.Length == 3 + 16 * data[2],
                0x06 => data.Length >= 3 && data[2] is >= 1 and <= 16 && data.Length == 3 + 4 * data[2],
                0x0A => data.Length == 23 && data[2] == 1,
                _ => false
            },
            _ => false
        };

    // ---------- supervisor ----------
    public static ElmDataResult ReviewSimulation(ElmDataTrace trace) => Review(trace, true);

    internal static ElmDataResult Review(ElmDataTrace trace, bool simulation)
    {
        var a = trace.Adapter;
        if (trace.Setup.Length > SetupSteps.Length || trace.Requests.Length > MaxRequests) throw new InvalidDataException("Zu viele ELM-Antworten.");
        DateTimeOffset? previous = a.VoltageUtc;
        void Time(ElmExchange item)
        {
            if (item == null || !item.HasValidTime(simulation, previous))
                throw new InvalidDataException("ELM-Reihenfolge oder Zeit widersprüchlich.");
            previous = item.ReceivedUtc ?? previous;
        }
        ElmDataResult Stop(string state, string message, decimal? volts, VehicleDataSnapshot? data = null) =>
            a.Opened && !a.Closed ? new(trace, "close-failed", "Anschlussfreigabe ungeklärt. Adapter manuell prüfen.", volts, null)
            : new(trace, state, message, volts, data);

        if (a.State != "within-development-limits" || !a.Opened)
        {
            if (trace.Setup.Length + trace.Requests.Length != 0) throw new InvalidDataException("Antworten nach Adapterstopp.");
            return Stop(a.State, a.Advice, null);
        }
        decimal? volts = null;
        for (int i = 0; i < trace.Setup.Length; i++)
        {
            Time(trace.Setup[i]);
            var d = DecodeSetup(SetupSteps[i], trace.Setup[i]);
            if (SetupSteps[i] == ElmFaultStep.Supply) volts = d.Voltage;
            if (d.State != "ok")
            {
                if (i != trace.Setup.Length - 1 || trace.Requests.Length != 0) throw new InvalidDataException("Antworten nach Stopp.");
                return Stop(d.State, $"Stopp bei {trace.Setup[i].Command} · {d.Message}", volts);
            }
        }
        if (trace.Setup.Length != SetupSteps.Length) throw new InvalidDataException("ELM-Ablauf abgebrochen.");

        var planner = new Planner(Decode(trace.Setup[^2]).Payload!);
        var answers = new List<(string Command, Decoded D, DateTimeOffset? At)>();
        string state = "ok", message = "";
        for (int i = 0; i < trace.Requests.Length; i++)
        {
            var item = trace.Requests[i];
            Time(item);
            if (planner.Next() != item.Command) throw new InvalidDataException("Unerwartete Abfrage in der Reihenfolge.");
            var d = Decode(item);
            answers.Add((item.Command, d, item.ReceivedUtc));
            if (!planner.Feed(item.Command, d))
            {
                if (i != trace.Requests.Length - 1) throw new InvalidDataException("Antworten nach Stopp.");
                state = d.State; message = $"Stopp bei {item.Command} · {d.Message} Bis dahin gelesene Daten sind übernommen.";
            }
        }
        if (state == "ok" && planner.Next() != null && !(trace.Requests.Length > 0 && Decode(trace.Requests[^1]).State == "deadline"))
            throw new InvalidDataException("Abfragen vorzeitig beendet.");
        var snapshot = Build(answers, simulation);
        if (state == "ok")
            message = $"{snapshot.Values.Count} Werte, {snapshot.Tests.Count} Bordprüfungen" + (snapshot.FreezeFrame.Count > 0 ? ", Freeze Frame" : "") + " von 7E8 gelesen.";
        return Stop(state, message, volts, snapshot);
    }

    private static VehicleDataSnapshot Build(List<(string Command, Decoded D, DateTimeOffset? At)> answers, bool simulation)
    {
        ReadinessObservation? readiness = null;
        var values = new List<DataValue>();
        var ff = new List<DataValue>();
        var tests = new List<MonitorTest>();
        var cal = new List<string>(); var cvn = new List<string>();
        string? ecu = null, ffDtc = null;
        var notAnswered = new List<string>();
        foreach (var (cmd, d, _) in answers)
        {
            byte id = Convert.ToByte(cmd[2..4], 16);
            if (d.State != "ok")
            {
                string label = cmd[..2] switch
                {
                    "01" => ObdCatalog.Find(id)?.Label ?? $"PID {id:X2}",
                    "02" => "Freeze Frame",
                    "06" => "Bordprüfungen",
                    _ => "Steuergerätekennungen"
                };
                if (!(cmd[..2] == "01" && IsBitmap(id))) notAnswered.Add($"{label} ({cmd}): {(d.State == "unsupported" ? "nicht unterstützt" : "keine Antwort")}");
                continue;
            }
            var p = d.Payload!;
            switch (cmd[..2])
            {
                case "01" when IsBitmap(id): break;
                case "01" when id == 0x01:
                    readiness = StandardObdReview.DecodeReadiness(Convert.ToHexString(p)) with { Source = simulation ? SimulationSource : Source };
                    break;
                case "01" when id == 0x02:
                    values.Add(new("02", "ff-dtc", "Fehlercode des Freeze Frames", null, "", "ok", p[2] == 0 && p[3] == 0 ? "kein Freeze Frame" : Dtc(p[2], p[3]), Convert.ToHexString(p)));
                    break;
                case "01":
                    values.Add(Value(ObdCatalog.Find(id)!, p[2..]));
                    break;
                case "02" when id == 0x02:
                    ffDtc = p[3] == 0 && p[4] == 0 ? null : Dtc(p[3], p[4]);
                    break;
                case "02" when id != 0x00:
                    ff.Add(Value(ObdCatalog.Find(id)!, p[3..]));
                    break;
                case "06" when !IsBitmap(id):
                    // CAN layout: per test MID, TID, unit/scaling id, value, minimum, maximum (2 bytes each).
                    for (int o = 1; o + 9 <= p.Length; o += 9)
                    {
                        int uas = p[o + 2];
                        double V(int k) => uas >= 0x80 ? (short)(p[k] << 8 | p[k + 1]) : p[k] << 8 | p[k + 1];
                        double v = V(o + 3), min = V(o + 5), max = V(o + 7);
                        bool? passed = ObdCatalog.IsMisfire(id) ? null : v >= min && v <= max;
                        tests.Add(new(id.ToString("X2"), ObdCatalog.MonitorName(id), p[o + 1].ToString("X2"), uas, v, min, max, passed));
                    }
                    break;
                case "09" when id == 0x04:
                    for (int k = 0; k < p[2]; k++) cal.Add(Ascii(p.AsSpan(3 + 16 * k, 16)));
                    break;
                case "09" when id == 0x06:
                    for (int k = 0; k < p[2]; k++) cvn.Add(Convert.ToHexString(p, 3 + 4 * k, 4));
                    break;
                case "09" when id == 0x0A:
                    ecu = Ascii(p.AsSpan(3, 20));
                    break;
            }
        }
        var at = answers.LastOrDefault(x => x.At != null).At;
        return new(simulation ? SimulationSource : Source, at, readiness, values, ffDtc, ff, tests, cal, cvn, ecu, notAnswered);
    }

    private static DataValue Value(ObdPidInfo pid, byte[] data)
    {
        string raw = Convert.ToHexString(data);
        if (pid.Raw || pid.Formula is null) return new(pid.Hex, pid.Key, pid.Label, null, pid.Unit, "raw", "unterstützt, Rohdaten " + raw, raw);
        double v = Math.Round(pid.Formula(data), 3);
        string? text = pid.Id switch { 0x1C => ObdCatalog.ObdStandard((int)v), 0x51 => ObdCatalog.FuelType((int)v), _ => null };
        return new(pid.Hex, pid.Key, pid.Label, v, pid.Unit, "ok", text, raw);
    }

    private static string Ascii(ReadOnlySpan<byte> bytes) =>
        new string(bytes.ToArray().Where(b => b is >= 32 and <= 126).Select(b => (char)b).ToArray()).Trim();

    public static string Dtc(byte a, byte b) => "PCBU"[a >> 6] + ((a >> 4) & 3).ToString(CultureInfo.InvariantCulture) + (a & 15).ToString("X") + b.ToString("X2");

    // ---------- worker JSON ----------
    private sealed record Envelope(JsonElement Adapter, ElmExchange[] Setup, ElmExchange[] Requests);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false, MaxDepth = 8,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static ElmDataResult ParseWorker(string json, ElmPort selected)
    {
        if (json.Length > 600_000) throw new InvalidDataException("ELM-Fahrzeugdaten zu groß.");
        try
        {
            var e = JsonSerializer.Deserialize<Envelope>(json, Options) ?? throw new InvalidDataException("ELM-Fahrzeugdaten fehlen.");
            var adapter = ElmEvidence.ParseWorker(e.Adapter.GetRawText(), selected);
            return Review(new(adapter, e.Setup, e.Requests), false);
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültige ELM-Fahrzeugdaten.", ex); }
    }
}
