using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Text;
using System.Text.Json;

internal static class OfflineStandMatrix
{
    private static void CheckGuide(Action<bool, string> check, Action<Action, string> invalid)
    {
        var a = StandSessions.Example("A");
        var b = StandSessions.Example("B");
        StandSeries Example(string scenario) => StandSeries.Review([b with { Gra = GraCycleLab.Example(scenario, "B") }, a]);
        var start = Example("set");
        check(start.Guide is { Next.Id: "assignment", Causes: [{ Id: "transfer", Status: "supported-for-review" }, ..] } &&
            GraGuide.Reason(start.Guide.Causes[0]).Contains("SET"), "Use actual working/failed slots, not file order, for transfer");
        var aligned = start.Answer("assignment", "yes");
        check(aligned.Guide?.Next?.Id == "transfer" && start.Guide?.Answers.Length == 0,
            "Ask about the supported cause after checking provenance without changing prior evidence");
        var conflict = aligned.Answer("transfer", "no");
        check(conflict.Guide?.Next?.Id == "repeat-transfer" && conflict.Guide.Causes[0].Status == "mixed" &&
            conflict.Html().Contains("Widerspruch") && conflict.Html().Contains("Nein"), "Keep both sides of conflicting evidence in print");
        check(conflict.Undo().Guide?.Next?.Id == "transfer" && conflict.Undo().Undo().Guide?.Next?.Id == "assignment" &&
            start.Undo() == start, "Undo rebuilds the exact prior questions");
        var revised = conflict.Answer("repeat-transfer", "unknown").Answer("inhibit", "yes");
        check(revised.Guide?.Next?.Id == "repeat-inhibit" && revised.Guide.Causes[0].Id == "inhibit" &&
            revised.Guide.Causes.Single(c => c.Id == "transfer").Status == "mixed", "New independent lead outranks disputed transfer");
        var paused = start.Answer("assignment", "no");
        check(paused.Guide is { Next: null, Causes.Length: 0 } && paused.Undo().Guide?.Causes.Length == 4,
            "Withdraw ranking on mismatched assignment");
        invalid(() => paused.Answer("transfer", "yes"), "No answers after pause");
        invalid(() => start.Answer("transfer", "yes"), "No skipped checks");
        invalid(() => start.Answer("assignment", "invalid"), "Refuse unknown values");
        var brakes = Example("brake").Answer("assignment", "unknown");
        check(brakes.Guide is { Next.Id: "brake", Causes: [{ Id: "brake", Status: "supported-for-review" }, ..] } &&
            brakes.Guide.Advice.Contains("vorläufig"), "Compare complete paired brake responses and keep uncertainty");
        foreach (var scenario in new[] { "partial", "gap", "software", "same" })
            check(Example(scenario).Guide!.Causes.All(c => c.Status != "supported-for-review"),
                "Do not localize a failure from " + scenario);

        var column = GraLab.Example("column").Capture;
        var both = b.Gra!.Capture with
        {
            Sequences = [.. b.Gra.Capture.Sequences.Where(s => s.Module == "01"), .. column.Sequences.Where(s => s.Module == "16")]
        };
        var input = StandSeries.Review([a, b with { Gra = b.Gra with { Capture = both } }]);
        check(input.Guide!.Causes[0].Id == "origin" && input.Guide.Causes[0].Status == "supported-for-review" &&
            input.Guide.Causes.Single(c => c.Id == "transfer").Status == "open", "Do not count upstream loss as a second transfer failure");
        var unusual = a with { Gra = a.Gra! with { Capture = b.Gra.Capture with { CapturedUtc = a.Gra.Capture.CapturedUtc } } };
        foreach (var failed in new[] { b, b with { Gra = GraCycleLab.Example("same", "B") } })
            check(StandSeries.Review([unusual, failed]).Guide!.Causes.Single(c => c.Id == "transfer").Status == "counterevidence",
                "Atypical transfer at working start is counterevidence");

        var manual = StandSeries.Review([a with { Gra = null }, b with { Gra = null }]);
        check(manual.Guide!.Causes.All(c => c.Status == "open") && manual.Guide.Next?.Id == "inhibit",
            "No fabricated findings for driver-only observations");
        var finished = manual;
        foreach (var id in new[] { "inhibit", "brake", "origin", "transfer" })
            finished = finished.Answer(id, "unknown");
        check(finished.Guide is { Next: null, Answers.Length: 4 } && finished.Guide.Causes.All(c => c.Status == "open") &&
            finished.Guide.Advice.Contains("Keine Ursache"), "Unclear results stay open and the guide terminates");
        invalid(() => finished.Answer("transfer", "yes"), "No answer after final step");
        var stopped = StandSeries.Review([a, b with { Stop = "supply" }]);
        check(stopped.Guide == null && StandSeries.Review([a, b with { LeverBefore = "off" }]).Guide == null,
            "Stop or missing match excludes ranking and guided checks");
        invalid(() => stopped.Answer("assignment", "yes"), "Never bypass a stop");
        var pausedHtml = System.Net.WebUtility.HtmlDecode(paused.Html());
        check(ReferenceEquals(stopped.Undo(), stopped) && pausedHtml.Contains("Prüfung angehalten") &&
            !pausedHtml.Contains("Mögliche Ursache"), "A pause removes the ranking and undo cannot bypass a stop");

        StandSeries Finish(string repeat)
        {
            var report = manual.Answer("inhibit", "yes").Answer("repeat-inhibit", repeat);
            foreach (var id in new[] { "brake", "origin", "transfer" }) report = report.Answer(id, "unknown");
            return report;
        }
        check(Finish("yes").Guide!.Advice.Contains("Prüffokus") &&
            Finish("no").Guide!.Advice.Contains("Widersprüchliche Angaben"),
            "The conclusion distinguishes corroboration from conflicting follow-up evidence");
        // A report copy without the underlying pair must not recover signal evidence on answer or undo.
        var detached = manual with { Pair = null };
        var answered = detached.Answer("inhibit", "unknown");
        check(answered.Guide?.Next?.Id == "brake" && answered.Undo().Guide?.Next?.Id == "inhibit" &&
            answered.Guide.Causes.All(c => c.Status == "open"), "Unassigned answers stay manual");
        CheckCounterchecks(check);
        CheckUndoTree(check, "manual", manual, 625);
        foreach (var (id, _) in GraCycleLab.Cases)
            CheckUndoTree(check, id, Example(id), id is "set" or "brake" ? 1751 : 1251);
    }

    // Four questions have five possible outcomes each (no, unknown, or yes with three follow-ups).
    // An existing supporting observation also requires a follow-up on "no", giving seven outcomes.
    // With signals, the first answer either pauses the guide or opens one of two full subtrees.
    private static void CheckUndoTree(Action<bool, string> check, string scenario, StandSeries start, int expected)
    {
        int Visit(StandSeries current)
        {
            var before = current.Guide!;
            if (before.Next is not { } step) return 1;
            var journal = before.Answers.ToArray();
            if (journal.Length >= 9 || journal.Any(a => a.Step.Id == step.Id))
                throw new InvalidOperationException($"Repeated guide question in {scenario}: {step.Id}");

            int leaves = 0;
            foreach (var value in new[] { "yes", "no", "unknown" })
            {
                var next = current.Answer(step.Id, value);
                var after = next.Guide!;
                var restored = next.Undo();
                if (!after.Answers.SequenceEqual(journal.Append(new GraAnswer(step, value))) ||
                    !before.Answers.SequenceEqual(journal) || !ReferenceEquals(next.Pair, start.Pair) ||
                    !ReferenceEquals(restored.Pair, start.Pair) || restored.Guide is not { } prior ||
                    !prior.Answers.SequenceEqual(journal) || prior.Next != step || prior.Advice != before.Advice ||
                    prior.Causes.Length != before.Causes.Length ||
                    !prior.Causes.Zip(before.Causes).All(pair =>
                        pair.First.Evidence.SequenceEqual(pair.Second.Evidence) &&
                        pair.First with { Evidence = pair.Second.Evidence } == pair.Second))
                {
                    var path = string.Join(", ", journal.Select(a => a.Step.Id + "=" + a.Value));
                    throw new InvalidOperationException($"Guide undo mismatch in {scenario} after [{path}] {step.Id}={value}");
                }
                leaves += Visit(next);
            }
            return leaves;
        }

        int completed = Visit(start);
        check(start.Guide is { Answers.Length: 0 } && ReferenceEquals(start.Undo(), start) && completed == expected,
            $"Guide {scenario} restores question, ranking and evidence across {completed} answer paths (expected {expected})");
    }

    private static void CheckCounterchecks(Action<bool, string> check)
    {
        static GraCycle Cycle(string scenario, string slot, Func<GraSequence, bool>? keep = null)
        {
            var cycle = GraCycleLab.Example("same", slot);
            var capture = GraLab.Example(scenario).Capture;
            return cycle with { Capture = capture with
            {
                CapturedUtc = cycle.Capture.CapturedUtc,
                Sequences = keep == null ? capture.Sequences : capture.Sequences.Where(keep).ToArray()
            } };
        }
        static HypothesisEvidence[] Read(GraCycle a, GraCycle b) =>
            GraCountercheckEvidence.Read(GraCycles.Compare(a, b)).ToArray();

        var working = Cycle("expected", "A");
        var failed = Cycle("expected", "B");
        foreach (var module in new[] { "01", "16" })
        {
            bool Only(GraSequence s) => s.Module == module;
            var partial = Read(Cycle("expected", "A", Only), Cycle("expected", "B", Only));
            check(partial.Count(e => e.Id == "transfer" && e.Relation == "unknown") == 5 &&
                partial.All(e => e.Relation != "supports"), "A single ECU cannot localize a transfer fault in " + module);
        }
        check(Read(working, Cycle("column", "B")).Any(e => e is { Id: "origin", State: "set", Relation: "context" }) &&
            Read(Cycle("column", "A"), failed).Any(e => e is { Id: "origin", State: "set", Relation: "against" }),
            "An isolated column discrepancy is context in B and counterevidence in A");
        check(Read(Cycle("brake", "A"), failed).Any(e => e is { Id: "brake", State: "brake-pedal", Relation: "against" }) &&
            Read(Cycle("brake-gap", "A"), failed).Any(e => e is { Id: "brake", Relation: "unknown" }),
            "An abnormal brake signal during working cruise differs from incomplete brake evidence");

        // Keep the synthetic motor SET bit active after the button was released.
        var phases = failed.Capture.Sequences.Single(s => s.Module == "01" && s.Bindings[0].Step == "set").Phases;
        phases[2] = phases[2] with { Reply = phases[1].Reply };
        check(Read(working, failed).Single(e => e.Id == "transfer" && e.State == "set").Relation == "context",
            "A late release is not a missing motor response");

        var pair = GraCycleLab.Run("set");
        var damaged = pair with { Rows = pair.Rows.Where(r => r.Step != "brake-light").ToArray() };
        check(GraCountercheckEvidence.Read(damaged).Single(e => e.Id == "brake").Relation == "unknown",
            "A missing row overrides the stored brake comparison labels");
        CheckMissingCommands(check);
    }

    private static void CheckMissingCommands(Action<bool, string> check)
    {
        // Test a lost track in an original capture and a missing side in an already labelled comparison.
        foreach (var scenario in new[] { "same", "set" })
        foreach (var module in new[] { "01", "16" })
        foreach (var slot in new[] { "A", "B" })
        {
            var a = GraCycleLab.Example(scenario, "A");
            var b = GraCycleLab.Example(scenario, "B");
            GraCycle WithoutSet(GraCycle cycle) => cycle with
            {
                Capture = cycle.Capture with
                {
                    Sequences = cycle.Capture.Sequences.Where(s =>
                        s.Module != module || s.Bindings[0].Step != "set").ToArray()
                }
            };
            var incomplete = slot == "A" ? GraCycles.Compare(WithoutSet(a), b) : GraCycles.Compare(a, WithoutSet(b));
            var original = GraCycles.Compare(a, b);
            bool Target(GraComparisonRow row) => row.Module == module && row.Step == "set";
            var stale = original with
            {
                Rows = original.Rows.Select(row => !Target(row) ? row :
                    slot == "A" ? row with { A = null } : row with { B = null }).ToArray()
            };
            foreach (var report in new[] { incomplete, stale })
            {
                var track = report.Rows.Single(Target);
                var evidence = GraCountercheckEvidence.Read(report).Where(e => e.Id == "transfer").ToArray();
                check(track.ComparisonState == "incomplete" && evidence is [{ State: "set", Relation: "unknown" }] &&
                    GraGuide.Build(report, []).Causes.Single(c => c.Id == "transfer").Status == "open",
                    $"Missing SET in {slot}/{module} stays unknown for {scenario} with row label {track.State}");
            }
        }
    }

    private static void CheckSeries(Action<bool, string> check, Action<Action, string> invalid)
    {
        var a = StandSessions.Example("A");
        var b = StandSessions.Example("B");
        var third = a with { CycleId = "C", Supply = null, Gra = null, IgnitionUtc = "2026-01-02T15:50:00Z" };
        var missing = third with { CycleId = "D", LeverBefore = "off", ReportedCruise = "unknown", IgnitionUtc = null };
        var result = StandSeries.Review([third, b, missing, a]);
        check(NavigationCatalog.Search("Starts vergleichen").Any(p => p.Index == 2),
            "Find start comparison under cruise control");
        check(StandSeries.Review([third, b]).NextCheck.Contains("Für A fehlen") &&
            StandSeries.Review([a, b with { Gra = null }]).NextCheck.Contains("Für B fehlen"),
            "Name the absent side of the workshop comparison");
        check(result.Pair is { Signals.Changed: 1 } && result.Pair.A.CycleId == a.CycleId &&
            result.Pair.B?.CycleId == b.CycleId && result.Counts.Contains(new StandCounts("EIN", 2, 1, 0, 0)) &&
            result.Counts.Contains(new StandCounts("AUS", 0, 0, 1, 0)), "Prefer complete evidence and separate unknown outcomes");

        var manualA = a with { Supply = null, Gra = null };
        var manualB = b with { Supply = null, Gra = null };
        var pair = StandSeries.Review([manualB, manualA, third]).Pair;
        check(pair is { A.CycleId: "C", Signals: null } && pair.B?.CycleId == b.CycleId,
            "Prefer nearest documented ignition without inventing signals");
        check(StandSeries.Review([manualB, third with { LeverBefore = "off" }]).Pair == null &&
            StandSeries.Review([manualB with { LeverBefore = "unknown" }, third with { LeverBefore = "unknown" }]).Pair == null,
            "Different or unknown lever positions do not form a countercheck");
        check(StandSeries.Review([manualA, third]).NextCheck.Contains("Ausfall") &&
            StandSeries.Review([manualB, missing]).NextCheck.Contains("funktionierend") &&
            StandSeries.Review([missing, third with { ReportedCruise = "unknown" }]).NextCheck.Contains("offen"),
            "Suggest the missing driver observation");

        var undated = manualB with { CycleId = "B", IgnitionUtc = null };
        check(StandSeries.Review([undated, manualA, manualB]).Pair?.B?.CycleId == b.CycleId &&
            StandSeries.Review([manualA, undated]).Pair?.B is { IgnitionUtc: null },
            "An undated failure ranks after a timed pair but is still usable on its own");
        var partial = GraCycleLab.Example("gap", "B");
        var near = manualB with
        {
            CycleId = "Near", IgnitionUtc = "2026-01-02T08:55:00Z",
            Gra = partial with
            {
                Context = partial.Context with { CycleId = "Near" },
                Capture = partial.Capture with { CapturedUtc = "2026-01-02T09:00:00Z" }
            }
        };
        var gap = StandSeries.Review([a, near]);
        check(gap.Pair is { A.Supply: not null, B.Supply: null, Signals.Incomplete: 1, Signals.Changed: 0 } &&
            !gap.Pair.Findings.Any(f => f.Contains("Adapterwege")),
            "Missing voltage is not a second adapter and a signal timeout is not a change");
        check(StandSeries.Review([a, near, b]).Pair?.B?.CycleId == b.CycleId,
            "One missing signal phase outweighs the shorter time between starts");
        var observation = StandSessions.Review(manualA);
        var single = result with { Pair = observation };
        check(single.Selection == "", "A single observation cannot label a second start as failed");
        // SelectPair always returns two starts. Exercise the formatter's defensive fallback separately
        // with a real single-start review, without changing production visibility or the selector.
        var followUp = typeof(StandSeries).GetMethod("FollowUp",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .CreateDelegate<Func<StandSessionReview, string>>();
        check(followUp(observation) == StandSeries.Review([manualA, manualB]).NextCheck,
            "Without either capture, a single review cannot imply that B provided signals");

        var halted = StandSeries.Review([a, b, third with { Stop = "communication" }, missing with { Stop = "release" }]);
        check(halted.Pair == null && halted.Stops[0] is { Kind: "release", Slot: "D" } &&
            halted.Counts.Sum(c => c.Stopped) == 2 && halted.Counts.Sum(c => c.Working) == 1,
            "A stop elsewhere in the selection takes precedence over a usable pair");
        var stoppedSheet = System.Net.WebUtility.HtmlDecode(halted.Html());
        check(halted.Selection == "" && !stoppedSheet.Contains("Gegenprobe") &&
            halted.Stops.All(stop => stoppedSheet.Contains(stop.Summary)) && stoppedSheet.Contains("unbekannt"),
            "The sheet keeps both stop instructions and the unknown ignition time without suggesting a pair");
        var profile = Guid.NewGuid().ToString("N");
        var local = StandSessions.Create(profile, "<unsafe>", null, "on", "working", "none", "private note", null, null);
        var localB = local with { CycleId = "two", ReportedCruise = "failed" };
        var localSeries = StandSeries.Review([localB, local]);
        check(localSeries.Context.Contains(profile) && localSeries.NextCheck.Contains("Für A und B fehlen"),
            "Show the local profile and request both missing signal captures");
        string html = localSeries.Html();
        check(html.Contains("&lt;unsafe&gt;") && !html.Contains(profile) && !html.Contains("private note") &&
            html.Contains("Manuell zugeordnet"), "Encoded stand sheet omits profile ID and private notes");
        invalid(() => StandSeries.Review([a]), "Single file is not a series");
        var full = Enumerable.Range(1, 32).Select(i => missing with { CycleId = $"Start {i}" }).ToArray();
        check(StandSeries.Review(full).Counts.Single() is { Unknown: 32, Stopped: 0 },
            "The maximum series keeps all 32 unknown observations separate from stops");
        invalid(() => StandSeries.Load(new string[33]), "Limit count before reading");
        invalid(() => StandSeries.Review([a, b, local]), "Mixed stand sources");
        invalid(() => StandSeries.Review([local, localB with { VehicleProfileId = Guid.NewGuid().ToString("N") }]),
            "Mixed stand profiles");
        invalid(() => StandSeries.Review([a, b, missing, missing with { CycleId = "d" }]), "Duplicate outside candidate pair");
        invalid(() => StandSeries.Review([a, b, missing with { IgnitionUtc = a.IgnitionUtc }]), "Repeated ignition");
        invalid(() => StandSeries.Review([a, b, missing with { Supply = a.Supply }]), "Repeated supply evidence");
        invalid(() => StandSeries.Review([a, b, missing with { IgnitionUtc = "2026-01-02T08:25:30Z" }]),
            "An unselected cycle overlaps the first supply reading");
        invalid(() => StandSeries.Review([a, b, third with
        {
            IgnitionUtc = null, Gra = a.Gra! with { Context = a.Gra!.Context with { CycleId = third.CycleId } }
        }]), "Renaming a repeated signal capture cannot create another start");
    }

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
        CheckSeries(check, Invalid);
        CheckGuide(check, Invalid);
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
