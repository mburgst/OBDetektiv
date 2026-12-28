using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Text;
using System.Text.Json;

internal static class OfflineStandMatrix
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action,string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,reason);return; }
            check(false,reason);
        }

        // All observations and metadata below are constructed in memory.
        var start=StandSessions.Example("A");
        var first=start with { Gra=null,Supply=null,IgnitionUtc=null };
        var other=StandSessions.Example("B") with { Gra=null,Supply=null,IgnitionUtc=null };
        foreach(var bad in new[] {
            first with { Schema="new" },first with { Source="verified" },first with { CycleId="" },
            first with { CycleId=" A" },first with { CycleId="A\rB" },first with { CycleId=new string('x',49) },
            first with { Note=new string('x',401) },first with { Note="aa\tbb" },first with { LeverBefore="auto" },
            first with { ReportedCruise="defective" },first with { Stop="ok" },first with { IgnitionUtc="unknown" },
            first with { IgnitionUtc="0001-01-01T00:00:00Z" },first with { IgnitionUtc="2026-01-01T12:00:00" },
            first with { VehicleProfileId=Guid.NewGuid().ToString("N") },start with { CycleId="unrelated" },
            start with { ReportedCruise="unknown" },start with { IgnitionUtc="2026-01-05T05:30:00Z" } })
            Invalid(()=>StandSessions.Review(bad),"Reject contradictory cycle metadata "+bad.Stop);
        foreach (var lever in new[]{"on","off","unknown"})
        foreach (var function in new[]{"working","failed","unknown"})
        foreach (var stop in new[]{"none","open-timeout","communication","supply","release"})
        {
            var a=first with { LeverBefore=lever, ReportedCruise=function, Stop=stop, Note="A\r\nB" };
            var review=StandSessions.Review(a,other);
            check(review.Source=="simulation" && review.A.HasStop==(stop!="none") &&
                review.A.Summary.Contains(review.A.StopText) && review.Signals==null &&
                review.A.Revision!=review.B!.Revision && review.StopChecks.Any()==(stop!="none"),
                $"Cycle {lever}/{function}/{stop} preserves stop independently of reported behavior");
        }
        var profileId=Guid.NewGuid().ToString("N");
        var historical=StandSessions.Create(profileId,"visit",null,"unknown","unknown","none","",null,null);
        foreach(string? id in new [] { null,"invalid",Guid.Empty.ToString("N"), "ABCDEF1234567890ABCDEF1234567890" })
            Invalid(()=>StandSessions.Review(historical with { VehicleProfileId=id }),"Invalid profile binding");
        Invalid(()=>StandSessions.Review(historical with { Supply=start.Supply }),"Synthetic voltage in external cycle");
        Invalid(()=>StandSessions.Review(historical,other),"No simulation and observation merge");
        Invalid(()=>StandSessions.Review(historical,historical with {VehicleProfileId=Guid.NewGuid().ToString("N"),CycleId="second"}),"Different historical profiles");
        Invalid(()=>StandSessions.Review(start,other with { IgnitionUtc=start.IgnitionUtc }),"Equal ignition time");
        Invalid(()=>StandSessions.Review(start,other with { IgnitionUtc="2026-01-02T08:25:30Z" }),"Overlap in second cycle");
        Invalid(()=>StandSessions.Review(other with { IgnitionUtc="2026-01-02T08:25:30Z" },start),"Overlap in first cycle");
        Invalid(()=>StandSessions.Review(start,other with { Supply=start.Supply }),"Same voltage samples twice");
        Invalid(()=>StandSessions.Parse(new byte[StandSessions.MaxBytes+1]),"Oversized cycle");
        Invalid(()=>StandSessions.Parse("null"u8),"No session envelope");

        var original = StandSessions.Example("A");
        var cycle = original.Gra!;
        var undated = cycle with { Capture = cycle.Capture with { CapturedUtc = null },
            Context = cycle.Context with { SupplyVolts = null } };
        var observation = StandSessions.Review(original with { Gra = undated }, StandSessions.Example("B"));
        check(observation.A.Summary.Contains("Zeit unbekannt") && observation.Html().Contains("Zeit unbekannt") &&
            OfflineTestSheet.Cruise(observation.Signals!).Contains("unbekannt"),
            "Missing GRA time and voltage remain unknown across stationary reports");
        Invalid(() => GraCycles.Review(cycle with { Context = cycle.Context with { CycleId = null! } }),
            "The cycle needs an identifier");
        byte[] Archive(string source,string state,decimal? volts,string? utc=null) =>
            JsonSerializer.SerializeToUtf8Bytes(new {schema="autodiag.supply-review.v1",source,points=new[]{new {utc,volts,state}},min=volts,max=volts,summary=""});
        foreach(var source in new[]{"simulation","hardware-probe",ElmReading.Live})
        foreach(var volts in new[]{0m,11.799m,11.8m,15.5m,15.501m,40m})
        {
            var stop=volts<11.8m || volts>15.5m;
            string state=stop?"voltage-out-of-range":"within-development-limits";
            var bytes=Archive(source,state,volts);
            var view=SupplyReplay.Parse([..Encoding.UTF8.Preamble,..bytes]);
            check(view.Points.Single().Stop==stop && (view.FirstStop==1)==stop && view.MissingTimes==1 &&
                view.Origin==source && view.Html().Contains("UTC"),$"Replay {source} {volts} V");
            Invalid(()=>SupplyReplay.Parse(Archive(source,stop?"within-development-limits":"voltage-out-of-range",volts)),"Contradictory status "+volts);
        }
        foreach(var state in new[] { "unexpected-input","port-unavailable","identity-timeout","identity-invalid",
            "voltage-timeout","voltage-unsupported","voltage-invalid","communication-error","close-failed" })
        {
            var replay=SupplyReplay.Parse(Archive(ElmReading.Live,state,null));
            check(replay.Gaps==1 && replay.FirstStop==1 && replay.Points[0].Volts==null &&
                replay.Source=="offline-unverified", "Unknown voltage in "+state);
            Invalid(()=>SupplyReplay.Parse(Archive("hardware-probe",state,null)),"No ELM error substitution in J2534 "+state);
        }
        foreach(var utc in new[]{"2026-01-01T10:00:00","2026-01-01T11:00:00+01:00","unknownZ","0001-01-01T00:00:00Z"})
            Invalid(()=>SupplyReplay.Parse(Archive("simulation","within-development-limits",12m,utc)),"Reject non-UTC or missing supply time");
        foreach(var v in new[]{-0.01m,40.01m,12.0001m})
            Invalid(()=>SupplyReplay.Parse(Archive("simulation","within-development-limits",v)),"Reject out-of-bounds voltage");
        Invalid(()=>SupplyReplay.Parse(Archive("simulation","voltage-unavailable",null,"2026-01-01T00:00:00Z")),"No time without observation");
        Invalid(()=>SupplyReplay.Parse(Archive(ElmReading.Live,"api-mismatch",null)),"Mismatch of API state and source");
        Invalid(()=>SupplyReplay.Parse(Archive("hardware-probe","probe-failed",null)),"No simulated error on hardware");
        Invalid(() => SupplyReplay.Parse("""{"schema":"autodiag.supply-review.v1","source":"simulation","points":[null],"min":null,"max":null,"summary":""}"""u8.ToArray()),
            "Null supply point is not missing voltage");
        Invalid(()=>SupplyReplay.Parse(new byte[SupplyReplay.MaxBytes+1]),"Oversized series");
        var missing=SupplyReplay.Parse(Archive("simulation","probe-failed",null));
        check(missing.Schema=="autodiag.supply-replay.v1" && missing.FirstStop==1 &&
            missing.Points.Single().Finding.Contains("fehlgeschlagen"),"Simulated failed probe is a stop, never zero volts");
        var instant=new DateTimeOffset(2026,1,2,8,26,0,TimeSpan.Zero);
        var simulated=new SupplyReview("simulation",[
            new(null,null,"probe-failed"), new(null,12.1m,"within-development-limits"),
            new(instant,12.3m,"within-development-limits")],12.1m,12.3m,"synthetic");
        Invalid(()=>SupplyReplay.FromSeries(simulated),"Simulation cannot be attached to a vehicle profile");
        var series=SupplyReplay.Parse(JsonSerializer.SerializeToUtf8Bytes(simulated,ReportJson.Options));
        var session=StandSessions.Example("A") with {Supply=StandSessions.Snapshot(series)};
        var report=StandSessions.Review(session);
        check(report.Schema=="autodiag.stand-session-review.v1" && report.A.HasStop &&
            report.A.Supply is {FirstStop:1,MissingTimes:1,Gaps:1} && report.A.Summary.Contains("Zeit unbekannt") &&
            report.A.Summary.Contains(instant.ToString("O")),"Missing time and missing observation stay distinct in stand review");
        foreach(string html in new[]{series.Html(),report.Html()})
        {
            string readable=System.Net.WebUtility.HtmlDecode(html);
            check(readable.Contains("12,30 V") && readable.Contains("unbekannt") &&
                readable.Contains("fehlgeschlagen"),"Export preserves stop with subsequent measured voltage");
        }
        var folder=Directory.CreateTempSubdirectory("obdetektiv-stand-test-");
        var file=Path.Combine(folder.FullName,"supply.json");
        try
        {
            File.WriteAllText(file,"{\"broken\":");
            Invalid(()=>SupplyReplay.Load(file),"Truncated standalone voltage file");
            File.WriteAllBytes(file,[..Encoding.UTF8.Preamble,..Archive("simulation","probe-failed",null)]);
            check(SupplyReplay.Load(file).Points.SequenceEqual(missing.Points),"Standalone UTF-8 BOM preserves gap");
        }
        finally { folder.Delete(true); }
        try { Tp20NativeLab.Run("19","unknown-fixture"); check(false,"Invalid simulation name accepted"); }
        catch(ArgumentException) { check(true,"Reject unknown offline TP simulation before starting the fixture"); }
    }
}
