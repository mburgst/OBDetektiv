using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class StandChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action,string label)
        {
            try { action(); } catch(InvalidDataException) { check(true,label); return; }
            check(false,label);
        }
        foreach(var test in StandTestLab.Cases)
        {
            var run=StandTestLab.Run(test.Id);
            check(run.Passed && run.Source=="simulation" && run.Supply.Points.All(p=>p.Utc==null),
                "Stationary rehearsal without hardware or real times " + test.Id);
        }
        check(StandTestLab.Run("open-timeout") is {Route:null,Engine:null,Supply.Min:null},"Open timeout yields neither voltage nor route");
        check(StandTestLab.Run("voltage-drop") is {Route:null,Engine:null,Supply.Min:11.79m,Supply.Max:12.6m},"Voltage stop precedes route");
        check(StandTestLab.Run("route-silent") is {Route:"no-final-response",Engine:null},"No invented identity for silent route");
        var history=new SupplyHistory();
        var binding=new ProbeDriverBinding("fixture",Path.GetFullPath("fixture.dll"),new string('A',64));
        var utc=DateTimeOffset.Parse("2026-01-01T10:00:00Z");
        var probe=new ProbeResult("hardware-probe","fixture","fw","v","04.04","synthetic fixture",11.799,"ok")
            {DriverSha256=binding.Sha256,VoltageUtc=utc};
        var gap = new SupplyHistory().Append(binding, probe with { SupplyVoltage = null, VoltageUtc = null });
        check(gap.Points.Single().Volts == null && gap.FirstStop == 1, "A status without voltage cannot create a usable reading");
        var a=history.Append(binding,probe);
        check(a.FirstStop==1 && !ReportJson.Serialize(a).Contains("firstStop"),
            "Live stop retains the storage contract and uses unrounded voltage");
        var afterStop=new SupplyHistory();
        afterStop.Append(binding,probe);
        var later=afterStop.Append(binding,probe with{SupplyVoltage=12.5,VoltageUtc=utc.AddSeconds(5)});
        check(later.FirstStop==1 && SupplyReplay.FromSeries(later).FirstStop==later.FirstStop,
            "A later normal voltage cannot clear an earlier stop");
        afterStop.Clear();
        check(afterStop.Append(binding,probe with{SupplyVoltage=12.5}).FirstStop==null,"Explicit series reset isolates subsequent measurements");
        check(new SupplyHistory().Append(binding,probe with{ApiVersion="03.00",SupplyVoltage=12.5}).FirstStop==1,
            "In-range voltage does not hide an unexpected API");
        check(a.Min==11.799m && a.Points[0].State=="voltage-out-of-range" && a.Summary.Contains("11,799 V"),
            "No rounding into J2534 range");
        var missing=probe with{SupplyVoltage=null,VoltageStatus="unsupported",VoltageUtc=null};
        var b=history.Append(binding,missing);
        var mutable=b with{Points=b.Points.ToArray()};
        var frozen=SupplyReplay.FromSeries(mutable);
        mutable.Points[0]=mutable.Points[1];
        check(frozen is {FirstStop:1,Gaps:1,Min:11.799m} && frozen.Points[0].Utc==utc && frozen.Points[1].Utc==null,
            "Copied J2534 series keeps the stop, time and gap when the original changes");
        Invalid(()=>SupplyReplay.FromSeries(SupplyReplay.Example()),"No demo series as a vehicle snapshot");
        Invalid(()=>SupplyReplay.FromSeries(b with{Min=12m}),"Direct copy uses the same checks as a file");
        check(b.Points is [_,{Volts:null,Utc:null}] && b.Min==11.799m && b.Max==11.799m,"Voltage gaps stay gaps");
        var export=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        try
        {
            b.SaveNew(export);
            var json=File.ReadAllText(export);
            var restored=System.Text.Json.JsonSerializer.Deserialize<SupplyReview>(json,ReportJson.Options);
            check(restored?.Source==b.Source && restored.Points.SequenceEqual(b.Points) &&
                json.Contains("autodiag.supply-review.v1") && !json.Contains("fixture") && !json.Contains(binding.Sha256),
                "Private supply export preserves gaps and time without identifiers");
            try { a.SaveNew(export); check(false,"Voltage file must not be overwritten"); }
            catch(IOException) { check(File.ReadAllText(export)==json,"Supply export preserves existing files"); }
        }
        finally { File.Delete(export); }
        Invalid(()=>history.Append(binding,missing with{VoltageUtc=utc}),"No invented timestamp on absent voltage");
        Invalid(()=>history.Append(binding,probe with{DriverSha256=new string('B',64)}),"Supply history rejects different DLL hash");
        Invalid(()=>history.Append(binding,probe with{Source="simulation"}),"No simulation as real voltage");
        var port=new ElmPort("COM99",new string('C',64));
        var elm=ElmLab.Run("normal").Result;
        Invalid(()=>history.Append(port,elm),"Synthetic ELM reading stays isolated");
        var fixture=elm with {Source=ElmReading.Live,Port=port.Port,VoltageUtc=utc};
        var c=history.Append(port,fixture);
        check(c.FirstStop==null && new SupplyHistory().Append(port,fixture with{Closed=false}).FirstStop==1,
            "Failed ELM release remains a stop even with normal voltage");
        check(SupplyReplay.FromSeries(c) is {Origin:ElmReading.Live,Source:"offline-unverified",Min:12.56m},
            "Direct ELM copy remains separate offline evidence");
        check(c.Points.Length==1 && c.Min==12.56m && c.Points[0].Utc==utc,"Connection switch isolates series");
        for(int i=1;i<=SupplyHistory.Limit;i++) c=history.Append(port,fixture with {VoltageUtc=utc.AddSeconds(i)});
        check(c.Points.Length==SupplyHistory.Limit && c.Points[0].Utc==utc.AddSeconds(1),"Supply history bounded and chronological");
        check(history.Append(port with {Binding=new string('D',64)},fixture).Points.Length==1,"New device mapping starts new series");
        history.Clear();
        check(history.Append(port,fixture).Points.Length==1,"Explicit new measurement context");
        var path=Path.GetTempFileName();
        try
        {
            File.WriteAllText(path,ReportJson.Serialize(probe));
            var review=ProbeEvidenceReview.Load(path,null);
            check(review.Result?.VoltageUtc==utc && review.Source=="offline-unverified","Voltage capture UTC survives private review");
            File.WriteAllText(path,ReportJson.Serialize(probe with {VoltageUtc=null}));
            check(ProbeEvidenceReview.Load(path,null).Result?.VoltageUtc==null,"Legacy response has unknown voltage time");
            File.WriteAllText(path,ReportJson.Serialize(probe with {VoltageUtc=utc.ToOffset(TimeSpan.FromHours(1))}));
            Invalid(()=>ProbeEvidenceReview.Load(path,null),"Timestamp must be UTC");
        }
        finally { File.Delete(path); }
        var preview=GraRecording.MotorPreview("101","62F18744454D4F","62F1885357",null);
        check(preview.Source=="offline-unverified" && preview.Identities[0] is {Candidate:null,Software.Text:"SW"}
            && preview.NextCheck.Contains("F189"),"Software number cannot replace version");
        check(GraRecording.MotorPreview("101","62F18744454D4F",null,"62F1893031").Identities[0].Candidate
            is {Module:"01",Protocol:"uds",PartNumber:"DEMO",SoftwareVersion:"01"},"Optional software number and exact version");
        Invalid(()=>GraRecording.MotorPreview("101","","",null),"Empty motor preview refused");
    }
}
