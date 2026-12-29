using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Battery and start test: only the adapter's own voltage reading (ATRV) at the OBD socket, repeated
// for a fixed time while the user starts the engine. No ECU request at all, so a voltage dip during
// cranking is a measurement, not a reason to stop. Starts only after a valid first adapter probe.
public sealed record BatterySample(long Ms, ElmExchange Exchange);
public sealed record ElmBatteryTrace(ElmReading Adapter, int Seconds, BatterySample[] Samples);
public sealed record BatteryPoint(double Seconds, double Volts);
public sealed record ElmBatteryResult(ElmBatteryTrace Trace, string State, string Message, IReadOnlyList<BatteryPoint> Points,
    IReadOnlyList<LiveFinding> Findings, string Source) : IBatteryObservation;

public static class ElmBatteryTest
{
    public const string Source = "elm-atrv-experimental", SimulationSource = "simulation-elm";
    public const int MinSeconds = 15, MaxSeconds = 60, IntervalMs = 200, MaxSamples = MaxSeconds * 1000 / IntervalMs + 5;
    public static bool ValidSeconds(int s) => s is >= MinSeconds and <= MaxSeconds;
    public static int WorkerSeconds(int s) => s + 30;

    // Include both the initial sample and the deadline. Run validates the duration first.
    internal static int SampleCount(int seconds) => Math.Min(MaxSamples, seconds * 1000 / IntervalMs + 1);

    public static ElmBatteryTrace Read(IElmLink link, ElmPort selected, int seconds)
    {
        if (!selected.Valid()) throw new ArgumentException("Ungültiger GD101-Anschluss.");
        return Run(link, selected.Port, seconds, false);
    }

    internal static ElmBatteryTrace Run(IElmLink link, string port, int seconds, bool simulation)
    {
        if (!ValidSeconds(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        var samples = new List<BatterySample>();
        var adapter = Elm327.Run(link, port, simulation, () =>
        {
            long start = link.Milliseconds;
            int count = SampleCount(seconds);
            for (int i = 0; i < count; i++)
            {
                long due = start + (long)i * IntervalMs;
                while (link.Milliseconds < due) link.Wait();
                var bytes = new List<byte>();
                string outcome;
                long at = link.Milliseconds - start;
                try { link.Send(ElmRequest.ReadVoltage); outcome = Elm327.Receive(link, bytes, quietMs: 60) ? "received" : "incomplete"; }
                catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException) { outcome = "interrupted"; }
                samples.Add(new(at, new("ATRV", outcome, Convert.ToHexString(bytes.ToArray()), simulation || outcome != "received" ? null : DateTimeOffset.UtcNow)));
                if (Volts(samples[^1].Exchange) is null) return;
            }
        });
        return new(adapter, seconds, samples.ToArray());
    }

    // Any well-formed reading 0–20 V counts; out-of-range is a measurement here, not a stop.
    private static double? Volts(ElmExchange e)
    {
        if (e.Command != "ATRV" || e.Outcome != "received" || e.Hex.Length % 2 != 0 || !e.Hex.All(Uri.IsHexDigit)) return null;
        var (_, v) = Elm327.ReadVoltage([.. Convert.FromHexString(e.Hex)]);
        return v is { } d && d <= 20m ? (double)d : null;
    }

    public static ElmBatteryResult ReviewSimulation(ElmBatteryTrace t) => Review(t, true);

    internal static ElmBatteryResult Review(ElmBatteryTrace trace, bool simulation)
    {
        var a = trace.Adapter;
        string source = simulation ? SimulationSource : Source;
        if (!ValidSeconds(trace.Seconds) || trace.Samples.Length > MaxSamples) throw new InvalidDataException("Ungültiger Batterietest.");
        if (a.Opened && !a.Closed) return new(trace, "close-failed", "Anschlussfreigabe ungeklärt. Adapter manuell prüfen.", [], [], source);
        if (a.State != "within-development-limits")
        {
            if (trace.Samples.Length != 0) throw new InvalidDataException("Messwerte nach Adapterstopp.");
            string msg = a.Voltage is { } v ? $"Erste Spannung {v.ToString("0.00", CultureInfo.GetCultureInfo("de-DE"))} V außerhalb 11,8–15,5 V. Batterie zuerst laden, dann den Test wiederholen." : a.Advice;
            return new(trace, a.State, msg, [], [], source);
        }
        if (trace.Samples.Length == 0) throw new InvalidDataException("Batteriemessung fehlt nach erfolgreicher Adapterprüfung.");
        var points = new List<BatteryPoint>();
        long previous = 0;
        DateTimeOffset? previousUtc = a.VoltageUtc;
        string state = "ok", message = "";
        for (int i = 0; i < trace.Samples.Length; i++)
        {
            var s = trace.Samples[i];
            if (s is null || s.Ms < previous || s.Ms > trace.Seconds * 1000L + 5000 ||
                s.Exchange is null || !s.Exchange.HasValidTime(simulation, previousUtc))
                throw new InvalidDataException("Zeitfolge widersprüchlich.");
            previous = s.Ms;
            previousUtc = s.Exchange.ReceivedUtc ?? previousUtc;
            if (Volts(s.Exchange) is { } v) points.Add(new(s.Ms / 1000.0, v));
            else
            {
                if (i != trace.Samples.Length - 1) throw new InvalidDataException("Messwerte nach Stopp.");
                state = s.Exchange switch
                {
                    { Outcome: "incomplete", Hex.Length: 0 } => "timeout",
                    { Outcome: "incomplete" or "interrupted" } => s.Exchange.Outcome,
                    _ => "invalid"
                };
                message = $"Stopp nach {points.Count} Messungen ({state}). Bis dahin gemessene Werte sind ausgewertet.";
            }
        }
        if (state == "ok") message = $"{points.Count} Spannungswerte in {trace.Seconds} s gemessen.";
        return new(trace, state, message, points, Analyze(points), source);
    }

    public sealed record BatteryMeasures(double Rest, double Min, bool Cranked, double? Charge);

    // Rest voltage (median of the first 2 s), lowest value, whether a crank was seen, charge voltage (median of the last 5 s).
    public static BatteryMeasures? Measure(IReadOnlyList<BatteryPoint> points)
    {
        if (points.Count < 10 || points[0].Seconds > 2) return null;
        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (!double.IsFinite(point.Seconds) || point.Seconds < 0 || !double.IsFinite(point.Volts)
                || (i > 0 && point.Seconds < points[i - 1].Seconds)) return null;
        }
        double Median(IEnumerable<double> xs) { var a = xs.OrderBy(x => x).ToArray(); return a[a.Length / 2]; }
        double rest = Median(points.Where(p => p.Seconds <= 2).Select(p => p.Volts));
        int minIndex = 0;
        for (int i = 1; i < points.Count; i++) if (points[i].Volts < points[minIndex].Volts) minIndex = i;
        double min = points[minIndex].Volts;
        bool cranked = rest - min >= 1.0;
        var after = cranked ? points.Where(p => p.Seconds >= points[^1].Seconds - 5 && p.Seconds > points[minIndex].Seconds + 3).Select(p => p.Volts).ToArray() : [];
        return new(rest, min, cranked, after.Length >= 5 ? Median(after) : null);
    }

    public static IReadOnlyList<LiveFinding> Analyze(IReadOnlyList<BatteryPoint> points)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        string N(double v) => v.ToString("0.00", de);
        if (Measure(points) is not { } measured)
            return [new("Batterie", FindingLevel.NotAssessable, $"{points.Count} Werte.",
                points.Count < 10 ? "Zu wenige Messwerte." : "Anfangsspannung, Zeitfolge oder Messwerte nicht auswertbar.",
                "Test wiederholen.")];
        var (rest, min, cranked, charge) = measured;
        var list = new List<LiveFinding>();

        list.Add(rest >= 12.4
            ? new("Ruhespannung (Zündung an)", FindingLevel.Normal, $"{N(rest)} V vor dem Start.", "Batterie ausreichend geladen.", "—")
            : rest >= 12.0
                ? new("Ruhespannung (Zündung an)", FindingLevel.Notice, $"{N(rest)} V vor dem Start.", "Batterie nur teilweise geladen. Mit Zündung an liegt der Wert etwas unter der echten Ruhespannung.", "Nach einer längeren Fahrt erneut testen oder Batterie laden.")
                : new("Ruhespannung (Zündung an)", FindingLevel.Abnormal, $"{N(rest)} V vor dem Start.", "Batterie deutlich entladen. Steuergeräte können dann Funktionen abschalten, auch den Tempomaten.", "Batterie laden und in der Werkstatt testen lassen."));

        if (!cranked)
            list.Add(new("Startspannung", FindingLevel.NotAssessable, $"Kleinster Wert {N(min)} V.", "Kein Startvorgang erkannt (kein Einbruch um mindestens 1 V).", "Test starten und innerhalb der ersten 10 Sekunden den Motor anlassen."));
        else
            list.Add(min >= 10.0
                ? new("Startspannung", FindingLevel.Normal, $"Tiefster Wert beim Anlassen {N(min)} V.", "Die Batterie hält die Spannung beim Start gut.", "—")
                : min >= 9.6
                    ? new("Startspannung", FindingLevel.Notice, $"Tiefster Wert beim Anlassen {N(min)} V.", "Grenzwertig. Bei Kälte normal, sonst ein Zeichen für eine nachlassende Batterie.", "Bei milder Temperatur wiederholen, Batterie testen lassen.")
                    : new("Startspannung", FindingLevel.Abnormal, $"Tiefster Wert beim Anlassen {N(min)} V.", "Die Spannung bricht beim Anlassen stark ein. Typisch für eine schwache Batterie, seltener für schlechte Kontakte oder einen Anlasser mit hohem Strom.", "Batterie in der Werkstatt testen lassen, Polklemmen und Masseband prüfen."));

        if (cranked)
            list.Add(charge is not { } charging
                ? new("Ladespannung", FindingLevel.NotAssessable, "Zu wenige Werte nach dem Start.", "—", "Test länger laufen lassen (30 s oder mehr).")
                : charging is >= 13.2 and <= 14.9
                    ? new("Ladespannung", FindingLevel.Normal, $"{N(charging)} V nach dem Start.", "Die Lichtmaschine lädt.", "—")
                    : charging < 13.2
                        ? new("Ladespannung", FindingLevel.Abnormal, $"{N(charging)} V nach dem Start.", "Unter etwa 13,2 V wird die Batterie kaum geladen. Manche Fahrzeuge mit Energiemanagement senken die Ladespannung kurzzeitig ab.", "Mit Live-Messung im Leerlauf über einige Minuten prüfen. Bleibt es so, Lichtmaschine und Riemen prüfen lassen.")
                        : new("Ladespannung", FindingLevel.Abnormal, $"{N(charging)} V nach dem Start.", "Über etwa 14,9 V: mögliche Überladung.", "Laderegler prüfen lassen."));
        return list;
    }

    private sealed record Envelope(JsonElement Adapter, int Seconds, BatterySample[] Samples);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false, MaxDepth = 8,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static ElmBatteryResult ParseWorker(string json, ElmPort selected, int seconds)
    {
        if (json.Length > 400_000) throw new InvalidDataException("Batterietest zu groß.");
        try
        {
            var e = JsonSerializer.Deserialize<Envelope>(json, Options) ?? throw new InvalidDataException("Batterietest fehlt.");
            if (e.Seconds != seconds) throw new InvalidDataException("Messdauer weicht von der Anforderung ab.");
            return Review(new(ElmEvidence.ParseWorker(e.Adapter.GetRawText(), selected), e.Seconds, e.Samples), false);
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültiger Batterietest.", ex); }
    }
}

public static class ElmBatteryLab
{
    private sealed record Scenario(string Id, string Description, string Expected);
    private static readonly Scenario[] Cases = [
        new("good", "Gute Batterie: 12,6 V, Einbruch auf 10,4 V, Ladung 14,2 V", "ok"),
        new("weak", "Schwache Batterie: 12,2 V, Einbruch auf 8,9 V", "ok"),
        new("no-charge", "Lichtmaschine lädt nicht: 12,9 V nach dem Start", "ok"),
        new("no-start", "Kein Startvorgang während der Messung", "ok"),
        new("flat", "Erste Spannung 11,5 V: kein Test", "voltage-out-of-range"),
        new("timeout", "Adapter verstummt nach 5 s", "timeout")
    ];
    public static IEnumerable<(string Id, string Description)> Scenarios => Cases.Select(c => (c.Id, c.Description));

    public static (string Scenario, ElmBatteryResult Result, bool Passed) Run(string name)
    {
        var c = Cases.SingleOrDefault(x => x.Id == name) ?? throw new ArgumentException("Unbekannter Batterietest.");
        var link = new Link(c.Id);
        var result = ElmBatteryTest.ReviewSimulation(ElmBatteryTest.Run(link, "DEMO", 30, true));
        bool passed = Matches(link.Closed, result.State, c.Expected, link.Commands);
        return (name, result, passed);
    }

    internal static bool Matches(int closes, string state, string expected, IEnumerable<string> commands) =>
        closes == 1 && state == expected && commands.All(x => x is "ATI" or "ATRV");

    private sealed class Link(string id) : IElmLink
    {
        private Queue<byte> _bytes = new();
        public List<string> Commands { get; } = [];
        public int Closed { get; private set; }
        public long Milliseconds { get; private set; }
        public void Open() { }
        public void Close() => Closed++;
        public void Wait() => Milliseconds += 10;
        public int ReadAvailableByte() => _bytes.TryDequeue(out var b) ? b : -1;
        public void Send(ElmRequest request)
        {
            string cmd = request == ElmRequest.Identify ? "ATI" : "ATRV";
            Commands.Add(cmd);
            int n = Commands.Count(x => x == "ATRV");
            double t = Milliseconds / 1000.0;
            if (id == "timeout" && n > 1 && t > 5) return;
            double v = cmd == "ATI" ? 0 : n == 1 ? (id == "flat" ? 11.5 : 12.6) : Voltage(t);
            string reply = cmd == "ATI" ? "ELM327 v1.3a" : v.ToString("0.0", CultureInfo.InvariantCulture) + "V";
            _bytes = new Queue<byte>(System.Text.Encoding.ASCII.GetBytes(cmd + "\r\n" + reply + "\r\r>"));
        }
        private double Voltage(double t)
        {
            double rest = id switch { "weak" => 12.2, "no-charge" => 12.5, _ => 12.6 }, dip = id switch { "weak" => 8.9, "no-charge" => 10.3, _ => 10.4 };
            double charge = id == "no-charge" ? 12.9 : 14.2;
            if (id == "no-start" || t < 8) return rest;
            if (t < 9.2) return dip + (t - 8) * 0.3;
            return Math.Min(charge, 12.0 + (t - 9.2) * 2);
        }
    }
}
