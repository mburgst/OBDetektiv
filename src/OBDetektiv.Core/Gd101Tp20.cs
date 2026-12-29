namespace OBDetektiv.Core;

// Comparative observations only. No transmit address, adapter handle or callable transport.
public sealed record Tp20Target(string Address, string Module, string Comparison, string Evidence)
{
    public string Candidate => "KWP2000 CI / VW TP 2.0";
    public string AdapterPath => "GD101 · J2534 CAN · 11 bit · 500 kbit/s · PASS_FILTER";
    // Text only. The session has no access to a list of candidate routes.
    public string ComparisonOnly => Address switch {
        "19" => "Passat CC 2009 J533 · TP 1F, Aufbauantwort 21F, 1A 9B als erster Dienst. Keine Audi-Zuordnung.",
        "03" => "Fremder Gateway-Datensatz · Paar 03 / 03. TP-Ziel 03 ist eine Hypothese.",
        "16" => "Fremder Gateway-Datensatz · Paar 16 / 2A. TP-Ziel 2A ist eine Hypothese.",
        _ => "Kein Vergleich."
    };
    public string Q5Destination => "unverified";
    public string Q5IdentityRequest => "unverified";
    public string[] Missing => ["vehicle-protocol", "tp-destination", "default-session-identity-option",
        "gd101-raw-can", "stationary-approval"];
    public bool LiveAllowed => false;
}

public sealed record Tp20Frame(int ElapsedUs, string Direction, int CanId, string Hex);
public sealed record Tp20Capture(string Schema, string Source, string VehicleAlias, DateTimeOffset CapturedAt,
    string Address, string? RouteEvidence, int? Destination, decimal? Voltage, string Transport,
    Tp20Frame[] Frames, bool Closed);
public sealed record Tp20Report(string Source, string VehicleAlias, DateTimeOffset CapturedAt, string Address,
    string? RouteEvidence, int? Destination, decimal? Voltage, string State, string Detail, int FramesChecked,
    int? SetupReplyId, int? TesterRx, int? TesterTx, KwpEvidence? Reply, bool Disconnected, bool Closed)
{
    public string Schema => "autodiag.gd101-tp20-report.v1";
    public bool LiveAllowed => false;
    public bool Complete => State == "positive-option-unverified" && Disconnected && Closed;
    public string Limit => "Offline · Ein vollständiger Dialog bestätigt weder Steuergerät noch Teilenummer, Software oder Diagnoseweg.";
}

public static class Gd101Tp20
{
    public const string Schema = "autodiag.gd101-tp20.v1";
    public const string Transport = "j2534-can11-500000";
    public static Tp20Target[] Plan() => [
        new("19","Gateway J533","8T0 907 468 T · H09 0105","matching-comparison"),
        new("03","ABS / ESP J104","8R0 907 379 M · H06 0020","different-variant-BA"),
        new("16","Lenksäule J527","8K0 953 568 F · H16 0014","matching-comparison")
    ];

    public static Tp20Report Load(string path) => Parse(ReferenceScans.ReadText(path));
    public static Tp20Report Parse(string text) => Review(Gd101Identity.ReadCapture<Tp20Capture>(text));
    public static Tp20Report Review(Tp20Capture c)
    {
        Validate(c);
        return new Replay(c.Frames).Run(c);
    }

    internal static void Validate(Tp20Capture c)
    {
        static bool Label(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s.Length <= max &&
            s == s.Trim() && !s.Any(char.IsControl);
        if (c is null || c.Schema != Schema || c.Source is not ("simulation" or "manual-unverified") ||
            !Label(c.VehicleAlias,64) || c.CapturedAt == default || c.CapturedAt > DateTimeOffset.UtcNow.AddMinutes(5) ||
            c.Address is not ("19" or "03" or "16") || c.Destination is < 1 or > 255 ||
            (c.RouteEvidence != null && !Label(c.RouteEvidence,160)) || c.Transport != Transport)
            throw new InvalidDataException("Ungültige TP-2.0-Aufnahme.");
        ValidateFrames(c.Frames);
    }

    internal static void ValidateFrames(Tp20Frame[] frames,bool untimed=false)
    {
        if (frames is not {Length: <= 128}) throw new InvalidDataException("Ungültige Frameanzahl.");
        int last = -1;
        foreach (var f in frames)
        {
            if (f == null || (untimed ? f.ElapsedUs!=-1 : f.ElapsedUs<0 || f.ElapsedUs<last || f.ElapsedUs>5_000_000) ||
                f.Direction is not ("tx" or "rx") || f.CanId is < 1 or > 0x7FF)
                throw new InvalidDataException("Zeit, Richtung oder CAN-Kennung ungültig.");
            DiagnosticHex.Parse(f.Hex,8);
            last = f.ElapsedUs;
        }
    }

    internal sealed class Stop(string state,string message) : Exception(message)
    {
        public string State => state;
    }

    // Both file readers share channel, sequence and timing validation. No I/O.
    internal sealed class Replay(Tp20Frame[] frames)
    {
        private int index;
        private int? setup, rx, tx;
        private bool disconnected;
        private KwpEvidence? reply;
        private int Time => frames[index-1].ElapsedUs;

        private byte[] Next(string direction, int id)
        {
            if (index >= frames.Length) throw new Stop("incomplete","Aufzeichnung endet vorzeitig.");
            var f = frames[index];
            if (f.Direction != direction || f.CanId != id)
                throw new Stop("wrong-channel",$"Frame {index+1} erwartet {direction} auf 0x{id:X3}.");
            index++;
            return DiagnosticHex.Parse(f.Hex,8);
        }

        internal int Checked => index;
        internal bool AtEnd => index==frames.Length;
        private int nextRx, nextTx;
        private Timing tester, ecu;
        private byte[] parameters=[];

        internal void Begin(int dest)
        {
            ReadOnlySpan<byte> request = Next("tx",0x200);
            if (request is not [_,0xC0,0,0x10,_,<=7,1] || request[0] != dest)
                throw new Stop("invalid-setup","Ziel, Anwendung oder Kanalwunsch unpassend.");
            setup = 0x200 + dest;
            ReadOnlySpan<byte> answer = Next("rx",setup.Value);
            if (answer is [0,>=0xD6 and <=0xD8,..])
                throw new Stop("setup-rejected",$"Kanalaufbau abgelehnt · {answer[1]:X2}.");
            if (answer is not [0,0xD0,_,<=7,_,<=7,1] || request[4]!=answer[2] || request[5]!=answer[3])
                throw new Stop("invalid-setup","Kanalzuordnung nicht bestätigt.");
            int receive = answer[2] | answer[3]<<8, send = answer[4] | answer[5]<<8;
            if (receive == send || receive is 0 or 0x200 || send is 0 or 0x200 || receive == setup || send == setup)
                throw new Stop("invalid-setup","Überlappende oder leere CAN-Kennung.");
            rx = receive;
            tx = send;
            tester = Parameters(Next("tx",send),0xA0);
            parameters = Next("rx",receive);
            ecu = Parameters(parameters,0xA1);
        }

        private bool NextIs(byte op) => !AtEnd && DiagnosticHex.Parse(frames[index].Hex,8) is [var first] && first==op;

        internal bool AtDisconnect => NextIs(0xA8);

        internal void CheckKeepalive()
        {
            if (!NextIs(0xA3)) return;
            Next("tx",tx!.Value);
            if (!Next("rx",rx!.Value).SequenceEqual(parameters))
                throw new Stop("changed-parameters","Kanalparameter nach A3 abweichend.");
        }

        internal KwpEvidence ReadIdentity(byte option)
        {
            int send=tx!.Value, receive=rx!.Value;
            ReadOnlySpan<byte> req=Next("tx",send);
            if (req is not [_,0,2,0x1A,_] || req[0]!=(0x10|nextTx) || req[4]!=option)
                throw new Stop("wrong-command","Unerwartete Identitätsanfrage oder unpassende Sequenz.");
            nextTx=(nextTx+1)&15;
            Ack("rx",receive,nextTx,tester.T1);
            return ReadResponse(receive,send,option);
        }

        internal void Close()
        {
            if (Next("tx",tx!.Value).AsSpan() is not [0xA8] || Next("rx",rx!.Value).AsSpan() is not [0xA8])
                throw new Stop("disconnect-failed","Kanalabschluss nicht bestätigt.");
            disconnected = true;
        }

        public Tp20Report Run(Tp20Capture c)
        {
            Tp20Report Result(string state, string detail) =>
                new(c.Source,c.VehicleAlias,c.CapturedAt,c.Address,c.RouteEvidence,c.Destination,c.Voltage,
                    state,detail,index,setup,rx,tx,reply,disconnected,c.Closed);

            if (c.Destination is not int dest || c.RouteEvidence == null)
                return Result("route-open","TP-Ziel oder Herkunft der Zuordnung fehlt.");
            if (c.Voltage is null) return Result("supply-open","Spannungswert fehlt.");
            if (c.Voltage is < 11.8m or > 15.5m) return Result("voltage-out-of-range","Spannung außerhalb des Prüfbereichs.");
            try
            {
                Begin(dest);
                reply=ReadIdentity(0x9B);
                Close();
                if (!AtEnd) return Result("extra-frames","Weitere Frames außerhalb des Einzeldialogs.");
                if (!c.Closed) return Result("close-failed","Treiberabschluss nicht bestätigt.");
                return reply!.Outcome switch {
                    "positive-option-unverified" => Result(reply.Outcome,"KWP-Antwort vollständig. Identitätsformat und Option ungeprüft."),
                    "negative" => Result(reply.Outcome,$"KWP-Ablehnung · NRC {reply.NegativeCode:X2}."),
                    "pending" => Result(reply.Outcome,"Antwort ausstehend. Kein Wiederholungsversuch."),
                    _ => Result(reply.Outcome,"Keine verwertbare KWP-Identitätsantwort.")
                };
            }
            catch (Stop stop) { return Result(stop.State,stop.Message); }
        }

        private readonly record struct Timing(int Block, int T1, int T3);
        private static Timing Parameters(ReadOnlySpan<byte> b, byte op)
        {
            static int Us(int n) => (n & 63) * ((n >> 6) switch { 0=>100, 1=>1000, 2=>10000, _=>100000 });
            if (b is not [_,>=1 and <=15,_,0xFF,_,0xFF] || b[0]!=op || Us(b[2]) <= 4*Us(b[4]))
                throw new Stop("parameters","Kanalparameter außerhalb des unterstützten Prüfprofils.");
            return new(b[1],Us(b[2]),Us(b[4]));
        }

        private void Ack(string direction,int id,int sequence,int deadline)
        {
            int start = Time;
            var ack = Next(direction,id);
            if (start>=0 && Time-start > deadline) throw new Stop("ack-timeout","Bestätigung nach T1.");
            if (ack.Length != 1 || ack[0] != (0xB0 | sequence))
                throw new Stop("invalid-ack","OK-Bestätigung oder Folgesequenz fehlt.");
        }

        private KwpEvidence ReadResponse(int receive, int send, byte option)
        {
            var data = new List<string>();
            int block = 0, previous = -1;
            while (true)
            {
                var bytes = Next("rx",receive);
                if (previous >= 0 && Time-previous < tester.T3)
                    throw new Stop("gap","Mindestabstand T3 unterschritten.");
                previous = Time;
                int op = bytes[0] >> 4;
                if (op > 3 || (bytes[0]&15) != nextRx)
                    throw new Stop("sequence-error","Unerwartete Sequenz oder Steuerframe.");
                nextRx=(nextRx+1)&15;
                data.Add(Convert.ToHexString(bytes));
                if (++block >= tester.Block && op >= 2)
                    throw new Stop("block-error","Blockgrenze ohne Bestätigungsanforderung.");
                if (op < 2)
                {
                    Ack("tx",send,nextRx,ecu.T1);
                    block = 0;
                }
                if ((op & 1) != 0) break;
            }
            var assembled = Tp20Offline.Decode(string.Join('\n',data));
            if (assembled.PayloadHex == null) throw new Stop(assembled.Outcome,assembled.Detail);
            return KwpOffline.Decode("identity",option,assembled.PayloadHex);
        }
    }
}
