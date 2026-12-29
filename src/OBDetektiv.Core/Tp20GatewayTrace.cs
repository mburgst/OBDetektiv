namespace OBDetektiv.Core;

// Normalized frames from one observed channel, never an acquisition plan.
public sealed record GatewayTraceCapture(string Schema,string Source,string Origin,string VehicleAlias,
    DateTimeOffset? CapturedAt,Tp20Frame[] Frames);
public sealed record GatewayFirstFrame(int? ElapsedUs,string Direction,int CanId,string Hex);
public sealed record GatewayFirstCapture(string Schema,string Source,string Origin,string VehicleAlias,
    DateTimeOffset? CapturedAt,GatewayFirstFrame[] Frames);
public sealed record GatewayService(string Request,string Outcome,int Bytes,int? NegativeCode);
public sealed record GatewayTraceReport(string Source,string Origin,string VehicleAlias,DateTimeOffset? CapturedAt,
    string State,string Detail,int FramesChecked,bool ChannelClosed,GatewayService[] Services,
    string? ObservedTarget,string? SetupAnswer,Tp20Pair[] Pairs,string? PartCandidate,string? VersionCandidate,
    string Comparison)
{
    public bool LiveAllowed => false;
    public bool RouteConfirmed => false;
    public bool TimingAvailable { get; init; } = true;
    public string? FirstService => Services.FirstOrDefault()?.Request;
    public string Limit => "Offline · Die Spur belegt weder Verbau noch Erreichbarkeit am eigenen Q5.";
}

public static class Tp20GatewayTrace
{
    public const string Schema="autodiag.tp20-gateway-trace.v1";
    public const string FirstSchema="autodiag.tp20-gateway-first.v1";
    public static GatewayTraceReport Load(string path)=>Parse(ReferenceScans.ReadText(path));
    public static GatewayTraceReport Parse(string text)
    {
        var c=Gd101Identity.ReadCapture<GatewayFirstCapture>(text,allowUnknownTime:true);
        if (c.Schema is not (Schema or FirstSchema) || c.Frames is not {Length: <=128} ||
            c.Frames.Any(f=>f==null || f.ElapsedUs<0))
            throw new InvalidDataException("Ungültiges Spurformat oder ungültige Framezeit.");
        bool first=c.Schema==FirstSchema;
        // A published table may omit timing altogether. Only the separate
        // first-service format allows explicit nulls. Never fabricate intervals.
        bool untimed=first && c.Frames.Length>0 && c.Frames.All(f=>f.ElapsedUs==null);
        if (!untimed && c.Frames.Any(f=>f.ElapsedUs==null))
            throw new InvalidDataException("Fehlende oder gemischte Framezeiten.");
        var frames=c.Frames.Select(f=>new Tp20Frame(f.ElapsedUs??-1,f.Direction,f.CanId,f.Hex)).ToArray();
        return InspectChannel(new(c.Schema,c.Source,c.Origin,c.VehicleAlias,c.CapturedAt,frames),first,untimed);
    }

    public static GatewayTraceReport Inspect(GatewayTraceCapture c)=>InspectChannel(c,false,false);

    private static GatewayTraceReport InspectChannel(GatewayTraceCapture c,bool first,bool untimed)
    {
        static bool Label(string? s,int max)=>!string.IsNullOrWhiteSpace(s) && s.Length<=max &&
            s==s.Trim() && !s.Any(char.IsControl);
        if (c==null || c.Schema!=(first?FirstSchema:Schema) || c.Source is not ("simulation" or "manual-unverified" or "published-unverified") ||
            !Label(c.VehicleAlias,64) || !Label(c.Origin,200) || c.CapturedAt==DateTimeOffset.MinValue ||
            c.CapturedAt>DateTimeOffset.UtcNow.AddMinutes(5))
            throw new InvalidDataException("Ungültige Quelle, Zeit oder Kennzeichnung der Gateway-Spur.");
        Gd101Tp20.ValidateFrames(c.Frames,untimed);
        var channel=new Gd101Tp20.Replay(c.Frames);
        var services=new List<GatewayService>();
        bool closed=false;
        GatewayTraceReport Result(string state,string detail,int? target=null,Tp20Pair[]? pairs=null,
            string? part=null,string? version=null,string comparison="unresolved") =>
            new(c.Source,c.Origin,c.VehicleAlias,c.CapturedAt,state,detail,channel.Checked,closed,services.ToArray(),
                target?.ToString("X2"),(target+0x200)?.ToString("X3"),pairs??[],part,version,comparison)
                { TimingAvailable=!untimed };

        var setup = c.Frames.Length == 0 ? Array.Empty<byte>() : DiagnosticHex.Parse(c.Frames[0].Hex, 8);
        if (setup.Length < 2 || setup[0] == 0 || setup[1] != 0xC0)
            return Result("missing-setup","Kein vollständiger Kanalaufbau ab dem ersten Frame.");
        int dest=setup[0];
        KwpEvidence Read(byte option)
        {
            var reply=channel.ReadIdentity(option);
            services.Add(new($"1A {option:X2}",reply.Outcome,reply.Raw.Length/2,reply.NegativeCode));
            return reply;
        }
        try
        {
            channel.Begin(dest);
            if (first)
            {
                var response=Read(0x9B);
                channel.Close();
                closed=true;
                if (!channel.AtEnd) return Result("extra-frames","Weitere Frames nach dem Kanalabschluss.");
                if (response.Outcome!="positive-option-unverified")
                    return Result(response.Outcome,"Keine positive Antwort auf die erste Anfrage 1A 9B.");
                return Compare(response,[],"identity-first","1A 9B war der erste und einzige Dienst im Kanal.");
            }
            var record=Read(0x9F);
            channel.CheckKeepalive();
            KwpEvidence? identity=null;
            if (!channel.AtDisconnect && record.Outcome=="positive-option-unverified")
            {
                identity=Read(0x9B);
                channel.CheckKeepalive();
                if (!channel.AtDisconnect && identity.Outcome=="positive-option-unverified")
                {
                    // Optional final record in the published comparison. Its contents stay opaque.
                    var tail=Read(0x91);
                    if (tail.Outcome!="positive-option-unverified")
                        return Result(tail.Outcome,"Keine positive Folgeantwort auf 1A 91.");
                    if (!tail.Raw.StartsWith("5A91",StringComparison.Ordinal))
                        return Result("unexpected-tail","Ungeklärte Folgeantwort. Keine Zuordnung übernommen.");
                    channel.CheckKeepalive();
                }
            }
            channel.Close();
            closed=true;
            if (!channel.AtEnd) return Result("extra-frames","Weitere Frames nach dem Kanalabschluss.");
            if (identity!=null && identity.Outcome!="positive-option-unverified")
                return Result(identity.Outcome,"Keine positive Folgeantwort auf 1A 9B.");
            var (state,pairs)=Tp20GatewayObservation.Decode(record);
            if (state is not ("pattern-unverified" or "partial-pattern"))
                return Result(state,"Keine eindeutige Auswertung der Antwort auf 1A 9F.");
            var own=pairs.SingleOrDefault(p=>p.Label=="19");
            if (own==null) return Result("gateway-missing","Im Antwortmuster fehlt das Paar für 19.");
            if (own.CandidateHex!=dest.ToString("X2"))
                return Result("gateway-conflict","Das Paar für 19 widerspricht dem beobachteten Kanalaufbau.");
            if (identity==null)
                return Result("record-only","Kanal und Paar 19 passen zusammen. 1A 9B fehlt.",dest,pairs);
            return Compare(identity,pairs,state,"Kanal und Paar 19 passen zusammen. Kennungsmuster aus demselben Kanal.");
        }
        catch (Gd101Tp20.Stop stop) { return Result(stop.State,stop.Message); }

        GatewayTraceReport Compare(KwpEvidence identity,Tp20Pair[] pairs,string state,string detail)
        {
            var (part,version)=Tp20Observation.IdentityPattern(identity);
            if (part==null)
                return Result("opaque-identity","Das Kennungsmuster lässt sich nicht vergleichen.",dest,pairs);
            var comparison=part!="8T0907468T" ? "other-part" :
                version!="0105" ? "other-version" : "same-part-version";
            return Result(state,detail,dest,pairs,part,version,comparison);
        }
    }
}
