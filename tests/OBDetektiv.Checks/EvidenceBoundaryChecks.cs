using OBDetektiv.Core;
using System.Text;
using System.Text.Json;

internal static class EvidenceBoundaryChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action,string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,reason);return; }
            check(false,reason);
        }

        var source = FaultCases.Demo();
        foreach(var responder in Enumerable.Range(0x7E8,8).Select(x=>x.ToString("X")))
        {
            var missing=source.Current with { Responder=responder,Outcome="unavailable",Raw=null };
            var empty=source.Current with { Responder=responder,Raw="4300" };
            var earlier=source.Previous! with { Responder=responder };
            var unavailable=FaultCases.Review(source with { Current=missing,Previous=earlier });
            var clean=FaultCases.Review(source with { Current=empty,Previous=earlier });
            check(unavailable is { Codes:null,Comparison:null } && unavailable.FreezeFrames.Single().Status=="current-faults-unavailable",
                responder+" missing response remains unknown");
            check(clean.Codes is {Count:0} && clean.Comparison?.NotReportedLater.Count==2 &&
                clean.FreezeFrames.Single().Status=="trigger-not-in-current-response",responder+" positive empty distinct from unavailable");
            var noBaseline=FaultCases.Review(source with {Current=empty,Previous=missing with {CapturedAt=earlier.CapturedAt}});
            check(noBaseline.Comparison==null, responder+" no comparison with unavailable earlier observation");
        }
        foreach(var bad in new FaultCaseInput[] {null!, source with { Schema="other" }, source with {Source="verified"},
            source with {Current=null!}, source with {Freeze=[null!]},source with {Freeze=Enumerable.Repeat(source.Freeze![0],129).ToArray()},
            source with { Freeze=[source.Freeze![0],source.Freeze[0]] } })
            Invalid(()=>FaultCases.Review(bad),"Invalid offline case metadata");
        foreach(var current in new[] { source.Current with {CapturedAt=default}, source.Current with {Responder="7E7"},
            source.Current with {Responder="7F0"}, source.Current with {Outcome="unavailable"},
            source.Current with {Outcome="negative"},source.Current with {Raw=null} })
            Invalid(()=>FaultCases.Review(source with {Current=current,Previous=null}),"Invalid responder, outcome or payload");
        foreach (var group in new[] {
            (Pid:2, Payload:"4202000000", Expected:"no-stored-frame-indicated"),
            (Pid:5, Payload:"4205006B", Expected:"trigger-unavailable"),
            (Pid:2, Payload:"4202000571", Expected:"code-match-unverified") })
            check(FaultCases.Review(source with { Freeze=[new(group.Pid,0,group.Payload)] }).FreezeFrames.Single().Status==group.Expected,group.Expected);
        Invalid(()=>FaultCases.Parse(null!),"Missing fault report");
        Invalid(()=>FaultCases.Parse(new string('x',FaultCases.MaxInputBytes+1)),"Oversize fault report");

        var cycle=GraCycleLab.Example("set","A");
        var capture=cycle.Capture;
        var module=capture.Modules[0];
        var sequence=capture.Sequences[0];
        var binding=sequence.Bindings[0];
        var phase=sequence.Phases[0];
        var context=cycle.Context;
        foreach (var bad in new GraCycle[] {null!,cycle with {Schema="other"},cycle with {Context=null!},
            cycle with {Capture=null!},cycle with {Catalog=null!},cycle with {Capture=capture with {Sequences=[]}}})
            Invalid(()=>GraCycles.Review(bad),"Reject incomplete cycle envelope");
        foreach (var invalid in new[] {context with {Conditions="other"},context with {ReportedCruise="conflicting"},
            context with {SupplyVolts=-1},context with {SupplyVolts=41},context with {CycleId=""},
            context with {CycleId=new string('x',49)},context with {CycleId="test "},context with {CycleId="X\tX"},
            context with {VehicleProfileId=Guid.NewGuid().ToString("N")} })
            Invalid(()=>GraCycles.Review(cycle with {Context=invalid}),"Cycle metadata and scope");
        foreach(var bad in new[] { capture with {Schema="invalid"},capture with {Source="verified"},
            capture with {Modules=null!},capture with {Modules=[]},capture with {Modules=[module,module,module]},
            capture with {Sequences=null!},capture with {Sequences=Enumerable.Repeat(sequence,17).ToArray()},
            capture with {CapturedUtc="not-a-timeZ"},capture with {CapturedUtc="0001-01-01T00:00:00Z"},
            capture with {CapturedUtc="2026-01-01T10:00:00"} })
            Invalid(()=>GraRecording.Review(bad),"Strict capture shape and UTC");
        foreach (var invalid in new GraModule[] {null!,module with {Module="02"},module with {Responder="A"},module with {Responder="ZZZ"},
            module with {Responder="7ea"},module with {Responder="FFF"} })
            Invalid(()=>GraRecording.Review(capture with {Modules=[invalid],Sequences=[]}),"Reject malformed or unrelated identity");
        foreach (var bad in new[] {"", "F", "1Z", new string('A',8192), new string('0',16001) })
            Invalid(()=>GraRecording.Review(capture with {Modules=[module with { Part=new(module.Responder,bad) }],Sequences=[]}),"Malformed stored reply");
        void RejectSequence(GraSequence seq) => Invalid(()=>GraRecording.Review(capture with {Sequences=[seq]}),"Reject inconsistent GRA sequence");
        foreach (var bad in new GraSequence[] { null!,sequence with {Module=null!},sequence with {Module="03"},
            sequence with {Bindings=null!},sequence with {Bindings=[]},sequence with {Bindings=[binding,binding,binding]},
            sequence with {Bindings=[binding,binding]},sequence with {Phases=null!},sequence with {Phases=[phase]},
            sequence with {Module="16",Bindings=[binding with {Step="brake-pedal"}]} })
            RejectSequence(bad);
        foreach (var bad in new GraBinding[] {null!,binding with { Step="other" },binding with {Step="clutch"},
            binding with {DefinitionId=" "},binding with {DefinitionId=new string('x',81)},binding with {DefinitionId="x\ty"}})
            RejectSequence(sequence with {Bindings=[bad]});
        foreach (var bad in new GraPhase[] {null!,phase with {Milliseconds=-1},phase with {Milliseconds=int.MaxValue},
            phase with {Outcome="unexpected"},phase with {Outcome="reply",Reply=null},phase with {Outcome="missing",Reply=new("7E8","00")}})
            RejectSequence(sequence with {Phases=[bad, ..sequence.Phases[1..]]});
        var withBom=GraRecording.Parse([..Encoding.UTF8.Preamble,..JsonSerializer.SerializeToUtf8Bytes(capture,ReportJson.Options)]);
        check(GraRecording.Review(withBom,cycle.Catalog).Tracks.Length==GraCycles.Review(cycle).Tracks.Length,"BOM does not alter decoded capture");

        var catalog=cycle.Catalog;
        var definition=catalog.Signals[0];
        var ecu=definition.Ecu;
        foreach (var bad in new DefinitionCatalog[] {null!, catalog with {Schema="unknown"}, catalog with {Signals=null!},
            catalog with {Signals=[]}, catalog with {Signals=[definition,definition]},catalog with {Signals=Enumerable.Repeat(definition,257).ToArray()} })
            Invalid(()=>MeasurementDefinitions.Validate(bad),"No duplicate or unbounded definitions");
        foreach (var fingerprint in new EcuFingerprint[]{null!,ecu with { Module=new string('x',21)}, ecu with { PartNumber=" " },
            ecu with {SoftwareVersion="\n"},ecu with {Protocol="unknown"}})
        {
            Invalid(()=>MeasurementDefinitions.Validate(catalog with {Signals=[definition with {Ecu=fingerprint}]}),"Full fingerprint required");
            if(fingerprint!=null)Invalid(()=>MeasurementDefinitions.Profiles(catalog,fingerprint),"No matching malformed profile");
        }
        foreach (var bad in new SignalDefinition[] { null!,definition with {Id=" "},definition with {Label="x\ny"},
            definition with {Unit=new string('x',31)},definition with {Provenance=""},definition with {Validation="verified"},
            definition with {Validation="unverified"},definition with {PayloadBytes=0},definition with {PayloadBytes=4096},
            definition with {Width=0},definition with {Width=5},definition with {Offset=-1},definition with {Offset=definition.PayloadBytes},
            definition with {ByteOrder="middle"},definition with {Factor=0},definition with {Factor=double.NaN},definition with {Bias=double.PositiveInfinity},
            definition with {Bit=-1},definition with {Bit=definition.Width*8},definition with {Bit=0,Signed=true},
            definition with {Bit=0,Factor=2},definition with {Bit=0,Bias=1},definition with {ResponsePrefixHex=null!},
            definition with {ResponsePrefixHex=new string('A',16001)},definition with {ResponsePrefixHex=" "},
            definition with {ResponsePrefixHex="A"},definition with {ResponsePrefixHex="ZZ"} })
            Invalid(()=>MeasurementDefinitions.Validate(catalog with {Signals=[bad]}),"Invalid local signal metadata");
        var local = definition with { ResponsePrefixHex = "AA01", PayloadBytes = 4, Offset = 2,
            Width = 2, ByteOrder = "big", Bit = null, Signed = false, Factor = 0.5, Bias = -1 };
        DecodedSignal Decode(SignalDefinition signal, string hex) =>
            MeasurementDefinitions.Decode(catalog with { Signals = [signal] }, signal.Id, signal.Ecu, hex);
        check(Decode(local, "AA01FFFF").Value == 32766.5 &&
            Decode(local with { Signed = true }, "AA017FFF").Value == 16382.5 &&
            Decode(local with { ByteOrder = "little" }, "AA010001").Value == 127,
            "Unsigned maximum, signed positive maximum and little-endian scaling stay distinct");
        check(Decode(local with { Factor = double.MaxValue }, "AA010002") is { Value: null, Quality: "numeric-overflow" },
            "An overflow cannot become a finite signal");
        var uds = local with { Ecu = ecu with { Protocol = "uds" }, Validation = "unverified",
            ResponsePrefixHex = "621234", Offset = 3, PayloadBytes = 5 };
        check(Decode(uds, "6212340002") is { Source: "manual-unverified", Value: 0 } &&
            Decode(uds, "6212350002") is { Quality: "response-mismatch", Value: null },
            "An exact unverified prefix preserves zero and a different identifier stays unknown");
        foreach (var bad in new[] { local with { Offset = 1 }, uds with { ResponsePrefixHex = "6212" },
            uds with { ResponsePrefixHex = "611234" }, uds with { Offset = 2 } })
            Invalid(() => MeasurementDefinitions.Validate(catalog with { Signals = [bad] }), "Prefix and data must not overlap");
        Invalid(()=>MeasurementDefinitions.Parse(null!),"Missing definitions");
        Invalid(()=>MeasurementDefinitions.Parse(new string('x',MeasurementDefinitions.MaxBytes+1)),"Definitions byte limit");
    }
}
