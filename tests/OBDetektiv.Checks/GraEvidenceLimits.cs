using System.Text;
using OBDetektiv.Core;

internal static class GraEvidenceLimits
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,"Reject "+reason); return; }
            check(false,"Expected rejection of "+reason);
        }

        // Synthetic recordings go through the public offline replay, with no transport.
        var direct=GraDirectLab.Sample("03");
        var first=direct.Exchanges[0];
        var reply=first.Replies[0];
        foreach (var json in new[]{"[]","{}","{\"schema\":null}","{\"schema\":\"autodiag.gra-module-faults.v1\"}"})
        {
            Reject(()=>GraDirectRead.Parse(json),"missing direct reference");
            Reject(()=>GraModuleFaults.Parse(json),"missing module reference");
        }
        foreach (var (candidate,name) in new (GraDirectCapture,string)[]
        {
            (null!,"null"),(direct with { Schema="other" },"schema"),(direct with { Address=null! },"address"),
            (direct with { Scope="unbounded" },"scope"),(direct with { Exchanges=null! },"absent exchanges"),
            (direct with { Exchanges=[null!] },"null exchange")
        }) Reject(()=>GraDirectRead.Replay(candidate),"direct "+name);
        foreach (var id in new[]{null,"","00","000","0001","xyz","7DF","7EF","FFF"})
        {
            Reject(()=>GraDirectRead.Replay(direct with { RequestId=id! }),"request ID "+id);
            Reject(()=>GraDirectRead.Replay(direct with { ResponseId=id! }),"response ID "+id);
        }
        void Invalid(GraCanExchange exchange,string reason) =>
            Reject(()=>GraDirectRead.Replay(direct with { Exchanges=[exchange] }),reason);
        foreach (var time in new[]{-1,25001}) Invalid(first with { StartMs=time },"exchange start "+time);
        foreach (var frame in new[]{null,"",new string('A',41)})
        {
            Invalid(first with { RequestFrame=frame! },"request length");
            Invalid(first with { Replies=[reply with {Frames=[frame!]}] },"response length");
        }
        Invalid(first with { Replies=null! },"absent replies");
        Invalid(first with { Replies=Enumerable.Repeat(reply,11).ToArray() },"reply count");
        Invalid(first with { Replies=[null!] },"null reply");
        foreach (var time in new[]{-1,60001})
            Invalid(first with { Replies=[reply with { ElapsedMs=time }] },"reply elapsed "+time);
        foreach (var frames in new string[][]{null!,[],Enumerable.Repeat("AA",75).ToArray()})
            Invalid(first with { Replies=[reply with {Frames=frames}] },"frame count");
        var pending=Enumerable.Range(1,10).Select(i=>new GraCanReply(i,["511 03 7F 22 78"])).ToArray();
        var stopped=GraDirectRead.Replay(direct with { Exchanges=[first with { Replies=pending }] });
        check(stopped.Outcome=="pending-limit" && stopped.Faults==null && !stopped.LiveAllowed,
            "Repeated pending replies stop before fault interpretation");

        var demo=GraModuleFaults.Demo();
        void InvalidFault(params GraFaultObservation[] observations) =>
            Reject(()=>GraModuleFaults.Review(demo with {Faults=observations}),"fault observations");
        Reject(()=>GraModuleFaults.Review(null!),"null input");
        Reject(()=>GraModuleFaults.Review(demo with { Schema="other" }),"module capture schema");
        Reject(()=>GraModuleFaults.Review(demo with { Faults=null! }),"missing collection");
        InvalidFault(demo.Faults[0],demo.Faults[1],demo.Faults[0]);
        InvalidFault(new GraFaultObservation("03","unrecognised"));
        InvalidFault(new GraFaultObservation("03","no-response",Replies:[]));
        InvalidFault(new GraFaultObservation("03","reported-empty",["P0128"]));
        InvalidFault(new GraFaultObservation("03","uds-1902ff"));
        foreach(var codes in new string[][]{ null!,[],[null!],[""],["TEST"],["F001 "],["Ä1"],["A1","a1"],
            [new string('1',25)],Enumerable.Range(0,129).Select(i=>"T"+i).ToArray() })
            InvalidFault(new GraFaultObservation("16","reported-codes",codes));
        var accepted=Enumerable.Range(0,128).Select(i=>"T-"+i.ToString("D22")).ToArray();
        var module=GraModuleFaults.Review(demo with { Faults=[new("16","reported-codes",accepted)] });
        check(module.Modules.Single(m=>m.Module.Address=="16").Codes!.SequenceEqual(accepted) && !module.LiveAllowed,
            "At-limit reported codes retained offline");
        foreach(var kind in new[]{"no-response","timeout","negative","unsupported","reported-empty"})
        {
            var report=GraModuleFaults.Review(demo with {Faults=[new("03",kind)]});
            var observed=report.Modules.Single(m=>m.Module.Address=="03");
            var absent=report.Modules.Single(m=>m.Module.Address=="16");
            check(observed.Outcome==kind && (kind=="reported-empty" ? observed.Codes is {Count:0} : observed.Codes==null) &&
                absent.Outcome=="not-tested" && absent.Codes==null,"Unobserved module stays unknown alongside "+kind);
        }

        // The lab verdict must reject results from a different scenario, including partial phases.
        foreach (var scenario in GraLab.Scenarios)
        {
            var report=GraLab.Run(scenario.Id);
            foreach (var expected in GraLab.Scenarios)
                check(GraLab.Passed(expected.Id,report)==(expected.Id==scenario.Id),$"Signal lab {scenario.Id} versus {expected.Id}");
            check(!GraLab.Passed(scenario.Id,report with {Source="external-unverified"}),"Reject non-lab result "+scenario.Id);
        }
        foreach (var scenario in GraCycleLab.Cases)
        {
            var report=GraCycleLab.Run(scenario.Id);
            foreach (var expected in GraCycleLab.Cases)
                check(GraCycleLab.Passed(expected.Id,report)==(expected.Id==scenario.Id),$"Cycle lab {scenario.Id} versus {expected.Id}");
            check(!GraCycleLab.Passed(scenario.Id,report with {Source="external-unverified"}),"Reject non-lab cycle "+scenario.Id);
        }

        var a=GraCycleLab.Example("same","A");
        var b=GraCycleLab.Example("same","B");
        var withBom=Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(ReportJson.Serialize(a))).ToArray();
        check(GraCycles.Parse(withBom).Context==a.Context,"BOM preserves original cycle context");
        Reject(()=>GraCycles.Parse("null"u8),"empty cycle");
        Reject(()=>GraCycles.Review(a with {Catalog=null!}),"cycle without definitions");
        var partial=b with { Capture=b.Capture with { Sequences=b.Capture.Sequences[..^1] }};
        foreach(var report in new[]{GraCycles.Compare(a,partial),GraCycles.Compare(partial,a)})
            check(report.Incomplete==1 && report.Changed==0 && report.Rows.Single(r=>r.State=="incomplete").UnknownPhases.Length==3,
                "Missing track stays unknown in either order");
        GraCycle Variant(GraCycle original,string scenario)
        {
            var (capture,catalog)=GraLab.Example(scenario);
            return original with {Capture=capture with { CapturedUtc=original.Capture.CapturedUtc },Catalog=catalog};
        }
        var uncertain=Variant(b,"pending");
        foreach(var report in new[]{GraCycles.Compare(a,uncertain),GraCycles.Compare(uncertain,a)})
            check(report.Blocked==7 && report.Changed==0,"Incomplete engine identity blocks comparison in both directions");
        var sameAnomaly=GraCycles.Compare(Variant(a,"transfer"),Variant(b,"transfer"));
        check(sameAnomaly.Changed==0 && sameAnomaly.NextCheck.Contains("auffällige"),"Repeated anomalous signals are not a clean result");
        check(GraCycles.Compare(a,Variant(b,"column")).NextCheck.Contains("Lenksäule"),"Different column signal with constant engine");
        check(GraCycles.Compare(Variant(a,"brake"),b).NextCheck.Contains("Bremskanäle"),"Earlier brake disagreement still takes priority");
    }
}
