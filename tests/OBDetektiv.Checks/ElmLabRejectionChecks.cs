using OBDetektiv.Core;

// Perturb completed simulation results. No hardware transport, command generation or retries.
internal static class ElmLabRejectionChecks
{
    internal static void Verify(Action<bool,string> check)
    {
        var test = ElmLab.Run("normal");
        var scenario = ElmLab.Scenarios.Single(s=>s.Id==test.Scenario);
        check(!ElmLab.Matches(scenario,test.Result with {State="other"},test.Commands,1) &&
              !ElmLab.Matches(scenario,test.Result with {Closed=false},test.Commands,1) &&
              !ElmLab.Matches(scenario,test.Result,[],1) &&
              !ElmLab.Matches(scenario,test.Result,test.Commands,2), "ELM lab checks state, closure and sequence");

        var data = ElmDataLab.Run("diesel");
        var expected = ElmDataLab.FindScenario(data.Scenario);
        bool AcceptData(ElmDataResult result, string[] commands, int closed=1) =>
            ElmDataLab.Matches(expected,result,commands,closed);
        check(!AcceptData(data.Result,data.Commands,0) && !AcceptData(data.Result with {State="partial"},data.Commands)
            && !AcceptData(data.Result,[..data.Commands,"0902"]) &&
            !AcceptData(data.Result with {Data=data.Result.Data! with {Source="external"}},data.Commands),
            "vehicle lab rejects an extra identifier query, foreign evidence, missing close and incomplete state");
        check(ElmDataLab.Bitmap(32,32,33,64,65)=="80000001", "bitmap covers exactly the next 32 identifiers");
        var link = new ElmDataLab.Link("diesel");
        try { link.SendCommand("0902"); check(false,"out of scope identifier accepted"); }
        catch (InvalidOperationException) { check(link.Commands.Count==0,"identifier rejected before adding a command"); }
        check(new ElmDataLab.Link("minimal").Answer("0600")==null,"minimal data set omits monitor details");
        foreach (var command in new[]{null,"","060","0601","0610","0650","0670","0690","06BF","06C0","09FF"})
            check(link.Answer(command!)==null,"no fabricated vehicle answer for "+command);

        var live = ElmLiveLab.Run("warm-idle");
        var idle = ElmLiveLab.FindScenario(live.Scenario);
        bool AcceptLive(ElmLiveResult result,string[] commands,int closed=1) =>
            ElmLiveLab.Matches(idle,result,commands,closed);
        check(!AcceptLive(live.Result,live.Commands,0) &&
            !AcceptLive(live.Result with {State="timeout"},live.Commands) &&
            !AcceptLive(live.Result with {Recording=null},live.Commands) &&
            !AcceptLive(live.Result with {Recording=live.Result.Recording! with {Source="external"}},live.Commands) &&
            !AcceptLive(live.Result,[..live.Commands,"0100"]), "live lab requires one capability query and an intact simulated capture");
        var idleLink = new ElmLiveLab.Link(idle);
        foreach (var command in new[]{null,"01","0100","0102","010:","010;","010<","010=","010>","010?","010@","010A","01FF"})
            check(idleLink.Value(command!)=="NO DATA", "unmodeled input supplies no live reading "+command);

        var drift = new VehicleHistoryLab.Scenario("mode06-drift","synthetic",FindingLevel.Notice,"Bordprüfungen");
        var basis = data.Result.Data!;
        foreach (var invalid in new[]{null,basis with {Source="external"}})
        {
            try { VehicleHistoryLab.BuildSeries(drift,invalid); check(false,"invalid series origin"); }
            catch (InvalidOperationException) { check(true,"A simulation requires synthetic base data"); }
        }
        var sparse = basis with
        {
            Tests=[new("00","not assessed","00",1,0,0,0,null)],
            Readiness=null,
            Values=[..basis.Values,new("A6","odometer","km",1,"km","simulation",null,null),
                new("07","ltft1","trim",0,"%","simulation",null,null)]
        };
        var readings = VehicleHistoryLab.BuildSeries(drift,sparse);
        check(readings.Count==4 && readings.All(r=>r.Readiness==null && r.Tests is [{Passed:null, Value:0}]
            && r.Values.Count(v=>v.Key=="odometer")==1 && r.Values.Count(v=>v.Key=="ltft1")==1),
            "No fabricated readiness, duplicate counters or synthetic drift on an unassessed monitor");
        var series=VehicleHistoryLab.Run("mode06-drift").Result;
        check(VehicleHistoryLab.Matches(drift,series) &&
            !VehicleHistoryLab.Matches(drift with {Expected=FindingLevel.Abnormal},series) &&
            !VehicleHistoryLab.Matches(drift,series with {Rows=[series.Rows[0] with {Simulated=false}]}),
            "A different severity or real source cannot satisfy the synthetic history scenario");

        var trial = ElmFaultLab.Run("pending-codes");
        var spec = ElmFaultLab.FindScenario(trial.Scenario);
        bool AcceptFault(ElmFaultResult result,string[] commands,int closed=1) =>
            ElmFaultLab.Matches(spec,result,commands,closed);
        var fault=trial.Result;
        check(!AcceptFault(fault,trial.Commands,2) && !AcceptFault(fault,trial.Commands[..^1]) &&
            !AcceptFault(fault with {State="timeout"},trial.Commands) &&
            !AcceptFault(fault with {CapturedUtc=DateTimeOffset.UnixEpoch},trial.Commands) &&
            !AcceptFault(fault with {Report=null},trial.Commands) &&
            !AcceptFault(fault with {Report=fault.Report! with {Source="external"}},trial.Commands),
            "fault scenario rejects inconsistent commands, source, timestamp, state and closure");
        var pending=fault.Additional!.Single(m=>m.Command=="07");
        foreach (var invalid in new[]{pending with {Command="unexpected"}, pending with {State="timeout"},
            pending with {CapturedUtc=DateTimeOffset.UnixEpoch}, pending with {Report=null},
            pending with {Report=pending.Report! with {Source="external"}}})
            check(!AcceptFault(fault with {Additional=fault.Additional!.Select(m=>m==pending ? invalid : m).ToArray()},trial.Commands),
                "pending codes need the expected simulated mode, response and time");
        var close=ElmFaultLab.Run("close");
        check(!ElmFaultLab.Matches(ElmFaultLab.FindScenario("close"),
            close.Result with {Additional=[pending]}, close.Commands,1), "failed close discards supplementary codes");
    }
}
