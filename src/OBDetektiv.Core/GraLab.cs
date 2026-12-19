namespace OBDetektiv.Core;

public static class GraLab
{
    public static readonly IReadOnlyList<(string Id, string Label)> Scenarios = Array.AsReadOnly(new[]
    {
        ("transfer", "SET nur an der Lenksäule"),
        ("brake", "Bremskanäle weichen ab"),
        ("expected", "Alle erfassten Verläufe wie erwartet"),
        ("timeout", "SET ohne mittlere Antwort"),
        ("mismatch", "Motor mit anderem Softwarestand"),
        ("identity", "Nur Identifikation"),
        ("pending", "Teilenummer ohne finale Antwort"),
        ("column", "SET nur im Motorsteuergerät"),
        ("brake-gap", "Bremskanäle weichen ab, letzte Phase fehlt")
    });

    public static (GraCapture Capture, DefinitionCatalog Catalog) Example(string id)
    {
        if (!Scenarios.Any(s => s.Id == id)) throw new ArgumentException("Unbekanntes GRA-Szenario.");
        var defs = new List<SignalDefinition>();
        var seq = new List<GraSequence>();
        var modules = new List<GraModule>();
        foreach (var address in new[]{"01","16"})
        {
            bool motor = address == "01";
            var responder = motor ? "101" : "102";
            var part = motor ? "DEMO-M" : "DEMO-L";
            var ecu = new EcuFingerprint(address, part, "0001", "synthetic");
            modules.Add(new(address, responder,
                new(responder, motor && id == "pending" ? "7F2278" : "62F187" + Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(part))),
                null, new(responder, motor && id == "mismatch" ? "62F18930303032" : "62F18930303031")));
            GraBinding Bind(string step, int bit, bool high = true)
            {
                string key = address + "." + (step == "off" ? "on" : step);
                if (step != "off")
                    defs.Add(new(key, step, "bit", ecu, "AB", 2, 1, 1, "big", false, 1, 0,
                        bit, "OBDetektiv · synthetisches Beispiel ohne Fahrzeugbezug", "synthetic"));
                return new(step, key, high);
            }
            void Record(GraBinding[] bindings, int before, int during, int after)
            {
                int start = seq.Count * 2000;
                GraPhase Sample(int time, int value) => new(start + time, "reply", new(responder, $"AB{value:X2}"));
                seq.Add(new(address, bindings, [Sample(0,before),
                    motor && id == "timeout" && bindings[0].Step == "set" ? new(start+500,"timeout",null) : Sample(500,during),
                    id == "brake-gap" && bindings.Length == 2 ? new(start+1000,"timeout",null) : Sample(1000,after)]));
            }
            if (motor) Record([Bind("brake-light",0),Bind("brake-pedal",1,false)], 2, id is "brake" or "brake-gap" ? 3 : 1, 2);
            Record([Bind("on",2)], 2, 6, 6);
            bool flatSet = motor ? id == "transfer" : id == "column";
            Record([Bind("set",3)], 6, flatSet ? 6 : 14, 6);
            Record([Bind("resume",4)], 6, 22, 6);
            Record([Bind("cancel",5)], 6, 38, 6);
            Record([Bind("off",2)], 6, 2, 2);
        }
        return (new("autodiag.gra-capture.v1","simulation",null,modules.ToArray(),id == "identity" ? [] : seq.ToArray()),
            new("autodiag.definitions.v1",defs));
    }

    public static GraReview Run(string id)
    {
        var example = Example(id);
        return GraRecording.Review(example.Capture, id == "identity" ? null : example.Catalog);
    }

    public static bool Passed(string id, GraReview result)
    {
        var engine = result.Identities.Single(x => x.Module == "01");
        var set = result.Tracks.SingleOrDefault(r => r.Signal is {Step:"set",Channel:"01"});
        return result.Source == "simulation" && id switch
        {
            "identity" => engine.Match == "no-catalog" && result.Tracks.Length == 0,
            "pending" => engine.Part.Quality == "pending" && engine.Candidate == null && set?.State == "missing",
            "mismatch" => engine.Match == "identity-mismatch" && set?.Points.All(p => p.Active == null) == true,
            "timeout" => set?.State == "missing" && set.Points[1].Quality == "timeout",
            "expected" => result.Tracks.Length == 12 && result.Tracks.All(r => r.State == "expected") && result.BrakeComparison == "agree",
            "brake" => result.BrakeComparison == "disagree" && result.Tracks.Single(x => x.Signal.Step == "brake-pedal").State == "unchanged",
            "brake-gap" => result.BrakeComparison == "incomplete" && result.BrakeDifferences is ["during"] &&
                result.NextCheck.Contains("während der Betätigung") && result.Tracks[0].Points[2] is { Quality:"timeout", Active:null },
            "column" => set?.State == "expected" && result.NextCheck.Contains("Lenksäule 16") &&
                result.Tracks.Any(r => r.Signal is { Step:"set", Channel:"16" } && r.State == "unchanged"),
            "transfer" => set?.State == "unchanged" && result.Tracks.Any(r => r.Signal is { Step:"set", Channel:"16" } && r.State == "expected"),
            _ => false
        };
    }
}
