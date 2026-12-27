using OBDetektiv.Core;

internal static class ObservationBoundaryChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action,string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,reason); return; }
            throw new Exception("Unexpected acceptance: "+reason);
        }

        // A missing test, an explicit negative and a timeout are three different observations.
        var left=ReferenceScans.Demo(false);
        var right=ReferenceScans.Demo(true);
        ReferenceComparisonRow Compare(ReferenceModule a,ReferenceModule b) =>
            ReferenceScans.Compare(left with {Modules=[a]},right with {Modules=[b]}).Modules.Single(m=>m.Address=="01");
        string[] outcomes=["not-tested","responded","negative","no-response"];
        string[][] expected=[
            ["incomplete","incomplete","incomplete","incomplete"],
            ["incomplete","same-observation","candidate-negative","candidate-no-response"],
            ["incomplete","different-observation","same-observation","different-observation"],
            ["incomplete","different-observation","different-observation","same-observation"]];
        for(int i=0;i<outcomes.Length;i++)
            for(int j=0;j<outcomes.Length;j++)
            {
                var row=Compare(new("01",outcomes[i],"unknown"),new("01",outcomes[j],"unknown"));
                check(row.ReachabilityState==expected[i][j] &&
                    (row.Fields.Single(f=>f.Field=="reachability").State=="incomplete") == (i==0 || j==0),
                    $"Reference outcomes {outcomes[i]} vs {outcomes[j]}");
            }
        var present=new ReferenceModule("01","responded","reported-present","A");
        var conflict=present with {Installation="reported-absent"};
        check(Compare(conflict,present).NextCheck.Contains("widerspricht") &&
            Compare(present,conflict).NextCheck.Contains("widerspricht"),"Flag either contradictory installation");
        check(Compare(present,present with {PartNumber="B"}).NextCheck.Contains("Zuordnung"),
            "Review unequal part numbers even with identical reachability");
        check(Compare(present with {Reachability="no-response",PartNumber=null},conflict with {Reachability="negative",PartNumber=null})
            .NextCheck.Contains("Zuordnung"),"Installation difference is not equivalent to reachability");
        foreach (string? context in new[]{null," "," - ","Unbekannt","UNKNOWN"})
            check(ReferenceScans.NormalizeContext(context)==null,"Unspecified capture context stays unknown");
        Invalid(()=>ReferenceScans.NormalizeContext(new string('x',121)),"Reject oversized capture context");
        Invalid(()=>ReferenceScans.Validate(left with {CaptureContext=" test "}),"Require normalized capture context");
        Invalid(()=>ReferenceScans.Parse(null!),"Missing scan text");
        Invalid(()=>ReferenceScans.Parse(new string('ä',ReferenceScans.MaxBytes/2+1)),"Bound UTF-8 rather than character count");
        var untested=new ReferenceModule("01","not-tested","unknown");
        check(!ReferenceScans.HasObservations(left with {Modules=[untested]}) &&
            ReferenceScans.HasObservations(left with {Modules=[untested with {Installation="reported-absent"}]}),
            "A manual installation observation need not include a reachability test");
        var pressure=CsvAutoMapping.Suggest("Time (s);Saugrohrdruck [bar];Engine RPM (1/min)\n0;1;900\n?;2;920\n");
        check(pressure.TimeFormat==null && pressure.Columns.Any(c=>c.Metric=="map" && c.Unit=="bar-absolute"),
            "A mixed time column remains unresolved even with explicit pressure units");
        var file=Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file,[0xC3,0x28]);
            Invalid(()=>ReferenceScans.Load(file),"Require strict UTF-8 for scans");
            File.WriteAllBytes(file,new byte[ReferenceScans.MaxBytes+1]);
            Invalid(()=>ReferenceScans.Load(file),"Bound scan size before parsing");
        }
        finally { File.Delete(file); }
        foreach(string name in new[]{"AGR Soll","AGR Sollwert","AGR-Sollwert"})
        {
            var proposal=CsvAutoMapping.Suggest($"Time (s);{name} (%);RPM Soll;AGR Soll Max;EGR Error Avg\n0;12;20;3;2\n1;15;25;4;3\n");
            check(proposal.Columns is [{Metric:"egr-cmd"}] && proposal.Unmatched.Count==3,
                "Commanded EGR does not authorize other targets or aggregates: "+name);
        }
        var relative=CsvAutoMapping.Suggest("Time (s),Engine RPM (rpm)\n0,900\n1,1000\n");
        Invalid(()=>CsvAutoMapping.Suggest(""),"No header");
        Invalid(()=>CsvAutoMapping.Suggest(null!),"No CSV");
        foreach(var missing in new[] {relative with {DecimalSeparator=null}, relative with {TimeHeader=null},
            relative with {TimeFormat=null}, relative with {Columns=[]}})
            Invalid(()=>missing.ToMapping(DateTimeOffset.UnixEpoch),"Partial mapping never authorizes import");

        var a=GraCycleLab.Example("set","A");
        var b=GraCycleLab.Example("set","B");
        foreach(var (first,second) in new[]{("working","working"),("failed","failed"),("unknown","failed"),("working","unknown")})
        {
            var pair=GraCycles.Compare(a with { Context=a.Context with { ReportedCruise=first } },
                b with { Context=b.Context with { ReportedCruise=second } });
            check(pair.Investigation.Alternatives.Count==0 && pair.Investigation.Next.Contains("eindeutig dokumentieren"),
                $"No working/failed pair inferred from {first} and {second}");
        }
        foreach (var (scenario,slot) in new[]{("set","C"),("unknown","A")})
        {
            try { GraCycleLab.Example(scenario,slot); }
            catch (ArgumentException) { check(true,"Reject unknown GRA example or slot"); continue; }
            throw new Exception("Invalid cycle example accepted");
        }
        var complete=GraCycleLab.Run("set");
        check(!GraCycleLab.Passed("gap",complete) && !GraCycleLab.Passed("partial",complete) &&
            !GraCycleLab.Passed("set",complete with { Source="external" }),"Cycle lab distinguishes its synthetic scenarios");
    }
}
