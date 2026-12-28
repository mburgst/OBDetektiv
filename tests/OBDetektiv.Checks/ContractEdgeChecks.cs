using OBDetektiv.Core;

internal static class ContractEdgeChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action, string why)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,why); return; }
            check(false,why);
        }
        void OutOfRange(Action action, string why)
        {
            try { action(); }
            catch (ArgumentOutOfRangeException) { check(true,why);return; }
            check(false,why);
        }

        var rule = new WorkflowCondition("voltage","Expected");
        var stage = new WorkflowStage("first","Title","Action",0,[],[rule]);
        var pack = new WorkflowPackage("autodiag.workflow.v1","demo_3.1-test","1","MIT","battery","synthetic",[stage]);
        foreach (var (topic,key) in new[] { ("battery","voltage"), ("coolant","coolant-delta"), ("cruise","set.16") })
        {
            var package = pack with { Topic = topic, Stages = [stage with { Conditions = [rule with { EvidenceId = key }] }] };
            check(DeclarativeWorkflow.Parse(ReportJson.Serialize(package)).Topic == topic, "Workflow vocabulary " + topic);
        }
        foreach (var item in new[] { null!, pack with { Schema="unsupported" }, pack with { Id="" }, pack with { Id="access/" },
            pack with { Id=new string('x',81) }, pack with { Version=new string('v',41) }, pack with { License="other" },
            pack with { Provenance="" }, pack with { Topic="unknown" }, pack with { Stages=[] }, pack with { Stages=null! },
            pack with { Stages=Enumerable.Repeat(stage,65).ToArray() } })
            Reject(() => DeclarativeWorkflow.Validate(item), "Invalid package metadata, size or topic");
        foreach (var invalid in new[] { null!, stage with { Title=" " }, stage with { Action=new string('a',1001) },
            stage with { Priority=-1 }, stage with { Priority=1001 }, stage with { Id="." + (char)10 },
            stage with { Requires=null! }, stage with { Requires=[null!] }, stage with { Requires=["first"] },
            stage with { Requires=Enumerable.Repeat("x",17).ToArray() }, stage with { Conditions=[] }, stage with { Conditions=null! },
            stage with { Conditions=[null!] }, stage with { Conditions=[rule,rule] },
            stage with { Conditions=[rule with { EvidenceId=null! }] }, stage with { Conditions=[rule with { State=null! }] },
            stage with { Conditions=[rule with { State="expected" }] }, stage with { Conditions=Enumerable.Repeat(rule,17).ToArray() } })
            Reject(() => DeclarativeWorkflow.Validate(pack with { Stages=[invalid] }), "Malformed stage or dependency");
        var chain = Enumerable.Range(0,64).Select(i => stage with { Id="s"+i, Priority=1000,
            Requires=Enumerable.Range(Math.Max(0,i-16),Math.Min(i,16)).Select(n => "s"+n).ToArray() }).ToArray();
        check(DeclarativeWorkflow.Parse(ReportJson.Serialize(pack with { Stages=chain })).Stages.Count == 64, "Full 64-stage workflow with 16 prerequisites");
        foreach (var invalid in new[] { "null", "{", new string('x',DeclarativeWorkflow.MaxBytes+1), "{\"schema\":\"1\",\"schema\":\"2\"}" })
            Reject(() => DeclarativeWorkflow.Parse(invalid), "Invalid package JSON");

        var demo = DigitalSignals.Demo();
        foreach (var invalid in new[] { demo with { Schema="wrong" }, demo with { Source="unknown" }, demo with { Step="extra" },
            demo with { Samples=null! }, demo with { Samples=[null!] }, demo with { Samples=[new(-1,null,null)] },
            demo with { Samples=Enumerable.Repeat(demo.Samples[0],DigitalSignals.MaxSamples+1).ToArray() },
            demo with { Samples=[new(DigitalSignals.MaxMilliseconds+1,null,null)] },
            demo with { Samples=[new(0,null,null,"unknown")] }, demo with { Samples=[new(0,true,false,EngineReportedUnsupported:true)] } })
            Reject(() => DigitalSignals.Validate(invalid), "Invalid digital capture");
        var entered = DateTimeOffset.UnixEpoch;
        foreach (var pedal in new[] { "brake-light","brake-pedal","clutch" })
        {
            var manual = DigitalSignals.BeginManualEntry(pedal);
            var point = new DigitalSample(0,null,false,"before",entered);
            foreach (var bad in new[] { point with { EnteredAt=DateTimeOffset.MinValue }, point with { EnteredAt=null },
                point with { EnteredAt=entered.ToOffset(TimeSpan.FromHours(2)) }, point with { Column=false },
                point with { ColumnReportedUnsupported=true }, point with { EngineReportedUnsupported=true } })
                Reject(() => DigitalSignals.Validate(manual with { Samples=[bad] }), "Inapplicable or ambiguous pedal observation " + pedal);
            var valid = manual with { Samples=[point, new(1,null,true,"during",entered), new(2,null,false,"after",entered)] };
            check(DigitalSignals.Review(valid).PhaseSamples.Count == 3, "Complete manual pedal phases " + pedal);
        }
        foreach (var (p,z) in new[] { (-1,1),(101,1),(0,0),(50,3),(100,11) })
            OutOfRange(() => DigitalSignals.Window(demo,p,z), "Invalid chart bounds");
        foreach (var capture in new[] { DigitalSignals.Empty("set"),demo,demo with { Samples=[new(40,null,null)] } })
        foreach (int z in new[] { 1,2,5,10 })
        {
            var a = DigitalSignals.Window(capture,0,z);
            var b = DigitalSignals.Window(capture,100,z);
            check(a.Start <= b.Start && a.End > a.Start && a.End-a.Start == b.End-b.Start, "Nonempty chart at both endpoints " + z);
        }
        OutOfRange(() => Telemetry.MakeDemo(0), "No empty demo");
        OutOfRange(() => Telemetry.MakeDemo(Telemetry.MaxFrames+1), "Bounded demo");
        var demoRecording = Telemetry.MakeDemo(4);
        var frame = demoRecording.Frames[0];
        var first = frame.Values[0];
        foreach (var invalid in new[] { demoRecording with { Schema="old" }, demoRecording with { Vehicle=" " },
            demoRecording with { Frames=null! }, demoRecording with { Frames=[] }, demoRecording with { Frames=[null!] },
            demoRecording with { Frames=[frame with { Values=null! }] }, demoRecording with { Frames=[frame with { Values=[] }] },
            demoRecording with { Frames=Enumerable.Repeat(frame,Telemetry.MaxFrames+1).ToArray() } })
            Reject(() => Telemetry.Validate(invalid), "Invalid recording shape");
        foreach (var m in new[] { null!, first with { Label="other" }, first with { Unit="other" }, first with { Id="other" },
            first with { Value=double.PositiveInfinity }, first with { Value=double.NaN }, first with { Value=null },
            first with { Quality="ok" }, first with { ReceivedUtc=frame.CapturedAt } })
            Reject(() => Telemetry.Validate(demoRecording with { Frames=[frame with { Values=[m,..frame.Values.Skip(1)] }] }),
                "Measurement must retain quality and metadata");

        const string profile = "0123456789abcdef0123456789abcdef";
        var reference = ReferenceDrive.Create(demoRecording,"-","empty road","example");
        var later = demoRecording with { Frames=demoRecording.Frames.Select(f => f with { CapturedAt=f.CapturedAt.AddDays(1) }).ToArray() };
        foreach (var invalid in new[] { reference with { Schema="invalid" }, reference with { Profile="" }, reference with { Recording=null! },
            reference with { Profile=profile }, reference with { Conditions="   " }, reference with { Reason=new string('x',241) },
            reference with { Reason="two\nlines" }, reference with { Reason=new string('X',16)+"1" },
            reference with { Recording=demoRecording with { Frames=[frame with { Values=[first with { Raw="AB" },..frame.Values.Skip(1)] }] } } })
            Reject(() => invalid.Compare(later,"-"), "Reference metadata and private raw data");
        Reject(() => reference.Compare(later with { Vehicle="other" },"-"), "References never cross vehicles");
        var matched = reference.Compare(later,"-");
        check(matched.Values.Any(v => v.Matched>0 && v.CurrentMean==v.ReferenceMean) && matched.Summary.Contains("keine vergleichbaren Werte"),
            "Matched synthetic recordings retain unknown metrics");
        TelemetryRecording External(TelemetryRecording recording, string? missing = null) => recording with
        {
            Source=ExternalMeasurements.Source,
            Frames=recording.Frames.Select(f => f with { Values=f.Values.Select(v => v with { Raw=null,
                Value=v.Id==missing ? null : v.Value, Quality=v.Id==missing ? "external-missing" : "external-unverified" }).ToArray() }).ToArray()
        };
        foreach (var id in new[] { "-",Guid.Empty.ToString("N"), "abc" })
            Reject(() => ReferenceDrive.Create(External(demoRecording),id,"same","reference"), "External drive requires profile");
        var external = ReferenceDrive.Create(External(demoRecording),profile,"same","reference");
        Reject(() => external.Compare(External(later),Guid.NewGuid().ToString("N")), "No cross-profile matches");
        foreach (var key in new[] { "speed","rpm","load" })
        {
            foreach (var result in new[] { external.Compare(External(later,key),profile),
                ReferenceDrive.Create(External(demoRecording,key),profile,"same","reference").Compare(External(later),profile) })
                check(result.Values.All(v => v.Matched == 0 && v.CurrentMean is null && v.ReferenceMean is null),
                    "Missing " + key + " prevents comparison on either side");
        }
    }
}
