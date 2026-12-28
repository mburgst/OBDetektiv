using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class Tp20AbiChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Test(bool ok,string label) => check(ok,"TP20 ABI "+label);
        Tp20CallbackChecks.Verify(check);
        var data=new byte[152];
        data[0]=0x5A; data[1]=0x9F; data[2]=0x91; data[^1]=0xFF;
        for(int i=0;i<37;i++)
        {
            data[3+i*4]=(byte)(i+1);
            data[4+i*4]=(byte)(0x50+i);
        }
        Tp20GatewayObservation Gateway(byte[] bytes)=>Tp20GatewayObservation.Parse(ReportJson.Serialize(
            new Tp20GatewayCapture(Tp20GatewayObservation.Schema,"simulation","lab",DateTimeOffset.UnixEpoch,
                "Erfundene Paare",Convert.ToHexString(bytes))));
        var g=Gateway(data);
        Test(!g.LiveAllowed && g.State=="pattern-unverified" && g.Pairs.SequenceEqual([
            new Tp20Pair("03","52",11),new Tp20Pair("16","65",87),new Tp20Pair("19","68",99)]),"hypothetical gateway pairs");
        Test(Gateway(data[..^1]).State=="unsupported-format" && Gateway([0x5A,0x9B]).Pairs.Length==0,"reject unrelated records");
        Test(Gateway([0x7F,0x1A,0x78]).State=="pending" && Gateway([0x7F,0x1A,0x31]).State=="negative","gateway negative versus pending");
        data[11]=0x60;
        Test(Gateway(data) is {State:"partial-pattern",Pairs.Length:2},"missing label stays missing");
        data[11]=0x03;
        data[12]=0;
        Test(Gateway(data) is {State:"unknown-target",Pairs.Length:0},"missing candidate");
        data[12]=data[4];
        Test(Gateway(data) is {State:"ambiguous-record",Pairs.Length:0},"no pairs after conflict");
        data[12]=0x52; data[11]=0x19;
        Test(Gateway(data).State=="ambiguous-record","duplicate label");
        foreach (var t in Gd101Tp20.Plan())
        {
            string id=t.Address;
            var input=Gd101Tp20Lab.LongSample(id);
            var unbound=input with {Destination=null,RouteEvidence=null,Source="manual-unverified"};
            var o=Tp20Observation.Parse(ReportJson.Serialize(unbound));
            Test(!t.LiveAllowed && t.Q5Destination=="unverified" && t.Q5IdentityRequest=="unverified",id+" no confirmed mapping");
            Test(o.ObservedTarget==$"{input.Destination:X2}" && o.SetupAnswer==$"{input.Frames[1].CanId:X3}" &&
                o.DeclaredDestination==null && o.Origin==null && !o.LiveAllowed && o.Source==unbound.Source &&
                o.ClaimedAddress==id && o.Service=="1A 9B" && o.CapturedAt==input.CapturedAt,id+" infer setup only offline");
            Test(o.State=="pattern-unverified" && o.PartCandidate=="DEMO00000"+id && o.VersionCandidate=="00"+id &&
                o.Dialogue?.Reply?.Raw.Length==96,id+" candidate fields");
            Test(Gd101Tp20.Review(unbound).State=="route-open",id+" review still requires declared route");
            Test(Tp20Observation.Inspect(input with {Destination=1}).State=="destination-conflict",id+" destination conflict");
            Test(Tp20Observation.Inspect(input with {Frames=input.Frames[1..]}).State=="missing-setup",id+" setup missing");
            Test(Tp20Observation.Inspect(Gd101Tp20Lab.Sample(id)) is { State:"opaque-record",PartCandidate:null },
                id+" short record stays opaque");
            var f=input.Frames;
            foreach (var invalid in new[]{input with {Frames=f[..^1]},input with {Closed=false},
                input with {Frames=[..f,f[^1]]},input with {Frames=[..f[..4],f[4] with {Hex="10 00 02 10 89"},..f[5..]]},
                input with {Voltage=11.79m},input with {Frames=[f[0],f[1] with {CanId=0x203},..f[2..]]}})
                Test(Tp20Observation.Inspect(invalid) is { ObservedTarget:null,Service:null,PartCandidate:null },
                    id+" rejected dialogue gives no candidates");
            var bad=f.ToArray();
            bad[6]=bad[6] with {Hex="20 00 30 5A 90 44 45 4D"};
            Test(Tp20Observation.Inspect(input with {Frames=bad}) is { State:"opaque-record",PartCandidate:null },
                id+" wrong option marker");
            bad[6]=bad[6] with {Hex="20 00 30 5A 9B FF 45 4D"};
            Test(Tp20Observation.Inspect(input with {Frames=bad}).PartCandidate==null,id+" reject binary part");
            var r=Tp20NativeLab.Run(id);
            Test(r.Complete && r.Source=="simulation" && r.MessageSize==4152 && r.Closed && !r.LiveAllowed &&
                r.SupplyMv.SequenceEqual([12500,12500]) && r.Observation?.PartCandidate==o.PartCandidate &&
                r.Sent==6 && r.Received==12,id+" native callbacks "+string.Join(",",r.Errors));
            Test(r.Calls.SequenceEqual(["open","voltage","connect","filter","write","read","stop-filter","switch",
                "write","read","voltage","write","read","read","read","read","read","write",
                "read","read","read","read","write","write","read","stop-filter","disconnect","close"]),
                id+" two filters, two block ACKs and cleanup");
        }
        foreach (var (fault,error,sent) in new (string,string,int)[] {
            ("open","open-0x00000007",0),("voltage","voltage-0x00000007",0),("connect","connect-0x00000007",0),
            ("filter","filter-0x00000007",0),("write","write-0x00000007",0),("write-count","write-count",1),
            ("read","read-0x00000007",1),("read-count","read-count",1),("timeout","timeout",1),("late","deadline",1),
            ("echo","invalid-envelope",1),("iso","invalid-envelope",1),("wrong-id","invalid-envelope",1),
            ("setup","setup-rejected",1),("stop-filter","stop-filter-0x00000007",1),("switch","switch-0x00000007",1),
            ("drop","voltage-out-of-range",2),("ack","invalid-ack",3),("sequence","sequence-error",3),
            ("disconnect","disconnect-0x00000007",6),("close","close-0x00000007",6)})
        {
            var r=Tp20NativeLab.Run("19",fault);
            Test(!r.Complete && !r.LiveAllowed && r.Observation==null && r.Errors.SequenceEqual([error]) &&
                r.Sent==sent && r.Closed==(fault is not ("open" or "close")),fault+" bounded stop");
            Test(r.Calls.Count(s=>s=="open")==1 && r.Calls.Count(s=>s=="close")== (fault=="open" ? 0 : 1) &&
                r.Calls.Count(s=>s=="disconnect")== (fault is "open" or "voltage" or "connect" ? 0 : 1) &&
                r.Calls.Count(s=>s=="stop-filter")== (fault is "open" or "voltage" or "connect" or "filter" ? 0 :
                    fault is "drop" or "sequence" or "ack" or "disconnect" or "close" ? 2 : 1),fault+" release acquired only");
        }
        var failed=Tp20NativeLab.Run("19","cleanup");
        Test(!failed.Complete && !failed.Closed && failed.Errors.Length==4 &&
            failed.Errors.Select(x=>x.Split("-0x")[0]).Order().SequenceEqual(["close","disconnect","read","stop-filter"]),
            "preserve primary and all release failures");
        Test(Tp20NativeLab.Run("19").Complete,"no state retained from previous failure");
    }
}
