namespace OBDetektiv.Core;

public sealed record GraDirectTrial(string Scenario, string[] SentFrames, GraDirectReport Report);

// Invented identifiers and application data for offline testing only.
// The examples make no claim about Audi routing, installed modules or code meanings.
public static class GraDirectLab
{
    // Closed, in-memory endpoint. Only this lab supplies the independent reply fixtures.
    internal sealed class VirtualModule(GraDirectCapture fixture)
    {
        private readonly List<string> _sent = [];
        public string[] Sent => _sent.ToArray();

        public GraCanExchange Exchange(string target, UdsReadOperation operation, GraCanExchange slot)
        {
            var bytes = UdsRead.Request(operation);
            var frame = $"{target} {bytes.Length:X2} " + string.Join(" ", bytes.Select(b => b.ToString("X2")));
            var index = _sent.Count;
            _sent.Add(frame);
            if (index >= fixture.Exchanges.Length || fixture.Exchanges[index].RequestFrame != frame)
                throw new InvalidDataException("Virtuelles Ziel lehnt Anfrage oder Reihenfolge ab.");
            return slot with { RequestFrame = frame, Replies = fixture.Exchanges[index].Replies };
        }
    }

    public static GraDirectTrial Run(string address, string scenario = "faults")
    {
        var fixture = Sample(address);
        var rx = fixture.ResponseId;
        switch (scenario)
        {
            case "faults": break;
            case "identity":
                fixture = fixture with { Scope = "identity", Exchanges = fixture.Exchanges[..2] };
                break;
            case "mismatch":
                fixture.Exchanges[1] = fixture.Exchanges[1] with { Replies = [new(42,[rx+" 07 62 F1 89 39 39 39 39"])] };
                break;
            case "supply":
                fixture.Exchanges[2] = fixture.Exchanges[2] with { Voltage = 11.79m };
                break;
            case "silent":
                fixture.Exchanges[0] = fixture.Exchanges[0] with { Replies = [] };
                break;
            case "negative":
                fixture.Exchanges[2] = fixture.Exchanges[2] with { Replies = [new(45,[rx+" 03 7F 19 22"])] };
                break;
            default: throw new ArgumentException("Unbekannter Offline-Test.");
        }
        var target = new VirtualModule(fixture);
        // The controller sees only time and supply until it issues the typed read.
        var plan = fixture with { Exchanges = fixture.Exchanges.Select(e => e with { RequestFrame = "-", Replies = [] }).ToArray() };
        var report = GraDirectRead.Execute(plan, target);
        return new(scenario, target.Sent, report);
    }

    public static GraDirectCapture Sample(string address)
    {
        if (address is not ("03" or "16")) throw new ArgumentException("Modul 03 oder 16 erwartet.");
        var abs = address == "03";
        var scan = GraModuleFaults.Demo().Reference with {
            Tool = "autodiag", CaptureContext = "Synthetische Einzelabfrage " + address,
            Modules = [new("19","responded","reported-present","DEMO-G","0001","uds"),
                       new(address,"responded","reported-present",abs ? "DEMO-A" : "DEMO-L",abs ? "0002" : "0003","uds")]
        };
        // Raw frames are independent fixtures, not generated from the decoder or command builder.
        string tx = abs ? "501" : "502", rx = abs ? "511" : "512";
        return new(GraDirectRead.Schema, scan, address, "faults", tx, rx, [
            new(0, 12.5m, tx+" 03 22 F1 87", [
                new(35, [rx+" 10 09 62 F1 87 44 45 4D",rx+" 21 4F 2D "+(abs ? "41" : "4C")])]),
            new(120, 12.5m, tx+" 03 22 F1 89", [
                new(42, [rx+" 07 62 F1 89 30 30 30 "+(abs ? "32" : "33")])]),
            new(240, 12.4m, tx+" 03 19 02 FF", abs
                ? [new(50,[rx+" 03 7F 19 78"]), new(180,[rx+" 10 0B 59 02 0F 12 34 56",rx+" 21 08 65 43 21 04 00 00"])]
                : [new(58,[rx+" 03 59 02 FF"])])
        ]);
    }
}
