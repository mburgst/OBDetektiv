using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class StandLabRejectionChecks
{
    internal static void Verify(Action<bool,string> check)
    {
        var life = VirtualLifecycleLab.Cases.Single(c=>c.Id=="success");
        check(!VirtualLifecycleLab.Rehearse(life with {ExpectedStages=["open","close"]}).MatchesExpectation &&
              !VirtualLifecycleLab.Rehearse(life with {ExpectedErrors=1}).MatchesExpectation,
              "Cleanup requires the exact lifecycle and error count");
        var nominal=VirtualProbeLab.Run("nominal");
        var scenario=VirtualProbeLab.Scenarios.Single(c=>c.Id=="nominal");
        var expected=new VirtualProbeLab.Fixture(scenario,
            "Open:Enter Open:Completed Version:Enter Version:Completed Voltage:Enter Voltage:Completed Close:Enter Close:Completed",12.6);
        check(VirtualProbeLab.Run(expected).MatchesExpectation,"Synthetic nominal reference");
        foreach (var wrong in new[]{expected with {Scenario=scenario with {ExpectedOutcome="probe-failed"}},
                expected with {ExpectedTrace="Open:Enter"},expected with {ExpectedErrors=1},expected with {ExpectedVolts=12.5}})
            check(!VirtualProbeLab.Run(wrong).MatchesExpectation, "A probe mismatch is observable even with successful calls");
        var positive=VirtualAdapterLab.Run("positive");
        var route=VirtualAdapterLab.Scenarios.Single(s=>s.Id=="positive");
        check(!VirtualAdapterLab.Matches(route,"no-final-response",1,null) &&
            !VirtualAdapterLab.Matches(route,"positive",2,positive.Evidence),
            "A different result or duplicate request invalidates the simulated route");

        var timeout=VirtualProbeLab.Run("open-timeout");
        var silent=VirtualAdapterLab.Run("silent");
        var low=VirtualProbeLab.Run("voltage-low");
        var failed=nominal with { MatchesExpectation=false };
        var incomplete=positive with { MatchesExpectation=false };
        var identity=GraLab.Run("identity");
        var pending=GraLab.Run("pending");
        StandRehearsal Run(string id, ProbeLabRun first, ProbeLabRun? second=null,
            AdapterLabResult? adapter=null, GraReview? review=null) =>
            StandTestLab.Rehearse(id, key=>key=="voltage-low" ? second! : first,
                _=>adapter ?? throw new Exception("unexpected route after a stop"),
                _=>review ?? throw new Exception("unexpected identity after a stop"));
        check(!Run("identity",timeout).Passed,"A simulated open timeout cannot confirm identity");
        foreach (var invalid in new[]{timeout with {MatchesExpectation=false}, timeout with {Errors=[]},
            timeout with {Phases=nominal.Phases}})
            check(Run("open-timeout",invalid) is {Passed:false,Stage:"open",Route:null,Engine:null},
                "Opening must fail at the expected stage and with the expected status");
        foreach (var invalid in new[]{low with {MatchesExpectation=false}, low with {Outcome="probe-failed"},
                 low with {SupplyVoltage=null}, low with {SupplyVoltage=11.8}})
            check(Run("voltage-drop",nominal,invalid) is {Passed:false,Stage:"voltage",Route:null},
                "No simulated voltage-drop verdict from a missing or different second reading");
        foreach (var invalid in new[]{silent with {MatchesExpectation=false},silent with {Writes=2},
            silent with {Outcome="wrong-id"}})
            check(Run("route-silent",nominal,adapter:invalid) is {Passed:false,Stage:"route",Engine:null},
                "Silence requires one request with no final answer");
        check(!Run("route-silent",nominal,adapter:positive,review:identity).Passed &&
            !Run("identity",nominal,adapter:silent).Passed &&
            !Run("part-pending",nominal,adapter:positive,review:identity).Passed &&
            !Run("identity",nominal,adapter:positive,review:pending).Passed &&
            !Run("identity",nominal,adapter:incomplete,review:identity).Passed,
            "Route and identity cannot substitute for one another");
        check(!Run("voltage-drop",failed,low).Passed && !Run("route-silent",failed,adapter:silent).Passed &&
            !Run("identity",failed,adapter:positive,review:identity).Passed,
            "A later expected result cannot mask an inconsistent initial probe");
    }
}
