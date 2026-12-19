using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class ElmFaultChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(string name in ElmFaultLab.Names)
        {
            var trial=ElmFaultLab.Run(name);
            check(trial.Passed && trial.Commands.Count(c=>c=="03")<=1 &&
                trial.Commands.Count(c=>c=="0100")<=1,"ELM Mode 03 "+name);
        }
        var port=new ElmPort("COM98",new string('A',64));
        var utc=DateTimeOffset.Parse("2026-01-02T08:30:01Z");
        ElmFaultTrace Fixture(string name)
        {
            var source=ElmFaultLab.Run(name).Result.Trace;
            return new(source.Adapter with {Source=ElmReading.Live,Port=port.Port,
                IdentityUtc=utc,VoltageUtc=utc.AddSeconds(1)},
                source.Exchanges.Select((e,i)=>e with {ReceivedUtc=e.Outcome=="received"?utc.AddSeconds(i+2):null}).ToArray());
        }
        ElmFaultResult Review(ElmFaultTrace t)=>ElmFaults.ParseWorker(ReportJson.Serialize(t),port);
        void Reject(Action action,string reason)
        {
            try{action();}catch(InvalidDataException){check(true,reason);return;}
            check(false,reason);
        }

        var sample=Fixture("multi");
        var result=Review(sample);
        check(result.CapturedUtc==sample.Exchanges.Single(e=>e.Command=="03").ReceivedUtc &&
            result.Report is {Source:"elm-mode03-experimental",Responder:"7E8",Codes.Count:4} &&
            result.SecondVoltage==12.56m,"ELM supervisor reassembles frames and uses capture UTC");
        check(Review(Fixture("empty")).Report?.Codes.Count==0 && Review(Fixture("timeout")).Report==null,
            "Valid zero is distinct from timeout");
        check(Review(Fixture("close")) is {State:"close-failed",Report:null,Additional:null},"Close failure cancels a valid result");
        var pending=Review(Fixture("pending-codes"));
        check(pending is {State:"ok",Report.Codes.Count:0} && pending.Additional is [var p07,var p0a] &&
            p07 is {Command:"07",Kind:"pending",State:"ok",Report:{Source:"elm-mode07-experimental",Codes:["P0133"]}} &&
            p07.CapturedUtc==Fixture("pending-codes").Exchanges.Single(e=>e.Command=="07").ReceivedUtc &&
            p0a is {Command:"0A",Kind:"permanent",State:"ok",Report:{Source:"elm-mode0a-experimental",Codes.Count:0}},
            "Pending and permanent codes stay separate from confirmed Mode 03 codes");
        check(Review(Fixture("pending-timeout")) is {State:"ok",Report:not null,Additional:[{Command:"07",State:"timeout",Report:null,CapturedUtc:null}]},
            "Timeout on 07 keeps the confirmed result, stops before 0A and is not an empty list");
        check(Review(Fixture("permanent-silent")) is {Additional:[{State:"ok"},{Command:"0A",State:"no-data",Report:null}]},
            "Silent 0A is distinct from zero permanent codes");
        var stopped=Fixture("pending-timeout");
        Reject(()=>Review(stopped with {Exchanges=[..stopped.Exchanges,sample.Exchanges[^1] with {ReceivedUtc=utc.AddSeconds(30)}]}),
            "No 0A answer accepted after a 07 timeout");
        check(Review(Fixture("drop")) is {SecondVoltage:11.79m,Report:null},"Voltage gate before Mode 03");
        Reject(()=>Review(ElmFaultLab.Run("multi").Result.Trace),"Simulation never a worker result");
        Reject(()=>Review(sample with {Adapter=sample.Adapter with {Port="COM99"}}),"Wrong port");
        Reject(()=>Review(sample with {Exchanges=sample.Exchanges[..^1]}),"Truncated workflow");
        Reject(()=>Review(sample with {Exchanges=[..sample.Exchanges,sample.Exchanges[^1]]}),"No extra read");
        Reject(()=>Review(sample with {Exchanges=[..sample.Exchanges[..^1],sample.Exchanges[^1] with {ReceivedUtc=utc}]}),"Backwards capture UTC");
        var bad=Fixture("no-route");
        Reject(()=>Review(bad with {Exchanges=[..bad.Exchanges,..sample.Exchanges[^2..]]}),"No answers accepted after route failure");
        var json=ReportJson.Serialize(sample);
        Reject(()=>ElmFaults.ParseWorker(json.Insert(1,"\"codes\":[],"),port),"Worker supplied codes rejected");
        Reject(()=>ElmFaults.ParseWorker(json.Insert(1,"\"exchanges\":[],"),port),"Duplicate fields rejected");
        Reject(()=>ElmFaults.ParseWorker(new string(' ',65537),port),"Bounded worker response");
        var archive=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        try
        {
            ElmFaults.SaveNew(result,archive);
            var saved=File.ReadAllText(archive);
            check(saved.Contains("autodiag.elm-faults.v1") && saved.Contains("P0133") &&
                saved.Contains(sample.Exchanges[^1].Hex) && !saved.Contains(port.Binding),"Private fault archive retains bytes, omits binding");
            try{ElmFaults.SaveNew(Review(Fixture("empty")),archive);check(false,"Overwrite accepted");}
            catch(IOException){check(File.ReadAllText(archive)==saved,"Existing fault archive preserved");}
            Reject(()=>ElmFaults.ParseWorker(saved,port),"Stored report never a valid worker response");
        }
        finally{File.Delete(archive);}
        var previous=ReportJson.Serialize(new{version=AppVersion.Value,nativeMessageSize=4152,architecture="x64",
            mode="read-only-development",elm327=true});
        Reject(()=>WorkerCompatibility.Validate(previous,"x64",requireElmFaults:true),"Old adapter-only worker cannot read DTCs");
    }
}
