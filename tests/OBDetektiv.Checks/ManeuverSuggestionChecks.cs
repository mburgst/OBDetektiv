using OBDetektiv.Core;

internal static class ManeuverSuggestionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // Each row is a separately timed recording. The two sections in a row are never two votes.
        var visit = new VisitSnapshot(Guid.NewGuid(), null, DateTimeOffset.UnixEpoch, VisitOrigin.Example, "Demo",
            "", "", "", "", null, "", null, null, null, null);
        var template = Telemetry.MakeDemo(1);

        VisitSnapshot Row(Func<int, int, Dictionary<string, double?>> readings, int row, int sections, bool? paired = null)
        {
            var frames = new List<TelemetryFrame>();
            for (int section = 0; section < sections; section++)
            {
                var data = readings(row, section);
                for (int i = 0; i < 6; i++)
                {
                    var time = visit.Started.AddMinutes(row).AddSeconds(section * 15 + i);
                    var values = ObdMode01.Live(true).Where(p => data.ContainsKey(p.Key)).Select(p =>
                        new Measurement(p.Key, p.Label, p.Unit, data[p.Key], data[p.Key] == null ? "no-response" : "ok")
                        {
                            ReceivedUtc = paired == null || data[p.Key] == null ? null :
                                p.Key == "baro" && paired == false ? time.AddMilliseconds(-1) : time
                        }).ToArray();
                    frames.Add(new(time, values));
                }
            }
            var recording = template with { Source = paired == null ? ElmLive.SimulationSource : ElmLive.Source, Frames = frames };
            Telemetry.Validate(recording);
            return visit with { Recording = new(Guid.NewGuid(), recording) };
        }

        ManeuverRecurrence Compare(Func<int, int, Dictionary<string, double?>> readings, int rows = 3,
            int sections = 1, bool? paired = null)
        {
            return ManeuverRecurrence.Analyze(visit, false, 0,
                Enumerable.Range(0, rows).Select(i => ((long)i + 1, Row(readings, i, sections, paired))));
        }

        static Dictionary<string, double?> Drive() => new()
        {
            ["speed"] = 80, ["rpm"] = 2100, ["load"] = 85, ["coolant"] = 88, ["voltage"] = 14,
            ["iat"] = 32, ["map"] = 180, ["maf"] = 60, ["baro"] = 100, ["egr-cmd"] = 25
        };

        static ManeuverCheckSuggestion Suggest(ManeuverRecurrence review, string id, string cause)
        {
            var finding = review.Findings.First(f => f.MetricId == id);
            var results = finding.Hypotheses.Select(h => h.Id == cause ? h :
                h.WithResult(new(CheckOutcome.Inconclusive, "private note", DateTimeOffset.UnixEpoch)));
            var current = finding with { Hypotheses = ManeuverHypothesis.RankBySupport(results) };
            return current.Plan.Suggestion ?? throw new Exception($"Missing suggestion for {id} / {cause}");
        }

        static Dictionary<string, double?> Air(int row, int section)
        {
            var d = Drive();
            if (section == 1) d["load"] = 40;
            else if (row > 0) { d["map"] = 140; d["maf"] = 40; }
            return d;
        }

        var joint = Compare(Air, sections: 2);
        var pressure = joint.Findings.Single(f => f.MetricId == "map");
        check(pressure.Plan.Suggestion is { CauseId: "air-path", Outcome: CheckOutcome.Supports } proposal &&
            proposal.Evidence.Contains("-40 kPa") && proposal.Evidence.Contains("-20 g/s") &&
            proposal.Evidence.Contains("Geringere Last") && pressure.Hypotheses.All(h => h.Result == null) &&
            proposal == Suggest(joint, "map", "air-path") && Suggest(joint, "maf", "air-path").Outcome == proposal.Outcome,
            "The same high-load trend and clean lighter-load controls support both channels without recording a result");
        check(Suggest(Compare(Air), "map", "air-path") is { Outcome: CheckOutcome.Inconclusive } missing &&
            missing.Reason.Contains("geringerer Last"), "Strong initial rank never substitutes for the missing lower-load control");

        var shared = Compare((r, s) =>
        {
            var d = Air(r, 0);
            if (s == 1) d["load"] = 50;
            return d;
        }, sections: 2);
        check(Suggest(shared, "map", "air-path").Outcome == CheckOutcome.Contradicts,
            "Repeated losses at both loads contradict an exclusively high-load pattern");
        foreach (double? bad in new double?[] { null, 300, 112 })
        {
            var partial = Compare((r, s) =>
            {
                var d = Air(r, s);
                if (r == 2 && s == 1) d["baro"] = bad;
                return d;
            }, sections: 2);
            var suggestion = Suggest(partial, "map", "air-path");
            check(suggestion.Outcome == CheckOutcome.Inconclusive &&
                (bad != null || suggestion.Evidence.Contains("no-response")),
                $"A missing, invalid or shifted air pressure control blocks support ({bad})");
        }
        check(Suggest(joint, "map", "conditions").Outcome == CheckOutcome.Contradicts &&
            Suggest(joint, "map", "reference").Outcome == CheckOutcome.Inconclusive &&
            Suggest(Compare(Air, rows: 4), "map", "reference").Outcome == CheckOutcome.Supports,
            "Atypical reference needs at least three mutually similar peers, independent of the conditions check");

        ManeuverRecurrence WithCommand(double? command) => Compare((r, _) =>
        {
            var d = Drive();
            if (r != 0) { d["egr-cmd"] = command; d["maf"] = 80; d["egr-error"] = 14; }
            else d["egr-error"] = 0;
            return d;
        });
        var changed = WithCommand(45);
        var unchanged = WithCommand(25);
        check(Suggest(changed, "maf", "air-control").Outcome == CheckOutcome.Supports &&
            Suggest(unchanged, "maf", "air-control").Outcome == CheckOutcome.Contradicts &&
            Suggest(WithCommand(null), "maf", "air-control").Outcome == CheckOutcome.Inconclusive &&
            Suggest(changed, "egr-error", "conditions").Outcome == CheckOutcome.Supports &&
            Suggest(changed, "egr-error", "egr-control").Outcome == CheckOutcome.Inconclusive &&
            Suggest(unchanged, "egr-error", "egr-control").Outcome == CheckOutcome.Supports,
            "Command changes have different implications for operating conditions, airflow and EGR feedback");

        ManeuverRecurrence Stopped(bool? paired, bool offset) => Compare((r, _) =>
        {
            var d = Drive();
            d["rpm"] = d["load"] = d["speed"] = 0;
            d["map"] = r == 0 ? 100 : 85;
            d["baro"] = offset ? 100 : d["map"];
            return d;
        }, paired: paired);
        var same = Stopped(true, false);
        var biased = Stopped(true, true);
        check(Suggest(same, "map", "pressure-reference").Outcome == CheckOutcome.Supports &&
            Suggest(same, "map", "measurement").Outcome == CheckOutcome.Contradicts &&
            Suggest(biased, "map", "pressure-reference").Outcome == CheckOutcome.Contradicts &&
            Suggest(biased, "map", "measurement").Outcome == CheckOutcome.Supports,
            "Time-matched engine-off pressures distinguish a common offset from a single channel offset");
        check(Suggest(Stopped(false, false), "map", "pressure-reference").Outcome == CheckOutcome.Inconclusive &&
            Suggest(Stopped(null, true), "map", "measurement").Outcome == CheckOutcome.Inconclusive,
            "Different or unknown individual response times cannot establish a simultaneous pressure check");

        var inconsistent = Compare((r, s) =>
        {
            var d = Air(r, s);
            if (r == 3 && s == 0) d["map"] = 220;
            return d;
        }, rows: 4, sections: 2);
        check(Suggest(inconsistent, "map", "air-path").Outcome == CheckOutcome.Inconclusive,
            "An opposite pressure reading prevents a favorable verdict based on same-direction hits alone");
        var incomplete = Compare((r, s) =>
        {
            var d = Air(r, s);
            if (r == 2) d["ambient"] = null;
            return d;
        }, sections: 2);
        check(Suggest(incomplete, "map", "air-path").Outcome == CheckOutcome.Inconclusive,
            "An incomplete reported context channel is not equivalent to stable conditions");

        var fuel = Compare((r, s) =>
        {
            var d = Drive();
            if (s == 0) { d["speed"] = 0; d["rpm"] = 800; d["load"] = 20; }
            d["fuel-rate"] = s == 1 ? 8 : r == 0 ? 1 : 1.5;
            return d;
        }, sections: 2);
        check(Suggest(fuel, "fuel-rate", "fuel-demand").Outcome == CheckOutcome.Supports,
            "Stable loaded sections provide the countercheck for warm idle fuel consumption");

        var limited = Compare((r, _) =>
        {
            var d = Drive();
            d["rail"] = r == 0 ? 400 : 600;
            d["stft1"] = r == 0 ? 0 : 20;
            d["ltft2"] = 25;
            if (r > 0) { d["voltage"] = 13; d["coolant"] = 80; d["iat"] = 42; }
            return d;
        });
        var mixture = Suggest(limited, "stft1", "mixture");
        check(mixture.Outcome == CheckOutcome.Inconclusive && mixture.Evidence.Contains("Bank 1") &&
            !mixture.Evidence.Contains("Bank 2") && mixture.Evidence.Contains("fehlt"),
            "A different trim bank never supplies missing evidence");
        foreach (var (id, cause, word) in new[] { ("rail", "rail-control", "Sollwert"), ("voltage", "supply", "Batterie"),
            ("iat", "thermal", "Standzeit"), ("coolant", "cooling", "Kaltstart"), ("rail", "measurement", "unabhängig") })
        {
            var s = Suggest(limited, id, cause);
            check(s.Outcome == CheckOutcome.Inconclusive && s.Reason.Contains(word) &&
                s.Evidence.Contains(ObdMode01.Find(id)!.Unit), $"Missing external evidence for {cause} is explicit");
        }

        var gap = Compare(Air);
        int number = gap.Findings.Select((f, i) => (f.MetricId, Number: i + 1)).Single(x => x.MetricId == "map").Number;
        var request = gap.Findings[number - 1].Plan.Capture!;
        check(request is { CauseId: "air-path", Kind: ManeuverCaptureKind.Recording, Extended: true } &&
            request.Channels.Select(c => c.Id).SequenceEqual(["map", "maf", "baro", "speed", "rpm", "load", "coolant"]) &&
            pressure.Plan.Capture == null && inconsistent.Findings.Single(f => f.MetricId == "map").Plan.Capture == null,
            "Missing lower-load sections trigger a focused request, complete or conflicting measurements alone do not");
        check(incomplete.Findings.Single(f => f.MetricId == "map").Plan.Capture!.Channels
                .Any(c => c.Id == "ambient" && c.Missing) &&
            WithCommand(null).Findings.Single(f => f.MetricId == "maf").Plan.Capture!.Channels
                .Any(c => c.Id == "egr-cmd" && c.Missing),
            "A missing condition or AGR command is named explicitly, with the channels required to check it");

        var basic = Enumerable.Range(0, 3).Select(i =>
        {
            var row = Row(Air, i, 1);
            var frames = row.Recording!.Value.Frames.Select(f => f with
            {
                Values = f.Values.Where(m => m.Id is not ("baro" or "egr-cmd"))
                    .Select(m => m with { Quality = "synthetic" }).ToArray()
            }).ToArray();
            return ((long)i + 1, row with { Recording = new(Guid.NewGuid(), template with { Frames = frames }) });
        });
        var demo = ManeuverRecurrence.Analyze(visit, false, 0, basic);
        check(demo.Findings.All(f => f.Plan.Capture is { Kind: ManeuverCaptureKind.Context, Extended: false } c &&
            c.Channels.Any(x => x.Id == "baro" && x.Missing)) && demo.Findings.Count == 2,
            "Base-only recordings ask for an independent observation instead of an impossible extended recording");
        var candidate = Row(Air, 4, 2).Recording!.Value;
        ManeuverCaptureReview Inspect(TelemetryRecording recording) => ManeuverCaptureReview.Inspect(gap, number, recording);
        var ready = Inspect(candidate);
        check(ready is { Complete: true, Note.Length: > 0 and <= 400 } && ready.Note.Contains("simulation-elm") &&
            ready.Summary.Contains("140 kPa") && ready.Summary.Contains("Geringere Last") &&
            request.Channels.All(c => ready.Note.Contains(c.Id + "=")) &&
            gap.Findings[number - 1].Plan.Completed.Count == 0,
            "A separate recording with both expected sections can be reviewed without changing the saved comparison");
        check(!Inspect(candidate with { Source = ElmLive.Source }).Complete &&
            !Inspect(candidate with { Vehicle = "Other vehicle" }).Complete &&
            !Inspect(candidate with { Stop = new("map", "timeout") }).Complete &&
            !Inspect(Row(Air, 2, 2).Recording!.Value).Complete,
            "A foreign vehicle or source, interrupted recording or repeated time window cannot supply a countercheck");
        check(Inspect(Row(Air, 5, 1).Recording!.Value) is { Complete: false, Note: null } partialReview &&
            partialReview.Summary.Contains("Geringere Last"), "The missing second maneuver remains an explicit open requirement");
        foreach (double? bad in new double?[] { null, 300 })
        {
            var damaged = candidate.Frames.Select((f, i) => i != 7 ? f : f with
            {
                Values = f.Values.Select(m => m.Id != "baro" ? m :
                    m with { Value = bad, Quality = bad == null ? "unsupported" : "ok" }).ToArray()
            }).ToArray();
            var review = Inspect(candidate with { Frames = damaged });
            check(!review.Complete && review.Note == null && review.Summary.Contains(bad == null ? "unsupported" : "Messbereich"),
                $"One unsupported or invalid sample cannot be silently averaged into a complete measurement ({bad})");
        }
        var wrong = Row((r, s) =>
        {
            var d = Air(r, s);
            d["speed"] = 20;
            return d;
        }, 5, 2);
        check(!Inspect(wrong.Recording!.Value).Complete, "A different speed profile cannot replace the requested maneuver");

        var manual = limited.Findings.Single(f => f.MetricId == "rail").Plan.Capture!;
        check(manual is { Kind: ManeuverCaptureKind.Pair, Unit: "bar" } &&
            ManeuverCaptureReview.Manual(manual, "600,5", "590.2", "Extern · Zeit unbekannt") is
                { Complete: true, Note: { } note } && note.Contains("bar") && note.Contains("Zeit unbekannt") &&
            !ManeuverCaptureReview.Manual(manual, "NaN", "590", "X").Complete &&
            !ManeuverCaptureReview.Manual(manual, "-1", "590", "X").Complete &&
            !ManeuverCaptureReview.Manual(manual, "600", "", "X").Complete &&
            !ManeuverCaptureReview.Manual(manual, "600", "590", " ").Complete,
            "The manual pair keeps its unit and provenance and rejects missing or invalid values");
        var conditions = limited.Findings.Single(f => f.MetricId == "coolant").Plan.Capture!;
        check(conditions.Kind == ManeuverCaptureKind.Context &&
            !ManeuverCaptureReview.Manual(conditions, "A", "B", "X\nY").Complete &&
            ManeuverCaptureReview.Manual(conditions, "A", "B", "X").Complete,
            "Context notes require both recordings and a one-line source");
    }
}
