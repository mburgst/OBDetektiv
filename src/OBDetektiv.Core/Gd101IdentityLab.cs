namespace OBDetektiv.Core;

// Independent synthetic ELM transcripts. The identifiers have no relationship to Audi routing.
public static class Gd101IdentityLab
{
    public static Gd101IdCapture Sample(string address,string scenario = "ok")
    {
        var (tx,rx,letter,version) = address switch {
            "19" => ("503","513","47","31"),
            "03" => ("501","511","41","32"),
            "16" => ("502","512","4C","33"),
            _ => throw new ArgumentException("Nur 19, 03 oder 16.")
        };
        var exchanges = new List<IdExchange>();
        void Add(string command,string body)
        {
            exchanges.Add(new(command,command+"\r"+body+"\r\r>",1800+exchanges.Count*600,50));
        }
        Add("ATI","ELM327 v1.3a");
        Add("ATRV","12.50V");
        foreach (var command in new[] { "ATD","ATM0","ATTP6","ATDPN","ATCAF1","ATFCSM0","ATCFC1","ATH1","ATSH"+tx,"ATCRA"+rx })
            Add(command,command == "ATDPN" ? "6" : "OK");
        Add("22F187",rx+" 10 09 62 F1 87 44 45 4D\r"+rx+" 21 4F 2D "+letter);
        Add("ATRV","12.45V");
        Add("22F189",rx+" 07 62 F1 89 30 30 30 "+version);
        var c = new Gd101IdCapture(Gd101Identity.Schema,"simulation","synthetischer-q5",
            new DateTimeOffset(2026,1,1,12,0,0,TimeSpan.Zero),address,"uds","elm-can11","Erfundener Testweg",
            tx,rx,"",exchanges.ToArray(),true);
        Gd101IdCapture End(int index,string response) {
            var sequence = c.Exchanges[..(index+1)];
            sequence[index] = sequence[index] with { Reply = response };
            return c with { Exchanges = sequence };
        }
        return scenario switch {
            "ok" => c,
            "no-route" => c with { RequestId=null, ResponseId=null, RouteEvidence=null, Exchanges=[] },
            "kwp" => c with { Protocol="kwp2000", Exchanges=[] },
            "wrong-id" => End(12,"599 04 62 F1 87 41\r>"),
            "silent" => End(12,""),
            "supply" => End(13,"11.79V\r>"),
            "negative" => End(14,rx+" 03 7F 22 22\r>"),
            "close" => c with { Closed=false },
            _ => throw new ArgumentException("Unbekanntes Szenario für die Erstidentifikation.")
        };
    }

    public static Gd101IdReport Run(string address,string scenario = "ok") =>
        Gd101Identity.Review(Sample(address,scenario));
}
