using System.Text;

namespace OBDetektiv.Core;

public sealed record ElmLiveTrial(string Scenario, ElmLiveResult Result, string[] Commands, bool Passed);

// Synthetic ELM327 counterpart for the live-value path. It answers on the wire level, so the same
// decoder, stop rules and supervisor review run as with the real adapter.
public static class ElmLiveLab
{
    private sealed record Scenario(string Id, string Description, string Expected, int Frames, int Samples = 5);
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
        new("close", "Port lässt sich nicht bestätigt schließen", "close-failed", 0)
    ];

    public static IEnumerable<(string Id, string Description)> Scenarios => Cases.Select(c => (c.Id, c.Description));
    public static IEnumerable<string> Names => Cases.Select(c => c.Id);

    public static ElmLiveTrial Run(string name)
    {
        var scenario = Cases.SingleOrDefault(c => c.Id == name) ?? throw new ArgumentException("Unbekannter ELM-Messwerttest.");
        var link = new Link(scenario);
        var trace = ElmLive.Run(link, "DEMO", new(scenario.Samples, 1), true);
        var result = ElmLive.Review(trace, true);
        bool passed = link.Closed == 1 && result.State == scenario.Expected && result.CompleteSamples == scenario.Frames &&
            (result.Recording == null || result.Recording.Source == ElmLive.SimulationSource) &&
            link.Commands.Count(c => c == "0100") == 1 && link.Commands.All(c => c.StartsWith("AT") || c.StartsWith("01"));
        return new(name, result, link.Commands.ToArray(), passed);
    }

    // Answers for a 2.0 TDI-like engine; values are invented and only exercise the decoder.
    private sealed class Link(Scenario scenario) : IElmLiveLink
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

        private string Value(string command)
        {
            if (scenario.Id == "drop-out" && _sample >= 2) return "NO DATA";
            if (scenario.Id == "timeout" && _sample >= 1) return "";
            if (scenario.Id == "wrong-pid") return "7E8 03 41 0D 00";
            int coolant = scenario.Id == "cold-start" ? 15 + _sample / 3 : 88;
            return command switch
            {
                "0104" => "7E8 03 41 04 33",
                "0105" => $"7E8 03 41 05 {coolant + 40:X2}",
                "010B" => "7E8 03 41 0B 65",
                "010C" => "7E8 04 41 0C 0C 80",
                "010D" => "7E8 03 41 0D 00",
                "010F" => "7E8 03 41 0F 3C",
                "0110" => "7E8 04 41 10 04 4C",
                "0142" => "7E8 04 41 42 37 3C",
                _ => "NO DATA"
            };
        }
    }
}
