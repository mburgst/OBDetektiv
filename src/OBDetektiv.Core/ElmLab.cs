using System.Text;

namespace OBDetektiv.Core;

public sealed record ElmScenario(string Id, string Label, string Expected, string Initial = "",
    string Identity = "ELM327 v1.3a\r\r>", string Voltage = "12.56V\r>");
public sealed record ElmLabRun(string Scenario, ElmReading Result, IReadOnlyList<string> Commands, bool Passed);

public static class ElmLab
{
    public static IReadOnlyList<ElmScenario> Scenarios { get; } =
    [
        new("low", "Niedrige Spannung · 11,79 V", "voltage-out-of-range", Voltage: "11.79V\r>"),
        new("normal", "Im Prüfbereich · 12,56 V", "within-development-limits"),
        new("echo", "Startmeldung und Befehlsecho", "within-development-limits",
            "ELM327 v1.3a\r\r>", "ATI\r\nELM327 v1.3a\r>", "ATRV\r12.6V\r>"),
        new("busy", "Port belegt", "port-unavailable"),
        new("pending", "Unklare Eingangsdaten", "unexpected-input", "11.79V\r>"),
        new("silent", "Keine Kennung", "identity-timeout", Identity: ""),
        new("partial", "Kennung ohne Abschluss", "identity-invalid", Identity: "ELM327 v1.3a\r"),
        new("missing", "Keine Spannungsantwort", "voltage-timeout", Voltage: ""),
        new("unsupported", "Spannung nicht unterstützt", "voltage-unsupported", Voltage: "?\r>"),
        new("invalid", "Widersprüchliche Werte", "voltage-invalid", Voltage: "11.9V\r13.2V\r>"),
        new("close", "Fehler beim Schließen", "within-development-limits")
    ];

    public static ElmLabRun Run(string id)
    {
        var scenario = Scenarios.SingleOrDefault(x => x.Id == id) ?? throw new ArgumentException("Unbekanntes ELM-Szenario.");
        var link = new VirtualLink(scenario);
        var reading = Elm327.Run(link, "DEMO", true);
        var passed = Matches(scenario, reading, link.Commands, link.CloseCount);
        return new(id, reading, link.Commands, passed);
    }

    internal static bool Matches(ElmScenario scenario, ElmReading reading, IReadOnlyList<string> commands, int closed)
    {
        string id = scenario.Id;
        string[] expected = id switch
        {
            "pending" or "busy" => [],
            "silent" or "partial" => ["ATI"],
            _ => ["ATI", "ATRV"]
        };
        return reading.State == scenario.Expected && reading.Closed == (id is not ("busy" or "close"))
            && commands.SequenceEqual(expected) && closed == (id == "busy" ? 0 : 1)
            && reading.Stop == (id is not ("normal" or "echo"));
    }

    private sealed class VirtualLink(ElmScenario scenario) : IElmLink
    {
        private Queue<byte> _bytes = new(Encoding.ASCII.GetBytes(scenario.Initial));
        public List<string> Commands { get; } = [];
        public int CloseCount { get; private set; }
        public long Milliseconds { get; private set; }
        public void Wait() => Milliseconds += 10;
        public int ReadAvailableByte() => _bytes.TryDequeue(out var b) ? b : -1;
        public void Open() { if (scenario.Id == "busy") throw new UnauthorizedAccessException(); }
        public void Close()
        {
            CloseCount++;
            if (scenario.Id == "close") throw new IOException();
        }
        public void Send(ElmRequest request)
        {
            bool identify = request == ElmRequest.Identify;
            Commands.Add(identify ? "ATI" : "ATRV");
            _bytes = new(Encoding.ASCII.GetBytes(identify ? scenario.Identity : scenario.Voltage));
        }
    }
}
