using System.Text;

namespace OBDetektiv.Core;

public sealed record ElmLiveTrial(string Scenario, ElmLiveResult Result, string[] Commands, bool Passed);

// Synthetic ELM327 counterpart for the live-value path. It answers on the wire level, so the same
// decoder, stop rules and supervisor review run as with the real adapter.
public static class ElmLiveLab
{
    internal sealed record Scenario(string Id, string Description, string Expected, int Frames, int Samples = 5, int Interval = 1, bool Extended = false);
    private static readonly Scenario[] Cases = [
        new("warm-idle", "Warmer Motor im Leerlauf, alle Werte unterstützt", "ok", 5),
        new("cold-start", "Kaltstart: Kühlmittel steigt über 30 Messungen", "ok", 30, 30),
        new("no-voltage-pid", "Steuergerät meldet PID 42 (Spannung) nicht", "ok", 5),
        new("no-page20", "Nur Bitmap 00, keine weiteren Seiten", "ok", 5),
        new("drop-out", "Steuergerät antwortet ab Messung 3 nicht mehr", "no-data", 2),
        new("timeout", "Adapter verstummt bei der zweiten Messung", "timeout", 1),
        new("wrong-pid", "Antwort zu einem anderen PID", "invalid", 0),
        new("low-voltage", "Versorgung 11,6 V vor den Messwerten", "voltage-out-of-range", 0),
        new("no-route", "Keine Antwort auf 0100", "no-data", 0),
        new("nothing-supported", "Bitmap ohne einen der vorgesehenen Werte", "no-supported-values", 0),
        new("close", "Port lässt sich nicht bestätigt schließen", "close-failed", 0),
        new("thermostat-ok", "Thermostat-Test: Kaltstart bei 8 °C, nach etwa 25 min warm und stabil", "ok", 180, 180, 10),
        new("thermostat-open", "Thermostat-Test: Kaltstart bei 8 °C, Temperatur bleibt bei etwa 62 °C stehen", "ok", 180, 180, 10),
        new("sensor-open", "Thermostat-Test: Kühlmittelgeber meldet dauerhaft −40 °C", "ok", 30, 30, 10),
        new("overheat", "Thermostat-Test: warmer Motor steigt über 110 °C", "ok", 60, 60, 10),
        new("extended-ok", "Erweiterte Werte: Gemischkorrektur, Raildruck, AGR, Öl, Außentemperatur unauffällig", "ok", 10, 10, 2, true),
        new("mixture-lean", "Erweiterte Werte: Gemisch stark nachgeregelt (+22 %), typisch Falschluft", "ok", 10, 10, 2, true),
        new("thermostat-open-oil", "Thermostat-Test mit Öltemperatur: Kühlmittel bleibt bei 62 °C, Öl wird 85 °C warm", "ok", 180, 180, 10, true),
        new("drive-boost-ok", "Fahrt mit Volllast: 3000 1/min, Ladedruck 132 kPa über Umgebung, Luftmasse passend", "ok", 10, 10, 2, true),
        new("drive-boost-low", "Fahrt mit Volllast: nur 12 kPa Ladedruck, typisch undichter Ladeluftschlauch", "ok", 10, 10, 2, true),
        new("airflow-low", "Fahrt mit Volllast: Luftmassenmesser meldet nur gut ein Drittel der zu erwartenden Luft", "ok", 10, 10, 2, true)
    ];

    // The simulated engine: the analysis uses it like a vehicle profile for the simulated examples.
    public const string EngineText = "2.0 TDI";

    public static IEnumerable<(string Id, string Description)> Scenarios => Cases.Select(c => (c.Id, c.Description));
    public static IEnumerable<string> Names => Cases.Select(c => c.Id);

    internal static Scenario FindScenario(string name) => Cases.SingleOrDefault(c => c.Id == name) ?? throw new ArgumentException("Unbekannter ELM-Messwerttest.");

    public static ElmLiveTrial Run(string name)
    {
        var scenario = FindScenario(name);
        var link = new Link(scenario);
        var trace = ElmLive.Run(link, "DEMO", new(scenario.Samples, scenario.Interval, scenario.Extended), true);
        var result = ElmLive.Review(trace, true);
        var passed = Matches(scenario, result, link.Commands, link.Closed);
        return new(name, result, link.Commands.ToArray(), passed);
    }

    internal static bool Matches(Scenario scenario, ElmLiveResult result, IReadOnlyList<string> commands, int closed)
    {
        return closed == 1 && result.State == scenario.Expected && result.CompleteSamples == scenario.Frames &&
            (result.Recording == null || result.Recording.Source == ElmLive.SimulationSource) &&
            commands.Count(c => c == "0100") == 1 && commands.All(c => c.StartsWith("AT") || c.StartsWith("01"));
    }

    // Answers for a 2.0 TDI-like engine; values are invented and only exercise the decoder.
    internal sealed class Link(Scenario scenario) : IElmLiveLink
    {
        private Queue<byte> _bytes = new();
        private int _sample = -1;
        public List<string> Commands { get; } = [];
        public int Closed { get; private set; }
        public long Milliseconds { get; private set; }
        public void Open() { }
        public void Close() { Closed++; if (scenario.Id == "close") throw new IOException(); }
        public void Wait() => Milliseconds += 10;
        public int ReadAvailableByte() => _bytes.TryDequeue(out var b) ? b : -1;
        public void Send(ElmRequest request) => Reply(request == ElmRequest.Identify ? "ATI" : "ATRV");
        public void Send(ElmFaultStep step) => Reply(ElmFaults.Command(step));
        public void SendPid(byte pid) => Reply(ElmLive.PidCommand(pid));

        private void Reply(string command)
        {
            Commands.Add(command);
            if (command == "0104") _sample++;
            string response = command switch
            {
                "ATI" => "ELM327 v1.3a",
                "ATRV" => scenario.Id == "low-voltage" && Commands.Count > 2 ? "11.6V" : "12.48V",
                "ATDPN" => "6",
                "0100" when scenario.Extended => "7E8 06 41 00 1F BB 80 01",
                "0120" when scenario.Extended => "7E8 06 41 20 20 18 20 01",
                "0140" when scenario.Extended => "7E8 06 41 40 44 00 00 14",
                "0100" => scenario.Id switch
                {
                    "no-route" => "NO DATA",
                    "nothing-supported" => "7E8 06 41 00 80 00 00 00",
                    "no-page20" => "7E8 06 41 00 1E 3B 80 00",
                    _ => "7E8 06 41 00 1E 3B 80 01"
                },
                "0120" => "7E8 06 41 20 00 00 00 01",
                "0140" => scenario.Id == "no-voltage-pid" ? "7E8 06 41 40 00 00 00 00" : "7E8 06 41 40 40 00 00 00",
                _ when command.StartsWith("01") => Value(command),
                _ => "OK"
            };
            if (response.Length > 0) _bytes = new Queue<byte>(Encoding.ASCII.GetBytes(command + "\r\n" + response + "\r\r>"));
        }

        internal string Value(string command)
        {
            if (scenario.Id == "drop-out" && _sample >= 2) return "NO DATA";
            if (scenario.Id == "timeout" && _sample >= 1) return "";
            if (scenario.Id == "wrong-pid") return "7E8 03 41 0D 00";
            double minutes = _sample * scenario.Interval / 60.0;
            int coolant = scenario.Id switch
            {
                "cold-start" => 15 + _sample / 3,
                "thermostat-ok" => minutes < 25 ? (int)(8 + 3.2 * minutes) : 87 + _sample % 3,
                "thermostat-open" or "thermostat-open-oil" => (int)Math.Round(8 + 54 * (1 - Math.Exp(-minutes / 6))),
                "sensor-open" => -40,
                "overheat" => (int)(95 + 2 * minutes),
                _ => 88
            };
            int iat = scenario.Id is "thermostat-ok" or "thermostat-open" or "thermostat-open-oil" or "sensor-open" ? 8 : 20;
            int oil = scenario.Id == "thermostat-open-oil" ? (int)Math.Round(8 + 77 * (1 - Math.Exp(-minutes / 9))) : 92;
            bool lean = scenario.Id == "mixture-lean";
            bool drive = scenario.Id is "drive-boost-ok" or "drive-boost-low" or "airflow-low";
            if (drive)
            {
                // 90 % load, 3000 1/min, 100 km/h, intake 30 °C, EGR closed.
                string drivenAnswer = command switch
                {
                    "0104" => "7E8 03 41 04 E6",
                    "010B" => scenario.Id == "drive-boost-low" ? "7E8 03 41 0B 6E" : "7E8 03 41 0B E6",
                    "010C" => "7E8 04 41 0C 2E E0",
                    "010D" => "7E8 03 41 0D 64",
                    "010F" => "7E8 03 41 0F 46",
                    "0110" => scenario.Id switch { "drive-boost-low" => "7E8 04 41 10 14 FA", "airflow-low" => "7E8 04 41 10 13 88", _ => "7E8 04 41 10 2B C0" },
                    "012C" => "7E8 03 41 2C 00",
                    "012D" => "7E8 03 41 2D 80",
                    "015E" => "7E8 04 41 5E 01 18",   // 14 l/h
                    _ => ""
                };
                if (drivenAnswer.Length > 0) return drivenAnswer;
            }
            return command switch
            {
                "0104" => "7E8 03 41 04 33",
                "0105" => $"7E8 03 41 05 {coolant + 40:X2}",
                "010B" => "7E8 03 41 0B 65",
                "010C" => "7E8 04 41 0C 0C 80",
                "010D" => "7E8 03 41 0D 00",
                "010F" => $"7E8 03 41 0F {iat + 40:X2}",
                "0110" => "7E8 04 41 10 04 4C",
                "0142" => "7E8 04 41 42 37 3C",
                "0106" => lean ? "7E8 03 41 06 8A" : "7E8 03 41 06 81",
                "0107" => lean ? "7E8 03 41 07 92" : "7E8 03 41 07 83",
                "0108" => "7E8 03 41 08 80",
                "0109" => lean ? "7E8 03 41 09 83" : "7E8 03 41 09 82",
                "0123" => "7E8 04 41 23 0B B8",
                "012C" => "7E8 03 41 2C 4D",
                "012D" => "7E8 03 41 2D 7A",
                "0133" => "7E8 03 41 33 62",
                "0146" => $"7E8 03 41 46 {iat + 40:X2}",
                "015C" => $"7E8 03 41 5C {oil + 40:X2}",
                "015E" => "7E8 04 41 5E 00 10",       // 0.8 l/h
                _ => "NO DATA"
            };
        }
    }
}
