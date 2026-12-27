using OBDetektiv.Core;
using System.Text.Json;

internal static class GatewayTraceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Test(bool ok,string name)=>check(ok,"Gateway trace "+name);
        using var stream=typeof(GatewayTraceChecks).Assembly.GetManifestResourceStream("gateway-trace.json")!;
        using var reader=new StreamReader(stream);
        var text=reader.ReadToEnd();
        var c=JsonSerializer.Deserialize<GatewayTraceCapture>(text,ReportJson.Options)!;
        var frames=c.Frames;
        var r=Tp20GatewayTrace.Parse(text);
        Test(r is {Source:"simulation",CapturedAt:null,State:"pattern-unverified",FramesChecked:55,ChannelClosed:true,
            PartCandidate:"DEMO0000019",VersionCandidate:"0019",Comparison:"other-part",LiveAllowed:false,RouteConfirmed:false},
            "complete record and identity with unknown time");
        Test(r.ObservedTarget=="68" && r.SetupAnswer=="268" && r.Pairs.Select(x=>x.CandidateHex).SequenceEqual(["52","65","68"]),
            "independent setup matches pair 19");
        Test(r.Services.Select(s=>s.Request).SequenceEqual(["1A 9F","1A 9B","1A 91"]) &&
            r.Services.Select(s=>s.Bytes).SequenceEqual([152,48,17]),"three consecutive responses");
        var manual=c with {CapturedAt=DateTimeOffset.UnixEpoch.AddDays(1),Source="manual-unverified"};
        var external=Tp20GatewayTrace.Parse(ReportJson.Serialize(manual));
        Test(external.Source==manual.Source && external.CapturedAt==manual.CapturedAt &&
            external.Origin==manual.Origin && !external.RouteConfirmed,"metadata retained");

        Tp20Frame[] Change(int i,string hex)
        {
            var copy=frames.ToArray();
            copy[i]=copy[i] with {Hex=hex};
            return copy;
        }
        GatewayTraceReport Read(Tp20Frame[] data)=>Tp20GatewayTrace.Inspect(c with {Frames=data});
        void Reject(Tp20Frame[] data,string state)
        {
            var result=Read(data);
            Test(result.State==state && !result.LiveAllowed && !result.RouteConfirmed && result.Pairs.Length==0 &&
                result.PartCandidate==null && result.ObservedTarget==null,state+" got "+result.State);
        }
        for (int i=0;i<frames.Length;i++)
            Reject(frames[..i],i==0 ? "missing-setup" : "incomplete");
        Reject(Change(4,"10 00 02 10 89"),"wrong-command");
        Reject(Change(4,"10 00 02 1A 9B"),"wrong-command");
        Reject(Change(6,"20 00 98 5A 9B 91 01 50"),"unsupported-format");
        Reject(Change(20,"0E 67 00 00 19 75 00 00"),"gateway-conflict");
        Reject(Change(20,"0E 67 00 00 19 52 00 00"),"ambiguous-record");
        Reject(Change(20,"0E 67 00 00 40 68 00 00"),"gateway-missing");
        Reject(Change(21,"BE"),"invalid-ack");
        Reject(Change(23,"21 00 1C 6B 00 00 1D 6C"),"sequence-error");
        Reject(Change(29,"B7"),"invalid-ack");
        Reject(Change(31,"A1 04 8A FF 0A FF"),"changed-parameters");
        Reject(Change(32,"10 00 02 1A 9B"),"wrong-command");
        Reject(Change(33,"B1"),"invalid-ack");
        Reject(Change(34,"20 00 30 5A 9B 44 45 4D"),"sequence-error");
        Reject([..frames[..34],frames[34] with {CanId=0x301},..frames[35..]],"wrong-channel");
        Reject(Change(45,"12 00 02 1A 9F"),"wrong-command");
        Reject(Change(47,"2E 00 11 5A 9B 01 02 03"),"unexpected-tail");
        Reject(Change(54,"A3"),"disconnect-failed");
        Reject([..frames,frames[^1]],"extra-frames");
        foreach (var (code,state) in new[]{("31","negative"),("78","pending")})
        {
            Tp20Frame[] negative=[..frames[..6],frames[6] with {Hex="10 00 03 7F 1A "+code},
                frames[7] with {Direction="tx",CanId=frames[4].CanId,Hex="B1"},..frames[^2..]];
            Reject(negative,state);
            Test(Read(negative).Services.Single().NegativeCode==Convert.ToInt32(code,16),"NRC "+code);

            var first = negative.ToArray();
            first[4] = first[4] with { Hex = "10 00 02 1A 9B" };
            var identity = Tp20GatewayTrace.Parse(ReportJson.Serialize(c with
                { Schema = Tp20GatewayTrace.FirstSchema, Frames = first }));
            Test(identity.State == state && identity.ChannelClosed && identity.PartCandidate == null &&
                identity.FirstService == "1A 9B" && !identity.RouteConfirmed, "identity first " + state);

            // Replace one reply with a terminal single-frame negative, retaining its receive sequence.
            foreach (var (index, pci, ack, service) in new[] { (34, "16", "B7", "1A 9B"), (47, "1E", "BF", "1A 91") })
            {
                Tp20Frame[] stopped = [..frames[..index], frames[index] with { Hex = pci + " 00 03 7F 1A " + code },
                    frames[index + 1] with { Direction = "tx", CanId = frames[4].CanId, Hex = ack }, ..frames[^2..]];
                Reject(stopped, state);
                var last = Read(stopped).Services[^1];
                Test(last.Request == service && last.NegativeCode == Convert.ToInt32(code, 16),
                    "later " + service + " retains " + state);
            }
        }
        Test(Read([..frames[..30],..frames[^2..]]) is {State:"record-only",PartCandidate:null,Pairs.Length:3},
            "no identity without second service");
        Test(Read([..frames[..30],..frames[32..43],..frames[^2..]]) is {State:"pattern-unverified",Services.Length:2},
            "two responses with no keepalive");
        Test(Read(Change(18,"2C 00 15 64 00 00 29 65")) is {State:"partial-pattern",Pairs.Length:2},
            "missing module stays open");
        Test(Read(Change(34,"26 00 30 5A 9B FF 00 00")) is {State:"opaque-identity",PartCandidate:null},
            "opaque record stays opaque");

        var match=Change(34,"26 00 30 5A 9B 38 54 30");
        match[35]=match[35] with {Hex="27 39 30 37 34 36 38 54"};
        match[36]=match[36] with {Hex="28 20 20 30 31 30 35 00"};
        Test(Read(match) is {Comparison:"same-part-version",LiveAllowed:false,RouteConfirmed:false},
            "matching comparison does not imply a verified route");
        match[36]=match[36] with {Hex="28 20 20 30 31 30 36 00"};
        Test(Read(match).Comparison=="other-version","version mismatch");

        foreach (var bad in new[]{text.Replace("simulation","verified"),text.Insert(1,"\"liveAllowed\":true,"),
            text.Insert(1,"\"ORIGIN\":\"other\","),text.Replace("\"capturedAt\": null,",""),
            text.Replace("null","\"2025-01-01T12:00:00\""),ReportJson.Serialize(c with {Frames=[..frames,..frames,..frames]}),
            ReportJson.Serialize(c with {Frames=Change(0,"001122334455667788")})})
        {
            bool refused=false;
            try { Tp20GatewayTrace.Parse(bad); } catch(InvalidDataException) { refused=true; }
            Test(refused,"strict import");
        }
    }
}
