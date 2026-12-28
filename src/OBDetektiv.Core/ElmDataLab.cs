using System.Text;

namespace OBDetektiv.Core;

public sealed record ElmDataTrial(string Scenario, ElmDataResult Result, string[] Commands, bool Passed);

// Synthetic engine responder for the standard-data snapshot. Values are invented and only exercise
// planner, decoder and supervisor; they describe no real vehicle.
public static class ElmDataLab
{
    internal sealed record Scenario(string Id, string Description, string Expected);
    private static readonly Scenario[] Cases = [
        new("diesel", "Diesel ohne Fehler: alle Prüfungen fertig, Bordprüfungen bestanden, Kennungen lesbar", "ok"),
        new("recently-cleared", "Fehlerspeicher vor 12 km gelöscht, Prüfungen unvollständig", "ok"),
        new("mil-on", "Motorkontrollleuchte an, P0128 mit Freeze Frame", "ok"),
        new("mode06-fail", "AGR-Bordprüfung außerhalb der Grenzen, Aussetzer an Zylinder 3", "ok"),
        new("minimal", "Nur Grundwerte, Bordprüfungen und Kennungen ohne Antwort", "ok"),
        new("timeout", "Adapter verstummt mitten in den Messwerten", "timeout"),
        new("low-voltage", "Versorgung 11,6 V vor den Abfragen", "voltage-out-of-range"),
        new("no-route", "Keine Antwort auf 0100", "no-data"),
        new("close", "Port lässt sich nicht bestätigt schließen", "close-failed")
    ];

    public static IEnumerable<(string Id, string Description)> Scenarios => Cases.Select(c => (c.Id, c.Description));

    internal static Scenario FindScenario(string name) => Cases.SingleOrDefault(c => c.Id == name) ?? throw new ArgumentException("Unbekannter Fahrzeugdaten-Test.");

    public static ElmDataTrial Run(string name)
    {
        var scenario = FindScenario(name);
        var link = new Link(scenario.Id);
        var trace = ElmVehicleData.Run(link, "DEMO", true);
        var result = ElmVehicleData.Review(trace, true);
        var passed = Matches(scenario, result, link.Commands, link.Closed);
        return new(name, result, link.Commands.ToArray(), passed);
    }

    internal static bool Matches(Scenario scenario, ElmDataResult result, IReadOnlyList<string> commands, int closed)
    {
        return closed == 1 && result.State == scenario.Expected &&
            commands.Where(c => !c.StartsWith("AT", StringComparison.Ordinal)).All(c => c == "0100" || ElmVehicleData.Allowed(c)) &&
            !commands.Contains("0902") && (result.Data == null || result.Data.Source == ElmVehicleData.SimulationSource);
    }

    internal static string Bitmap(byte page, params int[] ids)
    {
        var b = new byte[4];
        foreach (var id in ids) if (id > page && id <= page + 32) b[(id - page - 1) / 8] |= (byte)(0x80 >> ((id - page - 1) % 8));
        return Convert.ToHexString(b);
    }

    // ISO-TP frames as the ELM shows them with headers on.
    private static string Can(string payloadHex)
    {
        var p = Convert.FromHexString(payloadHex);
        string F(IEnumerable<byte> bytes) => "7E8 " + string.Join(' ', bytes.Select(x => x.ToString("X2")));
        if (p.Length <= 7) return F(new[] { (byte)p.Length }.Concat(p));
        var rows = new List<string> { F(new byte[] { (byte)(0x10 | p.Length >> 8), (byte)p.Length }.Concat(p.Take(6))) };
        int seq = 1;
        for (int o = 6; o < p.Length; o += 7, seq++)
            rows.Add(F(new[] { (byte)(0x20 | seq & 15) }.Concat(p.Skip(o).Take(7)).Concat(Enumerable.Repeat((byte)0xAA, Math.Max(0, 7 - (p.Length - o))))));
        return string.Join("\r", rows);
    }

    private static string Ascii(string s, int len) => Convert.ToHexString(Encoding.ASCII.GetBytes(s.PadRight(len, '\0')[..len]));

    internal sealed class Link(string id) : IElmDataLink
    {
        private Queue<byte> _bytes = new();
        public List<string> Commands { get; } = [];
        public int Closed { get; private set; }
        public long Milliseconds { get; private set; }
        public void Open() { }
        public void Close() { Closed++; if (id == "close") throw new IOException(); }
        public void Wait() => Milliseconds += 10;
        public int ReadAvailableByte() => _bytes.TryDequeue(out var b) ? b : -1;
        public void Send(ElmRequest request) => Reply(request == ElmRequest.Identify ? "ATI" : "ATRV");
        public void Send(ElmFaultStep step) => Reply(ElmFaults.Command(step));
        public void SendCommand(string command) { if (!ElmVehicleData.Allowed(command)) throw new InvalidOperationException(); Reply(command); }

        private void Reply(string command)
        {
            Commands.Add(command);
            string response = command switch
            {
                "ATI" => "ELM327 v1.3a",
                "ATRV" => id == "low-voltage" && Commands.Count > 2 ? "11.6V" : "12.52V",
                "ATDPN" => "6",
                _ when command.StartsWith("AT", StringComparison.Ordinal) => "OK",
                _ when id == "no-route" => "NO DATA",
                _ when id == "timeout" && command == "010C" => "",
                _ => Answer(command) is { } hex ? Can(hex) : "NO DATA"
            };
            if (response.Length > 0) _bytes = new Queue<byte>(Encoding.ASCII.GetBytes(command + "\r\n" + response + "\r\r>"));
        }

        internal string? Answer(string c)
        {
            bool minimal = id == "minimal";
            int[] p0 = minimal ? [0x01, 0x04, 0x05, 0x0C, 0x0D, 0x0F] : [0x01, 0x02, 0x04, 0x05, 0x0B, 0x0C, 0x0D, 0x0F, 0x10, 0x11, 0x1C, 0x1F, 0x20];
            switch (c)
            {
                case "0100": return "4100" + Bitmap(0x00, p0);
                case "0120": return "4120" + Bitmap(0x20, 0x21, 0x23, 0x2C, 0x2D, 0x30, 0x31, 0x33, 0x40);
                case "0140": return "4140" + Bitmap(0x40, 0x42, 0x46, 0x49, 0x4D, 0x4E, 0x51, 0x60);
                case "0160": return "4160" + Bitmap(0x60, 0x7A);
                case "0101":
                    return id switch
                    {
                        "mil-on" => "410182" + "0C" + "E3" + "00",   // MIL on, 2 DTCs, diesel, all complete
                        "recently-cleared" => "410100" + "0C" + "E3" + "C2", // diesel, PM, EGR, NOx incomplete
                        _ => "410100" + "0C" + "E3" + "00"
                    };
                case "0102": return id == "mil-on" ? "41020128" : "41020000";
                case "0104": return "410433";
                case "0105": return "41055A";      // 50 °C
                case "010B": return "410B65";
                case "010C": return "410C0C80";
                case "010D": return "410D00";
                case "010F": return "410F30";
                case "0110": return "4110044C";
                case "0111": return "41110F";
                case "011C": return "411C06";
                case "011F": return "411F0258";
                case "0121": return id == "mil-on" ? "41210154" : "41210000";
                case "0123": return "41230FA0";  // 400 bar
                case "012C": return "412C40";
                case "012D": return "412D84";
                case "0130": return id == "recently-cleared" ? "413002" : "4130FF";
                case "0131": return id == "recently-cleared" ? "4131000C" : "41312A30";
                case "0133": return "413362";
                case "0142": return "41423156";
                case "0146": return "41462D";
                case "0149": return "414900";
                case "014D": return id == "mil-on" ? "414D00F0" : "414D0000";
                case "014E": return id == "recently-cleared" ? "414E0019" : "414EFFFF";
                case "0151": return "415104";
                case "017A": return "417A07" + "0123" + "4567" + "89AB";
                case "020000": return "420000" + Bitmap(0x00, 0x02, 0x04, 0x05, 0x0C, 0x0D);
                case "020200": return "4202000128";
                case "020400": return "42040099";
                case "020500": return "4205006E";   // 70 °C
                case "020C00": return "420C002000";  // 2048 rpm
                case "020D00": return "420D005F";    // 95 km/h
            }
            if (minimal) return null;
            switch (c)
            {
                case "0600": return "4600" + Bitmap(0x00, 0x20);
                case "0620": return "4620" + Bitmap(0x20, 0x31, 0x40);
                case "0640": return "4640" + Bitmap(0x40, 0x60);
                case "0660": return "4660" + Bitmap(0x60, 0x80);
                case "0680": return "4680" + Bitmap(0x80, 0x85, 0xA0);
                case "06A0": return "46A0" + Bitmap(0xA0, 0xA1, 0xA4, 0xB0);
                case "0631": return id == "mode06-fail" ? "4631" + "01" + "10" + "0190" + "0000" + "0150" : "4631" + "01" + "10" + "0100" + "0000" + "0150";
                case "0685": return "4685" + "01" + "18" + "0080" + "0000" + "0100";
                case "06A1": return "46A1" + "0B" + "24" + "0000" + "0000" + "0000";
                case "06A4": return "46A4" + "0B" + "24" + (id == "mode06-fail" ? "0011" : "0000") + "0000" + "0000";
                case "06B0": return "46B0" + "01" + "AF" + "FFF0" + "FF00" + "0010";
                case "0900": return "4900" + Bitmap(0x00, 0x02, 0x04, 0x06, 0x0A);
                case "0904": return "490401" + Ascii("DEMO-CALID-0001", 16);
                case "0906": return "490601" + "1A2B3C4D";
                case "090A": return "490A01" + Ascii("ECM-EngineControl", 20);
            }
            return null;
        }
    }
}
