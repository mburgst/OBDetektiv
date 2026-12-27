using OBDetektiv.Core;

internal static class ManeuverSuggestionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // Each row is a separately timed recording. The two sections in a row are never two votes.
        var visit = new VisitSnapshot(Guid.NewGuid(), null, DateTimeOffset.UnixEpoch, VisitOrigin.Example, "Demo",
            "", "", "", "", null, "", null, null, null, null);
        var template = Telemetry.MakeDemo(1);

        ManeuverRecurrence Compare(Func<int, int, Dictionary<string, double?>> readings, int rows = 3,
            int sections = 1, bool? paired = null)
        {
            VisitSnapshot Row(int row)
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
            return ManeuverRecurrence.Analyze(visit, false, 0,
                Enumerable.Range(0, rows).Select(i => ((long)i + 1, Row(i))));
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
    }
}
