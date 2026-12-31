using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Text;

internal static class GraCycleChecks
{
    private sealed class PastGuides(params GraGuideSource[] sources) : ICruiseGuideHistory
    {
        public IEnumerable<GraGuideSource> EarlierCruiseGuides(string profileId, string basis) => sources;
    }

    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action,string reason)
        {
            try { action(); } catch(InvalidDataException){check(true,"Cycle rejects "+reason);return;}
            check(false,"Cycle accepted "+reason);
        }
        foreach(var c in GraCycleLab.Cases)
            check(GraCycleLab.Passed(c.Id,GraCycleLab.Run(c.Id)),"Cycle comparison "+c.Id);
        check(NavigationCatalog.Search("Zündzyklen").Single().Index==8,"Find the signal monitor");
        var a=GraCycleLab.Example("set","A");
        var b=GraCycleLab.Example("set","B");
        var pair=GraCycles.Compare(a,b);
        GraCycle Report(GraCycle cycle,string state)=>cycle with {Context=cycle.Context with {ReportedCruise=state}};
        check(pair.Plan.Contrasts is [{Module:"01",Step:"set",FailedSlot:"B",Pattern:"failed-only"}] &&
            OfflineTestSheet.Cruise(pair).Contains("Nur bei gemeldetem Ausfall (B)"),"Directional SET result on sheet");
        check(GraCycles.Compare(b,a).Plan.Contrasts is [{FailedSlot:"A",Pattern:"failed-only"}],"Symptom follows record when reversed");
        var counter=GraCycles.Compare(Report(a,"failed"),Report(b,"working"));
        check(counter.Plan.Contrasts is [{FailedSlot:"A",Pattern:"working-only"}] &&
            counter.NextCheck.Contains("Bedienfolge") && !counter.NextCheck.Contains("Weiterleitung"),"Unexpected SET only when reported working is counterevidence");
        check(GraCycles.Compare(a,Report(b,"unknown")).Plan.Contrasts.Length==0 &&
            GraCycles.Compare(a,Report(b,"working")).Plan.Contrasts.Length==0,"No symptom comparison without different known reports");
        foreach(var scenario in new[]{"same","partial","gap","software"})
            check(GraCycleLab.Run(scenario).Plan.Contrasts.Length==0,"No invented symptom contrast "+scenario);
        check(GraCycleLab.Run("brake").Plan.Contrasts is [{Step:"brake-pedal",Pattern:"failed-only"}],"Brake contrast compares decoded polarity");
        var lows=GraCycles.Compare(a with {Context=a.Context with {SupplyVolts=11.79m}},b with {Context=b.Context with {SupplyVolts=15.501m}});
        check(lows.Plan.SupplyStops is ["A","B"] && lows.NextCheck.StartsWith("Stopp") && lows.Changed==1,
            "Manual supply warnings retain signal findings");
        check(!GraFollowUp.OutsideSupplyRange(null) && !GraFollowUp.OutsideSupplyRange(11.8m) &&
            !GraFollowUp.OutsideSupplyRange(15.5m),"Unknown is not out of range and boundaries inclusive");
        check(pair.Rows[1] is {Module:"16",Step:"set",State:"same"} && pair.NextCheck.Contains("Lenksäule"),
            "SET counterpart adjacent to changed engine value");
        check(GraCycles.Compare(b,a).A.Revision==pair.B.Revision && pair.B.Revision!=pair.A.Revision,
            "Chosen order and stable context-specific revision");
        var doc=ReportJson.Serialize(a);
        GraCycle Parse(string json)=>GraCycles.Parse(Encoding.UTF8.GetBytes(json));
        check(GraCycles.Compare(Parse(doc),b).A.Revision==pair.A.Revision,"Cycle JSON roundtrip");
        Reject(()=>Parse(doc.Insert(1,"\"capture\":{},")),"duplicate key");
        Reject(()=>Parse(doc.Insert(1,"\"live\":true,")),"additional properties");
        Reject(()=>GraCycles.Parse(new byte[1_000_001]),"oversized file");
        Reject(()=>GraCycles.Review(a with {Schema="v2"}),"unknown version");
        Reject(()=>GraCycles.Review(a with {Context=a.Context with {Conditions="engine-running"}}),"different conditions");
        Reject(()=>GraCycles.Review(a with {Context=a.Context with {ReportedCruise="confirmed"}}),"unknown report");
        Reject(()=>GraCycles.Review(a with {Context=a.Context with {SupplyVolts=-1}}),"negative voltage");
        Reject(()=>GraCycles.Review(a with {Context=a.Context with {CycleId=" "}}),"empty ID");
        Reject(()=>GraCycles.Compare(a,b with {Context=b.Context with {CycleId="demo-a"}}),"same cycle ID");
        Reject(()=>GraCycles.Compare(a,b with {Capture=a.Capture}),"same recording with new ID and report");
        Reject(()=>GraCycles.Compare(a,b with {Capture=b.Capture with {CapturedUtc="2026-01-02T08:30:00.000Z"}}),"same instant");
        Reject(()=>GraCycles.Review(a with {Capture=a.Capture with {Sequences=[]}}),"identity without phases");
        var unknown=b with {Context=b.Context with {SupplyVolts=null},Capture=b.Capture with {CapturedUtc=null}};
        check(GraCycles.Compare(a,unknown).B is {CapturedUtc:null,Context.SupplyVolts:null},"No invented time or voltage");
        var flat=GraCycles.Compare(a with {Capture=b.Capture with {CapturedUtc=a.Capture.CapturedUtc}},b);
        check(flat.Same==12 && flat.NextCheck.Contains("auffällige"),"Identical unexpected SET patterns require review");
        check(flat.Plan.Contrasts is [{Pattern:"both"}],"Anomaly in both recordings does not isolate failure");
        var withoutColumn=b with {Capture=b.Capture with {Modules=[b.Capture.Modules[0]],
            Sequences=b.Capture.Sequences.Where(s=>s.Module=="01").ToArray()}};
        check(GraCycles.Compare(a,withoutColumn) is {Changed:1,Incomplete:5,Same:6} mixed &&
            !mixed.NextCheck.Contains("wie erwartet"),"No inferred column reaction without evidence");
        var trimmed=GraCycles.Create(withoutColumn.Capture,b.Catalog,null,"trim","unknown",null);
        check(trimmed.Catalog.Signals.Count==6 && trimmed.Catalog.Signals.All(d=>d.Ecu.Module=="01"),
            "Private cycle omits unrelated definitions");
        // With identical ECU identities a missing binding still blocks the affected signal.
        var missingDefinition = b with { Catalog = b.Catalog with { Signals = b.Catalog.Signals.Where(d => d.Id != "01.set").ToArray() } };
        foreach (var review in new[] { GraCycles.Compare(a, missingDefinition), GraCycles.Compare(missingDefinition, a) })
            check(review is { Blocked: 1, Same: 11, Changed: 0 } &&
                review.Rows.Single(row => row.State == "blocked") is { Step: "set", ChangedPhases.Length: 0 },
                "Neither direction turns a missing definition into a signal difference");

        // Both brake channels stay inactive. They agree within the cycle but differ from the earlier pair.
        var normal = GraCycleLab.Example("same", "B");
        var brake = normal.Capture.Sequences.Single(s => s.Bindings.Length == 2);
        var idle = brake with { Phases = [brake.Phases[0], brake.Phases[1] with { Reply = brake.Phases[0].Reply }, brake.Phases[2]] };
        var stationary = normal with { Capture = normal.Capture with
            { Sequences = normal.Capture.Sequences.Select(s => s == brake ? idle : s).ToArray() } };
        var difference = GraCycles.Compare(a, stationary);
        check(difference is { Changed: 2, Blocked: 0, B.BrakeDifferences.Length: 0 } &&
            difference.NextCheck.Contains("Bremssignal unterscheidet") && difference.Rows.Take(2).All(r =>
                r.Step.StartsWith("brake-") && r.ChangedPhases is ["during"]),
            "Agreement within one brake pair does not hide a change between ignition cycles");
        check(!GraCycleLab.Passed("unknown", difference), "An unknown comparison fixture cannot pass");

        var seq=b.Capture.Sequences;
        var set=seq.Single(s=>s.Module=="01" && s.Bindings[0].Step=="set");
        GraCycle ReplaceSet(GraSequence replacement) => b with {Capture=b.Capture with
            {Sequences=seq.Select(s=>s==set?replacement:s).Reverse().ToArray()}};
        var inverted=ReplaceSet(set with {Bindings=[set.Bindings[0] with {ActiveHigh=false}]});
        check(GraCycles.Compare(a,inverted) is {Blocked:1,Changed:0,Same:11},"Changed polarity blocks only affected track");
        var absent=b with {Capture=b.Capture with {Sequences=seq.Where(s=>s!=set).ToArray()}};
        check(GraCycles.Compare(a,absent).Rows[0] is {State:"incomplete",B:null,UnknownPhases.Length:3},
            "Missing track remains missing");
        var changedDefinition=b with {Catalog=b.Catalog with {Signals=b.Catalog.Signals.Select(d=>
            d.Id=="01.set"?d with {Provenance="other source"}:d).ToArray()}};
        check(GraCycles.Compare(a,changedDefinition) is {Blocked:1,Changed:0},"Changed provenance blocks track");
        var pending=ReplaceSet(set with {Phases=[set.Phases[0],new(4500,"unsupported",null),set.Phases[2]]});
        var partialSet=ReplaceSet(set with {Phases=[set.Phases[0],set.Phases[1],new(set.Phases[2].Milliseconds,"timeout",null)]});
        var incompleteSet=GraCycles.Compare(a,partialSet);
        check(incompleteSet is {Changed:0,Incomplete:1,Plan.Contrasts.Length:0} &&
            !incompleteSet.NextCheck.Contains("Weiterleitung"),"Partial difference cannot isolate complete signal path");
        check(GraCycles.Compare(a,pending).Rows[0].B?.Points[1] is {Active:null,Quality:"unsupported"},
            "Unsupported phase remains distinct from timeout");
        var mod=b.Capture.Modules[0];
        var rerouted=Parse(ReportJson.Serialize(b).Replace("\"101\"","\"103\""));
        check(GraCycles.Compare(a,rerouted) is {Blocked:7,Same:5},"Different responder blocks only engine");
        var sw=b with {Capture=b.Capture with {Modules=[mod with {Software=new(mod.Responder,"62F18841")},b.Capture.Modules[1]]}};
        check(GraCycles.Compare(a,sw) is {Blocked:7,Same:5},"Unmatched software number blocks motor");
        var profile=Guid.NewGuid().ToString("N");
        Reject(()=>GraCycles.Review(a with {Context=a.Context with {VehicleProfileId=profile}}),"simulation linked to vehicle");
        // Construct fictional, unverified UDS-shaped input. No real signals or routes.
        GraCycle Local(GraCycle source,string id)
        {
            GraPhase ConvertPhase(GraPhase p)=>p.Reply is {} r?p with {Reply=r with {Hex="62ABCD"+r.Hex[2..]}}:p;
            var capture=source.Capture with {Source="offline-unverified",Sequences=source.Capture.Sequences
                .Select(s=>s with {Phases=s.Phases.Select(ConvertPhase).ToArray()}).ToArray()};
            var catalog=source.Catalog with {Signals=source.Catalog.Signals.Select(d=>d with
                {Ecu=d.Ecu with {Protocol="uds"},Validation="unverified",ResponsePrefixHex="62ABCD",PayloadBytes=4,Offset=3}).ToArray()};
            return GraCycles.Create(capture,catalog,id,source.Context.CycleId,"unknown",null);
        }
        Reject(() => GraCycles.Review(a with { Context = null! }), "missing context");
        Reject(() => GraCycles.Review(a with { Capture = null! }), "missing recording");
        Reject(() => GraCycles.Review(a with { Context = a.Context with { SupplyVolts = 40.01m } }), "implausible supply");
        foreach (var invalid in new[] { new string('a', 49), "suffix ", "a\tb" })
            Reject(() => GraCycles.Review(a with { Context = a.Context with { CycleId = invalid } }), "invalid cycle label");

        var x=Local(a,profile);
        var session = OBDetektiv.J2534.StandSessions.Create(profile, x.Context.CycleId, null, "unknown", "unknown", "none", "", null, null);
        Reject(() => OBDetektiv.J2534.StandSessions.Review(session with { Gra = Local(a, Guid.NewGuid().ToString("N")) }),
            "valid recording assigned to a different profile in the stand log");
        var y=Local(b,profile);
        Reject(() => GraCycleSeries.Build([a]), "single cycle as a series");
        Reject(() => GraCycleSeries.Build(Enumerable.Repeat(a, GraCycleSeries.Limit + 1).ToArray()), "oversized series");
        Reject(() => GraCycleSeries.Build([x, b]), "mixed sources in a series");
        Reject(() => GraCycleSeries.Build([x, Local(b, Guid.NewGuid().ToString("N"))]), "mixed vehicle profiles in a series");
        check(GraCycleSeries.Build([x, y]) is { Source: "offline-unverified", Cycles.Length: 2 } localSeries &&
            localSeries.ProfileId == profile && localSeries.Summary.Contains("Keine Ursache belegt"),
            "A consistent external series retains profile and evidential limits");
        check(GraCycles.Compare(x,y) is {Source:"offline-unverified",Changed:1,Same:11},"Matching unverified profiles stay unverified");
        StandSession GuidedStart(GraCycle cycle, string function) =>
            StandSessions.Create(profile, cycle.Context.CycleId, null, "on", function, "none", "", null,
                cycle with { Context = cycle.Context with { ReportedCruise = function } });
        var guided = StandSeries.Review([GuidedStart(x, "working"), GuidedStart(y, "failed")])
            .Answer("assignment", "unknown").Answer("transfer", "no");
        var continued = StandSeries.ResumeGuide(profile, guided.GuideBasis!, guided.GuideSnapshot(), guided.AnswerLog());
        StandSeries Earlier(string label, string day, bool swapTimes = false, GraCycle? second = null)
        {
            GraCycle At(GraCycle cycle, string slot, string hour) => cycle with
            {
                Context = cycle.Context with { CycleId = label + slot },
                Capture = cycle.Capture with { CapturedUtc = $"2020-01-{day}T{hour}:00:00Z" }
            };
            return StandSeries.Review([GuidedStart(At(x, "A", swapTimes ? "09" : "08"), "working"),
                GuidedStart(At(second ?? y, "B", swapTimes ? "08" : "09"), "failed")]);
        }
        GraGuideSource Stored(StandSeries s) => new(s.GuideBasis!, s.GuideSnapshot(), s.AnswerLog());
        CheckPastEvidence(GuidedStart(x, "working"), GuidedStart(Local(unknown, profile), "failed"),
            Earlier("Bezug", "04"), check);
        var old = Earlier("alt", "01").Answer("assignment", "yes");
        var evaluated = new DateTimeOffset(2020, 1, 3, 10, 0, 0, TimeSpan.Zero);
        var recent = Earlier("neu", "03").CompareHistory(new PastGuides(
            Stored(old), Stored(Earlier("Kopie", "01").Answer("assignment", "yes")),
            Stored(Earlier("ungeklärt", "02").Answer("assignment", "unknown")),
            Stored(old) with { Snapshot = "[]"u8.ToArray() }), evaluated);
        check(recent.History is { Compared: 1, Skipped: 3 } && recent.Guide!.Next?.Id == "assignment" &&
            !recent.Guide.Causes.Any(c => c.Evidence.Any(e => e.State == "history")),
            "Recheck the signal assignment before using history, skip duplicate, uncertain and damaged pairs");
        check(recent.HistorySummary.Contains("Erst nach bestätigter Zuordnung"),
            "Historical priority is conditional before the first assignment answer");
        var sameTimes = Earlier("Zeitgleich", "01", swapTimes: true).Answer("assignment", "yes");
        var incompatible = Earlier("Andere Definition", "02", second: Local(changedDefinition, profile))
            .Answer("assignment", "yes");
        var independent = Earlier("Vergleich", "05");
        var excluded = independent.CompareHistory(new PastGuides(Stored(old), Stored(sameTimes), Stored(incompatible)));
        check(excluded.History is { Compared: 1, Skipped: 2 } &&
            excluded.History.Patterns.All(p => p.Pairs.SequenceEqual(["altA / altB"])),
            "Exclude re-used capture times and incompatible signal definitions across earlier pairs");

        StandSeries WithPriorTransfer(string value) =>
            independent.CompareHistory(new PastGuides(Stored(old.Answer("transfer", value))), evaluated.AddDays(2));
        var agreement = WithPriorTransfer("yes");
        check(agreement.History!.Patterns.Where(p => p.Cause == "transfer").ToArray() is [{ Step: "set", Pairs.Length: 1 }],
            "A manual confirmation of SET is not a second historical finding");
        var contradictionHistory = WithPriorTransfer("no");
        check(contradictionHistory.History!.Patterns.Where(p => p.Cause == "transfer").ToArray() is [{ Against: true }],
            "A manual contradiction and SET become a single adverse pattern");

        // After the two leading questions, brake and origin have equal rank in this signal fixture.
        var signalSnapshot = independent.GuideSnapshot();
        StandSeries Replay(string assignment) => StandSeries.ResumeGuide(profile, independent.GuideBasis!, signalSnapshot,
            $"assignment={assignment},transfer=unknown,inhibit=unknown,*origin=no");
        var promoted = Replay("yes");
        check(promoted.AnswerLog().EndsWith("*origin=no") && promoted.Guide?.Next?.Id == "brake",
            "A confirmed signal pair permits a stored tie-break between equal checks");
        Reject(() => Replay("unknown"), "a stored tie-break with unresolved signal assignment");
        Reject(() => Replay("no"), "a stored tie-break after a rejected assignment");

        var matching = recent.Answer("assignment", "yes");
        check(matching.HistorySummary.Contains("Wiederkehrender Hinweis") && matching.Guide?.Next?.Id == "transfer" &&
            !matching.Answer("transfer", "no").HistorySummary.Contains("Wiederkehrender Hinweis"),
            "A distinct matching SET finding supports the signal path without overriding current contradictions");
        string priorSet = System.Net.WebUtility.HtmlEncode("Früher · SET");
        check(matching.Html().Contains(priorSet), "Report includes the historical SET finding");
        check(recent.Answer("assignment", "no").HistorySummary == "" &&
            !recent.Answer("assignment", "unknown").Html().Contains(priorSet),
            "Wrong or uncertain signal mapping cannot inherit historical priorities");
        var transfer = matching.Guide!.Causes.Single(c => c.Id == "transfer");
        var previousSet = matching.History!.Patterns.Single(p => p.Step == "set");
        check(previousSet.Results is [{ Reliability: GraReliability.Signal, AgeDays: 2, Recency: GraRecency.Recent }] &&
            matching.History.EvaluatedUtc == evaluated, "Signal age uses capture times even without ignition times");
        var corroborated = agreement.Answer("assignment", "yes");
        check(corroborated.History!.Priority(transfer) is { Count: 1, Basis.Reliability: GraReliability.SignalWithAnswer } &&
            corroborated.HistorySummary.Contains("manuellem Abgleich"), "A matching human answer corroborates SET without double counting");
        var expiredSet = Earlier("neu", "03").CompareHistory(new PastGuides(Stored(old)), evaluated.AddDays(90))
            .Answer("assignment", "yes");
        check(expiredSet.History!.Priority(transfer).Count == 0 && expiredSet.Html().Contains(priorSet) &&
            expiredSet.Guide!.Causes[0].Status == "supported-for-review", "Old SET stays visible without changing the present pair");
        var otherCommand = matching.History with { Patterns = [previousSet with { Step = "res" }] };
        check(otherCommand.Priority(transfer).Count == 0, "A different historical lever command cannot confirm SET");
        var damaged = Stored(old) with { Snapshot = "[]"u8.ToArray() };
        var limited = Earlier("Grenze", "04").CompareHistory(new PastGuides(Enumerable.Repeat(damaged, 33).ToArray()));
        check(limited.History is { Skipped: 32, Compared: 0, Limited: true } && limited.HistorySummary.Contains("Auswahl begrenzt"),
            "Bound historical work and disclose truncation even for invalid entries");
        check(continued is { Source: "offline-unverified", Pair.Signals.Changed: 1, Guide.Next.Id: "repeat-transfer" }
            && continued.Html() == guided.Html(), "Restored SET countercheck keeps phases, uncertainty and conflicting evidence");
        // Valid in-memory fields can exceed the file limit once non-ASCII text is JSON-escaped.
        var extra = x.Catalog.Signals[0] with { Label = new string('ü', 200), Provenance = new string('ä', 1000) };
        var padding = Enumerable.Range(0, 256 - x.Catalog.Signals.Count).Select(i => extra with { Id = $"unused-{i}" });
        var large = GuidedStart(x with { Catalog = x.Catalog with { Signals = [.. x.Catalog.Signals, .. padding] } }, "working");
        var largeSeries = StandSeries.Review([large, GuidedStart(y, "failed")]);
        check(largeSeries.GuideBasis != null && StandSessions.Encode(large).Length > StandSessions.MaxBytes,
            "An oversized start can still form a comparison in memory");
        Reject(() => largeSeries.GuideSnapshot(), "oversized individual start inside a guide");
        Reject(()=>Local(a,""),"missing profile");
        Reject(()=>GraCycles.Compare(x,b),"mixed sources");
        Reject(()=>GraCycles.Compare(x,Local(b,Guid.NewGuid().ToString("N"))),"mixed vehicle profiles");
        check(lows.Investigation is { Quality: null, Alternatives.Count: 0, Question: "Versorgung ungeklärt" },
            "Supply stop postpones any directional hypothesis");
        var reverse = GraCycles.Compare(b, a).Investigation;
        check(reverse.Next == pair.Investigation.Next && reverse.Alternatives.SequenceEqual(pair.Investigation.Alternatives) &&
            reverse.Revision == pair.B.Revision + "/" + pair.A.Revision, "Reversed cycle order preserves symptom direction");
        check(flat.Investigation is { Quality.Pairs: 6, Alternatives.Count: 2 } &&
            flat.Investigation.Alternatives[0].Against.Contains("stimmen überein"),
            "A constant anomaly in both cycles is counterevidence for the difference");
        foreach (var missing in new[] { GraCycles.Compare(a, absent), GraCycles.Compare(absent, a) })
            check(missing.Investigation is { Alternatives.Count: 0, Quality: { Pairs: 3, Complete: 3, Gaps.Count: 1 } },
                "One missing engine track retains just the column pairs on either side");
        GraCycle Keep(GraCycle cycle, string step, params string[] modules) => cycle with
        {
            Capture = cycle.Capture with
            {
                Sequences = cycle.Capture.Sequences.Where(s => modules.Contains(s.Module) &&
                    s.Bindings.Any(binding => binding.Step == step)).ToArray()
            }
        };
        var engineOnly = GraCycles.Compare(Keep(a, "set", "01"), Keep(b, "set", "01")).Investigation;
        check(engineOnly is { Alternatives.Count: 0, Quality: { Complete: 2, Pairs: 3, Gaps.Count: 1 } } &&
            engineOnly.Quality.Gaps[0].Contains("fehlt"), "No inference of column reaction from motor-only pair");
        var resumeOnly = GraCycles.Compare(Keep(a, "resume", "01", "16"), Keep(b, "resume", "01", "16")).Investigation;
        check(resumeOnly is { Quality: { Complete: 4, Pairs: 6 }, Alternatives.Count: 2 } &&
            resumeOnly.Question.Contains("RESUME", StringComparison.OrdinalIgnoreCase),
            "No fabricated SET when only RESUME was recorded");
        check(GraCycles.Compare(partialSet, a).Investigation is { Quality.Pairs: 5, Alternatives.Count: 0 },
            "A timeout on the first observation removes exactly one phase pair");

        Reject(() => GraRecording.Parse("null"u8), "null capture document");
        GraCapture Identity(GraModule m) => a.Capture with { Modules = [m], Sequences = [] };
        foreach (var invalid in new GraModule[] { null!, mod with { Responder = "12" }, mod with { Responder = "ab1" },
            mod with { Responder = "G12" }, mod with { Responder = "FFF" }, mod with { Module = "02" } })
            Reject(() => GraRecording.Review(Identity(invalid)), "invalid module or response address");
        foreach (var hex in new string[] { null!, "", " ", "01E", "GG", new('A', 8192), new(' ', 16001) })
            Reject(() => GraRecording.Review(Identity(mod with { Part = new(mod.Responder, hex) })),
                "invalid part-number response");
        foreach (var (hex, quality) in new[] { ("7F2278","pending"), ("7F2211","unsupported"),
            ("7F2212","unsupported"), ("7F2231","negative-31"), ("62F18941","unrelated") })
        {
            var review = GraRecording.Review(Identity(mod with { Part = new(mod.Responder, hex) }));
            check(review.Identities.Single().Part.Quality == quality && review.NextCheck.Contains("F187") &&
                review.Identities.Single().Candidate == null, "Identity remains incomplete for " + quality);
        }
        check(GraRecording.Review(Identity(a.Capture.Modules.Single(m => m.Module == "16"))).NextCheck.Contains("F187 und"),
            "Column identity alone cannot stand in for motor identity");
        foreach (var prefix in new[] { "62F187", "62F188", "62F189" })
            Reject(() => GraRecording.Review(x.Capture, x.Catalog with
            {
                Signals = x.Catalog.Signals.Select(d => d with { ResponsePrefixHex = prefix }).ToArray()
            }), "identity prefix as a switch reading");
        var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        Reject(()=>GraCycles.SaveNew(a,file+".txt"),"invalid output extension");
        GraCycles.SaveNew(x,file);
        try
        {
            bool refused=false;
            try { GraCycles.SaveNew(y,file); } catch(IOException){refused=true;}
            check(refused && GraCycles.Compare(GraCycles.Load(file),y).Changed==1,"Private cycle save never replaces a recording");
        }
        finally { File.Delete(file); }
    }

    private static void CheckPastEvidence(StandSession a, StandSession b, StandSeries current, Action<bool, string> check)
    {
        // Both ignition times are known. Only A has a signal timestamp.
        var asOf = new DateTimeOffset(2020, 1, 5, 10, 0, 0, TimeSpan.FromHours(1));
        var utc = asOf.ToUniversalTime();
        StandSeries Archive(int days)
        {
            string Stamp(int hour) => utc.AddDays(days).AddHours(hour)
                .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
            var cycle = a.Gra!;
            var timed = cycle with { Capture = cycle.Capture with { CapturedUtc = Stamp(0) } };
            return StandSeries.Review([a with { Gra = timed, IgnitionUtc = Stamp(-1) }, b with { IgnitionUtc = Stamp(1) }])
                .Answer("assignment", "yes");
        }

        GraPattern Finding(StandSeries earlier, string cause)
        {
            var source = new GraGuideSource(earlier.GuideBasis!, earlier.GuideSnapshot(), earlier.AnswerLog());
            var compared = current.CompareHistory(new PastGuides(source), asOf);
            var history = compared.History!;
            var pattern = history.Patterns.Single(p => p.Cause == cause);
            check(history is { Compared: 1, Skipped: 0 } && history.EvaluatedUtc.EqualsExact(utc) &&
                pattern.Pairs.SequenceEqual([$"{a.CycleId} / {b.CycleId}"]) && compared.Guide?.Next?.Id == "assignment",
                "One pair with a UTC evaluation time still requires assignment for " + cause);
            return pattern;
        }

        var prior = Archive(-3);
        var uncertain = prior.Answer("transfer", "unknown");
        var signal = Finding(uncertain, "transfer");
        check(signal.Step == "set" && signal.Results.Single() is { TimeB: null, AgeDays: null, Eligible: true,
                Recency: GraRecency.Unknown, Reliability: GraReliability.Signal } result && result.TimeA == utc.AddDays(-3) &&
            signal.Detail.Contains("B unbekannt"), "An ignition time cannot replace a missing capture time");

        var contradiction = Finding(prior.Answer("transfer", "no"), "transfer");
        check(contradiction.Against && contradiction.Results.Single().Reliability == GraReliability.Signal,
            "A manual contradiction is not corroboration");
        var brake = Finding(uncertain.Answer("inhibit", "unknown").Answer("brake", "no"), "brake");
        check(brake.Against && brake.Results.Single().Reliability == GraReliability.SignalWithAnswer,
            "A matching negative answer corroborates brake counterevidence");

        var manual = Finding(uncertain.Answer("inhibit", "yes").Answer("repeat-inhibit", "unknown"), "inhibit");
        var entry = manual.Results.Single();
        check(entry is { Reliability: GraReliability.Manual, Recency: GraRecency.Recent, AgeDays: 3 } &&
            entry.TimeA == utc.AddDays(-3).AddHours(-1) && entry.TimeB == utc.AddDays(-3).AddHours(1) &&
            manual.Detail.Contains("Zündzeiten"), "An uncertain repeat keeps manual weight and uses both ignition times");

        var future = Finding(Archive(3), "transfer");
        check(future.Results.Single() is { Recency: GraRecency.Future, Eligible: false, TimeB: null, AgeDays: null } &&
            future.Priority(1).Basis == null && future.Detail.Contains("Zeit in der Zukunft · ohne Gewicht"),
            "A future first capture remains visible but cannot influence priority");
    }
}
