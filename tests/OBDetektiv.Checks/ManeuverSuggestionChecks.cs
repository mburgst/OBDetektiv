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

        static RecurringManeuverFinding Pending(ManeuverRecurrence review, string id, string cause)
        {
            var finding = review.Findings.First(f => f.MetricId == id);
            var results = finding.Hypotheses.Select(h => h.Id == cause ? h :
                h.WithResult(new(CheckOutcome.Inconclusive, "private note", DateTimeOffset.UnixEpoch)));
            return finding with { Hypotheses = ManeuverHypothesis.RankBySupport(results) };
        }

        static ManeuverCheckSuggestion Suggest(ManeuverRecurrence review, string id, string cause) =>
            Pending(review, id, cause).Plan.Suggestion ?? throw new Exception($"Missing suggestion for {id} / {cause}");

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

        static Dictionary<string, double?> Pressure(int r, bool offset)
        {
            var d = Drive();
            d["rpm"] = d["load"] = d["speed"] = 0;
            d["map"] = r == 0 ? 100 : 85;
            d["baro"] = offset ? 100 : d["map"];
            return d;
        }
        VisitSnapshot StoppedRow(int row, bool paired) => Row((r, _) => Pressure(r, false), row, 1, paired);
        ManeuverRecurrence Stopped(bool? paired, bool offset) => Compare((r, _) => Pressure(r, offset), paired: paired);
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

        static Dictionary<string, double?> Opposite(int r, int s)
        {
            var d = Air(r, s);
            if (r == 3 && s == 0) d["map"] = 220;
            return d;
        }
        var inconsistent = Compare(Opposite, rows: 4, sections: 2);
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

        static Dictionary<string, double?> Fuel(int r, int s)
        {
            var d = Drive();
            if (s == 0) { d["speed"] = 0; d["rpm"] = 800; d["load"] = 20; }
            d["fuel-rate"] = s == 1 ? 8 : r == 0 ? 1 : 1.5;
            return d;
        }
        var fuel = Compare(Fuel, sections: 2);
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
        // A displayed suggestion is not a recorded result, even if it is based on several peers.
        var noSamples = pressure with { Hits = [] };
        var fewerSamples = pressure with { Hits = pressure.Hits.Take(1).ToArray() };
        foreach (var incompleteFinding in new[] { noSamples, fewerSamples })
            check(incompleteFinding.Plan.Suggestion is { Outcome: CheckOutcome.Inconclusive } insufficient &&
                insufficient.Reason.Contains("Abschnittswerte fehlen"), "An isolated hit cannot establish a suggestion");
        var extension = pressure with { Hypotheses = [new("other", CauseSupport.Open, "Other", "Why", "Check", "Limit")] };
        check(extension.Plan.Suggestion is { Outcome: CheckOutcome.Inconclusive } future &&
            future.Reason.Contains("automatische Auswertung"), "An unfamiliar cause remains open");

        ManeuverRecurrence Idle(double coolant, int sections, bool loadAlsoChanges, bool shiftIdleSpeed = false) => Compare((r, s) =>
        {
            var d = Drive();
            if (s == 0)
            {
                d["speed"] = 0;
                d["rpm"] = shiftIdleSpeed && r != 0 ? 920 : 800;
                d["load"] = 20;
                d["coolant"] = coolant;
                d["fuel-rate"] = r == 0 ? 1 : 1.5;
            }
            else d["fuel-rate"] = loadAlsoChanges && r != 0 ? 11 : 8;
            return d;
        }, sections: sections);
        var idleOnly = Idle(88, 1, false, shiftIdleSpeed: true);
        check(Suggest(idleOnly, "rpm", "idle").Reason.Contains("Klimabetrieb") &&
            Suggest(idleOnly, "rpm", "conditions").Outcome == CheckOutcome.Inconclusive,
            "Idle speed cannot disclose accessory load");
        foreach (var control in new[] { idleOnly, Idle(25, 2, false), Idle(88, 2, true) })
            check(Suggest(control, "fuel-rate", "fuel-demand").Outcome == CheckOutcome.Inconclusive,
                "No warm-idle conclusion without a stable, loaded countercheck");

        ManeuverRecurrence Thermal(double? outside) => Compare((r, _) =>
        {
            var d = Drive();
            d["rpm"] = d["load"] = d["speed"] = 0;
            d["ambient"] = r == 0 ? 15 : outside;
            d["oil"] = r == 0 ? 30 : 45;
            d["iat"] = r == 0 ? 20 : 32;
            d["voltage"] = r == 0 ? 12.6 : 12;
            d["coolant"] = r == 0 ? 20 : 28;
            return d;
        });
        var weather = Thermal(23);
        foreach (var key in new[] { "oil", "iat", "coolant" })
        {
            check(Suggest(weather, key, "conditions").Outcome == CheckOutcome.Supports &&
                Suggest(Thermal(15), key, "conditions").Outcome == CheckOutcome.Inconclusive &&
                Suggest(Thermal(null), key, "stand-time").Outcome == CheckOutcome.Inconclusive,
                $"Temperature context for {key} distinguishes ambient change from missing soak time");
        }
        check(Suggest(weather, "voltage", "charge").Reason.Contains("Ruhezeit") &&
            Suggest(weather, "voltage", "conditions").Outcome == CheckOutcome.Supports,
            "Different engine-off voltages do not establish state of charge");

        ManeuverRecurrence EngineOff(double first, double next, double? barometer) => Compare((r, _) =>
        {
            var d = Drive();
            d["rpm"] = d["load"] = d["speed"] = 0;
            d["map"] = r == 0 ? first : next;
            d["baro"] = r == 0 ? 100 : barometer;
            return d;
        }, paired: true);
        check(Suggest(EngineOff(100, 115, 115), "map", "pressure-reference").Outcome == CheckOutcome.Supports &&
            Suggest(EngineOff(100, 115, 100), "map", "measurement").Outcome == CheckOutcome.Supports,
            "Higher simultaneous engine-off pressures distinguish a shared increase from an offset");
        foreach (var invalid in new[] { EngineOff(115, 130, 100), EngineOff(100, 115, 109), EngineOff(100, 115, null) })
            check(Suggest(invalid, "map", "measurement").Outcome == CheckOutcome.Inconclusive &&
                Suggest(invalid, "map", "pressure-reference").Outcome == CheckOutcome.Inconclusive,
                "A biased baseline, intermediate offset or missing second channel leaves both pressure checks open");

        foreach (var (airflow, result) in new (double?, CheckOutcome)[]
            { (60, CheckOutcome.Contradicts), (null, CheckOutcome.Inconclusive), (40, CheckOutcome.Supports) })
        {
            var feedback = Compare((r, _) =>
            {
                var d = Drive();
                d["egr-error"] = r == 0 ? 0 : 14;
                if (r != 0) d["maf"] = airflow;
                return d;
            });
            check(Suggest(feedback, "egr-error", "egr-control").Outcome == result,
                $"Stable EGR command with airflow {airflow} has distinct counterevidence");
        }
        var separated = Compare((r, _) =>
        {
            var d = Drive();
            if (r != 0) { d["map"] = r == 1 ? 210 : 250; d["egr-cmd"] = 45; }
            return d;
        });
        check(Suggest(separated, "map", "reference").Reason.Contains("untereinander") &&
            Suggest(separated, "map", "air-control").Outcome == CheckOutcome.Inconclusive,
            "Different peers and unchanged airflow cannot isolate the reference or command");

        foreach (bool pressureOnly in new[] { true, false })
        {
            var partialControl = Compare((r, s) =>
            {
                var d = Air(r, s);
                if (r != 0 && s == 1) d[pressureOnly ? "map" : "maf"] = pressureOnly ? 140 : 40;
                return d;
            }, sections: 2);
            check(Suggest(partialControl, "map", "air-path").Outcome == CheckOutcome.Inconclusive,
                "A one-channel loss in the lower-load control cannot settle the joint pattern");
        }

        var detached = new ManeuverHit(3, 0, 5, -40, -40, 10, false, -1, null, []);
        var withoutSample = pressure with { Hits = [pressure.Hits[0], detached] };
        check(withoutSample.Plan.Suggestion is { Outcome: CheckOutcome.Inconclusive } detachedResult &&
            detachedResult.Reason.Contains("Abschnittswerte fehlen"),
            "A hit without its source section must not be evaluated using another recording");
        check(Suggest(joint, "map", "boost-control").Reason.Contains("Sollwerte") &&
            Suggest(joint, "maf", "measurement").Reason.Contains("unabhängige") &&
            Suggest(joint, "map", "measurement").Reason.Contains("0 1/min"),
            "Pressure control, airflow calibration and engine-off comparison require distinct evidence");

        ManeuverRecurrence ExtraPeer(double? extra, int count = 4) => Compare((r, s) =>
        {
            var d = Air(r, s);
            if (r >= 3 && s == 0) d["map"] = extra;
            return d;
        }, rows: count, sections: 2);
        check(Suggest(ExtraPeer(null), "map", "reference").Reason.Contains("keine auswertbare") &&
            Suggest(ExtraPeer(180), "map", "reference").Reason.Contains("Weitere Aufnahmen") &&
            Suggest(ExtraPeer(180, 5), "map", "air-path").Reason.Contains("kein einheitliches Muster"),
            "Missing values and normal peers give different reasons for keeping the reference open");

        foreach (var channel in new[] { "map", "maf" })
        {
            var contrary = Compare((r, s) =>
            {
                var d = Air(r, s);
                if (r != 0 && s == 0) d[channel] = channel == "map" ? 220 : 80;
                return d;
            }, sections: 2);
            var other = channel == "map" ? "maf" : "map";
            var against = Suggest(contrary, other, "air-path");
            check(against.Outcome == CheckOutcome.Inconclusive && against.Reason.Contains("gemeinsam"),
                $"Opposite {channel} readings exclude a joint high-load drop despite clean controls");
        }
        foreach (var (channel, metric) in new[] { ("map", "maf"), ("maf", "map"), ("egr-cmd", "maf") })
        {
            var mixed = Compare((r, _) =>
            {
                var d = Drive();
                if (r != 0) d[metric] = metric == "map" ? 215 : 80;
                if (r == 1) d[channel] = channel == "map" ? 140 : channel == "maf" ? 40 : 45;
                return d;
            });
            var control = Suggest(mixed, metric, "air-control");
            check(control.Outcome == CheckOutcome.Inconclusive && control.Evidence.Contains("uneinheitlich"),
                $"A mixed {channel} trend cannot justify an air-control verdict");
            if (channel == "egr-cmd")
                check(Suggest(mixed, metric, "conditions").Reason.Contains("uneinheitlich"),
                    "Mixed commands are not stable operating conditions");
        }
        foreach (bool lowLoad in new[] { false, true })
        {
            var shifted = Compare((r, s) =>
            {
                var d = Air(r, s);
                // Two comparable peers still nominate the air path. The third must be considered too.
                d["ambient"] = r == 3 && s == (lowLoad ? 1 : 0) ? 5 : 20;
                return d;
            }, rows: 4, sections: 2);
            check(Suggest(shifted, "map", "air-path").Reason.Contains("Betriebsbedingungen"),
                "A shift in ambient temperature invalidates either half of the load comparison");
            if (!lowLoad)
                check(Suggest(shifted, "map", "reference").Reason.Contains("Abweichende"),
                    "Similar peers at a different temperature cannot identify a biased reference");
        }
        var drivingShift = Compare((r, s) =>
        {
            var d = Drive();
            if (s == 0) { d["speed"] = 0; d["rpm"] = 800; d["load"] = 20; }
            d["ambient"] = s == 1 && r != 0 ? 5 : 20;
            d["fuel-rate"] = s == 1 ? 8 : r == 0 ? 1 : 1.5;
            return d;
        }, sections: 2);
        check(Suggest(drivingShift, "fuel-rate", "fuel-demand").Outcome == CheckOutcome.Inconclusive,
            "Stable consumption under load needs comparable driving conditions");

        var notice = pressure with { Notices = 1 };
        check(notice.Plan.Suggestion is { Outcome: CheckOutcome.Inconclusive } ambiguous &&
            ambiguous.Reason.Contains("kein einheitliches Muster"),
            "A further recording with disagreement between mean and median prevents a favorable verdict");
        var differentRpm = Compare((r, s) =>
        {
            var d = Air(r, s);
            d["rpm"] = r switch { 0 => 2100, 1 => 1950, _ => 2250 };
            return d;
        }, rows: 4);
        check(Suggest(differentRpm, "map", "reference").Reason.Contains("untereinander"),
            "Peers within 150 rpm of the original can be outside the 250 rpm window of each other");
        check(Suggest(same, "map", "reference").Reason.Contains("Abweichende") &&
            Suggest(biased, "map", "reference").Reason.Contains("beiden Treffer"),
            "Stationary zero rpm is compatible while shifted ambient pressure is not");

        var noBarometer = Compare((r, s) =>
        {
            var d = Air(r, s);
            if (s == 0) d.Remove("baro");
            return d;
        }, sections: 2);
        check(Suggest(noBarometer, "map", "air-path").Reason.Contains("Umgebungsdruck"),
            "A lower-load barometer cannot replace the missing high-load measurement");
        var differentPressure = Compare((r, _) =>
        {
            var d = Drive();
            d["baro"] = r == 0 ? 100 : 110;
            d["egr-error"] = r == 0 ? 0 : 14;
            d["fuel-rate"] = r == 0 ? 8 : 11;
            return d;
        });
        check(Suggest(differentPressure, "egr-error", "conditions").Reason.Contains("vollständig abgleichen") &&
            Suggest(differentPressure, "egr-error", "egr-control").Reason.Contains("vergleichbaren Bedingungen"),
            "A changed pressure context also limits EGR comparisons with stable command and airflow");
        check(Suggest(differentPressure, "fuel-rate", "fuel-demand").Reason.Contains("warmer Leerlauf"),
            "A driving-only comparison cannot identify idle demand");
        check(Suggest(Idle(88, 2, false, shiftIdleSpeed: true), "fuel-rate", "fuel-demand").Reason.Contains("nicht eindeutig"),
            "A changed idle speed prevents attribution even with stable driving consumption");

        check(Suggest(unchanged, "egr-error", "conditions").Outcome == CheckOutcome.Contradicts,
            "Stable measured conditions argue against a context explanation for changed EGR feedback");
        check(Suggest(changed, "maf", "conditions").Outcome == CheckOutcome.Supports &&
            Suggest(joint, "maf", "conditions").Outcome == CheckOutcome.Contradicts,
            "An EGR command change is evidence for a context change in airflow comparisons");
        var unknownPressure = Compare((r, _) =>
        {
            var d = Drive();
            if (r != 0) d["maf"] = 80;
            d.Remove("baro");
            return d;
        });
        check(Suggest(unknownPressure, "maf", "air-control").Outcome == CheckOutcome.Inconclusive &&
            Suggest(unknownPressure, "maf", "conditions").Outcome == CheckOutcome.Inconclusive,
            "Missing ambient pressure prevents a negative verdict based on otherwise stable conditions");
        var egrContext = Compare((r, _) =>
        {
            var d = Drive();
            if (r != 0) { d["maf"] = 80; d["baro"] = 110; }
            return d;
        });
        check(Suggest(egrContext, "maf", "air-control").Outcome == CheckOutcome.Inconclusive,
            "An ambient pressure shift prevents attributing higher airflow to the control system");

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

        ManeuverBoundaryChecks.Verify(pressure.Reference, check);
        ManeuverBoundaryChecks.Pairs(pressure.Reference, check);
        ManeuverBoundaryChecks.Manual(manual, check);
        var referenceTask = Focus(joint, "map", "reference");
        var singleReview = ManeuverCaptureReview.Inspect(referenceTask, 1, Row(Air, 4, 1).Recording!.Value);
        check(ManeuverCaptureReview.Inspect(referenceTask with { Baseline = [] }, 1, candidate).Suggestion is
            { Outcome: CheckOutcome.Inconclusive, Source: "recording-capture" } detachedProposal &&
            detachedProposal.Reason.Contains("nicht vergleichbar"), "A detached reference cannot be reconstructed from a new recording");
        check(singleReview.Complete && singleReview.Note!.Contains("Referenzmanöver") &&
            !singleReview.Summary.Contains("Geringere Last"),
            "A distinct matching section suffices when only the reference needs a countercheck");
        foreach (bool cold in new[] { false, true })
        {
            var altered = Row((r, s) =>
            {
                var d = Air(r, s);
                if (s == 1)
                {
                    if (cold) d["coolant"] = 20;
                    else { d["rpm"] = 800; d["load"] = 20; d["speed"] = 0; }
                }
                return d;
            }, 4, 2).Recording!.Value;
            var missingControl = Inspect(altered);
            check(!missingControl.Complete && missingControl.Note == null &&
                missingControl.Summary.Contains("Geringere Last · kein passender Abschnitt"),
                $"Lower-load evidence requires matching movement and temperature (cold = {cold})");
        }
        foreach (string channel in new[] { "map", "baro" })
        {
            var outOfRange = Compare((r, s) =>
            {
                var d = Air(r, s);
                if (s == 1)
                {
                    d["rpm"] = d["load"] = d["speed"] = 0;
                    d["map"] = 100;
                    if (r == 1) d[channel] = 256;
                }
                return d;
            }, sections: 2, paired: true);
            var rejected = Suggest(outOfRange, "map", "measurement");
            check(rejected.Outcome == CheckOutcome.Inconclusive && rejected.Reason.Contains("Umgebungsdruckpaare"),
                $"An out-of-range {channel} invalidates the simultaneous pressure check ({rejected.Reason})");
        }
        foreach (string id in new[] { "map", "maf", "egr-error" })
            check(ManeuverCapturePlan.For(pressure with { MetricId = id }, "conditions", new HashSet<string>(), false) == null,
                $"No supplementary manual conditions requested for a fully measured {id} comparison");
        check(!ManeuverCaptureReview.Manual(request, "1", "2", "Test").Complete,
            "Manual numbers cannot bypass an outstanding recording task");
        foreach (int bad in new[] { -1, 0, gap.Findings.Count + 1 })
        {
            try { ManeuverCaptureReview.Inspect(gap, bad, candidate); check(false, "Invalid finding index"); }
            catch (ArgumentOutOfRangeException ex) { check(ex.ParamName == "number", $"Recording review rejects index {bad}"); }
        }
        try
        {
            ManeuverCaptureReview.Inspect(joint with { Findings = [pressure] }, 1, candidate);
            check(false, "An already complete comparison cannot request a recording");
        }
        catch (InvalidOperationException ex) { check(ex.Message.Contains("keine Messreihe"), "A recording requires a current request"); }

        // Keep only the selected check open, without influencing its measurement evidence.
        ManeuverRecurrence Focus(ManeuverRecurrence report, string metric, string cause)
        {
            var current = Pending(report, metric, cause);
            if (current.Plan.Suggestion?.CauseId != cause) throw new Exception($"Missing {metric} / {cause}");
            return report with { Findings = [current] };
        }
        var warmRequest = Focus(idleOnly, "fuel-rate", "fuel-demand");
        TelemetryRecording FuelRow(double coolant, double? driveRate, int count) => Row((_, s) =>
        {
            var d = Drive();
            if (s == 0) { d["speed"] = 0; d["rpm"] = 800; d["load"] = 20; }
            d["coolant"] = coolant;
            d["fuel-rate"] = s == 0 ? 1 : driveRate;
            return d;
        }, 6, count).Recording!.Value;
        var warmResult = ManeuverCaptureReview.Inspect(warmRequest, 1, FuelRow(88, 8, 2));
        check(warmResult.Complete && warmResult.Note!.Contains("fuel-rate=1l/h") && warmResult.Note.Contains("fuel-rate=8l/h"),
            "A distinct warm idle and loaded drive provide both fuel measurements");
        foreach (var record in new[] { FuelRow(20, 8, 2), FuelRow(88, null, 2), FuelRow(88, 8, 1), candidate })
            check(ManeuverCaptureReview.Inspect(warmRequest, 1, record) is { Complete: false, Note: null },
                "Neither two cold sections nor one valid fuel section can complete the warm comparison");
        var missingChannel = Inspect(candidate with
        {
            Frames = candidate.Frames.Select(f => f with { Values = f.Values.Where(m => m.Id != "baro").ToArray() }).ToArray()
        });
        check(!missingChannel.Complete && missingChannel.Summary.Contains("Umgebungsdruck fehlt"),
            "An absent pressure channel stays distinct from a failed response");
        var edgeTime = gap.Recordings[^1].End;
        TelemetryRecording Shift(TimeSpan offset) => candidate with
        {
            Frames = candidate.Frames.Select(f => f with { CapturedAt = f.CapturedAt.Add(offset) }).ToArray()
        };
        var touch = edgeTime - candidate.Frames[0].CapturedAt;
        check(!Inspect(Shift(touch)).Complete && Inspect(Shift(touch + TimeSpan.FromTicks(1))).Complete &&
            Inspect(Shift(gap.Recordings[0].Start - candidate.Frames[^1].CapturedAt - TimeSpan.FromTicks(1))).Complete,
            "Touching acquisition endpoints overlap, separated earlier or later recordings do not");

        foreach (bool low in new[] { false, true })
        foreach (int badRow in new[] { 0, 2 })
        {
            var visits = Enumerable.Range(0, 3).Select(i =>
            {
                var row = Row(Air, i, 2);
                var recording = row.Recording!.Value;
                if (i == badRow)
                    recording = recording with
                    {
                        Frames = recording.Frames.Select((f, index) => (index >= 6) != low ? f : f with
                        {
                            Values = f.Values.Select(m => m.Id != "baro" ? m :
                                m with { Value = null, Quality = "unsupported" }).ToArray()
                        }).ToArray()
                    };
                Telemetry.Validate(recording);
                return ((long)i + 1, row with { Recording = new(Guid.NewGuid(), recording) });
            });
            var report = ManeuverRecurrence.Analyze(visit, false, 0, visits);
            var task = Focus(report, "map", "air-path").Findings.Single().Plan.Capture;
            check(task is { Kind: ManeuverCaptureKind.Context, Extended: false } &&
                task.Instructions.Contains("nicht unterstützt") && task.Channels.Any(c => c.Id == "baro" && c.Missing),
                $"Unsupported barometer in row {badRow}, low load {low}, requires independent evidence");
        }

        check(ready.Suggestion is { Outcome: CheckOutcome.Inconclusive } noControl &&
            noControl.Reason.Contains("ersten Aufnahme") && noControl.Evidence.Contains("-40 kPa") &&
            Inspect(Row(Air, 5, 1).Recording!.Value).Suggestion == null,
            "A complete capture cannot manufacture a missing historical control, a partial capture yields no suggestion");

        // Only the first recording has a lighter-load section. The new one can now supply its counterpart.
        var baseline = ManeuverRecurrence.Analyze(visit, false, 0,
            [(1, Row(Air, 0, 2)), (2, Row(Air, 1, 1)), (3, Row(Air, 2, 1))]);
        ManeuverCheckSuggestion Reassess(ManeuverRecurrence report, string id, string cause, TelemetryRecording data)
        {
            var current = Pending(report, id, cause);
            return ManeuverCaptureReview.Inspect(report with { Findings = [current] }, 1, data).Suggestion!;
        }
        var highOnly = Reassess(baseline, "map", "air-path", candidate);
        check(highOnly is { Outcome: CheckOutcome.Supports, Source: "recording-capture" } &&
            highOnly.Evidence.Contains("-40 kPa") && highOnly.Evidence.Contains("Geringere Last") &&
            baseline.Recordings.Count == 3 && baseline.Findings.All(f => f.Plan.Completed.Count == 0 &&
                f.Plan.Suggestion?.Outcome == CheckOutcome.Inconclusive),
            "The original unmatched reference is compared at each load without changing the saved plan");
        TelemetryRecording Control(double baro) => Row((r, s) =>
        {
            var d = Air(r, 0);
            if (s == 1) { d["load"] = 40; d["baro"] = baro; }
            return d;
        }, 4, 2).Recording!.Value;
        check(Reassess(baseline, "map", "air-path", Control(100)).Outcome == CheckOutcome.Contradicts &&
            Reassess(baseline, "map", "air-path", Control(112)).Outcome == CheckOutcome.Inconclusive,
            "A loss at both loads changes the proposal, a different pressure context keeps it open");

        var commandGap = WithCommand(null);
        TelemetryRecording Command(double command, double air = 80) => Row((_, _) =>
        {
            var d = Drive();
            d["maf"] = air;
            d["egr-cmd"] = command;
            d["egr-error"] = 14;
            return d;
        }, 4, 1).Recording!.Value;
        check(Reassess(commandGap, "maf", "air-control", Command(45)).Outcome == CheckOutcome.Supports &&
            Reassess(commandGap, "maf", "air-control", Command(25)).Outcome == CheckOutcome.Contradicts &&
            Reassess(commandGap, "maf", "air-control", Command(45, 40)).Outcome == CheckOutcome.Inconclusive &&
            Reassess(commandGap, "egr-error", "egr-control", Command(25)).Outcome == CheckOutcome.Supports &&
            Reassess(commandGap, "egr-error", "conditions", Command(25)).Outcome == CheckOutcome.Contradicts,
            "The next check interprets a fresh AGR command in the context of its own cause and direction");
        var spikeRow = Command(45, 60);
        var spikes = spikeRow.Frames.Select((f, i) => i >= 2 ? f : f with
        {
            Values = f.Values.Select(m => m.Id == "maf" ? m with { Value = 150 } : m).ToArray()
        }).ToArray();
        var transient = Reassess(commandGap, "maf", "air-control", spikeRow with { Frames = spikes });
        check(transient.Outcome == CheckOutcome.Inconclusive && transient.Evidence.Contains("Median 0"),
            "A mean shift caused by two spikes cannot override a stable median");
        var missingBaseline = Compare((r, _) =>
        {
            var d = Drive();
            if (r == 0) d["egr-cmd"] = null;
            else d["maf"] = 80;
            return d;
        });
        check(Reassess(missingBaseline, "maf", "air-control", Command(45)).Outcome == CheckOutcome.Inconclusive,
            "The new command cannot supply the missing reference command");

        check(Reassess(gap, "map", "reference", candidate).Outcome == CheckOutcome.Supports &&
            Reassess(gap, "map", "reference", Command(25)).Outcome == CheckOutcome.Contradicts &&
            Reassess(gap, "map", "reference", Row((_, _) =>
            {
                var d = Drive();
                d["map"] = 90;
                return d;
            }, 4, 1).Recording!.Value).Outcome == CheckOutcome.Inconclusive,
            "A new peer must also agree with both previous hits before the reference is questioned");

        var noDrive = Reassess(Compare(Fuel, sections: 1), "fuel-rate", "fuel-demand", Row(Fuel, 4, 2).Recording!.Value);
        check(noDrive.Outcome == CheckOutcome.Inconclusive && noDrive.Reason.Contains("Fahrt unter Last") &&
            noDrive.Reason.Contains("ersten Aufnahme"), "A new warm drive cannot supply a missing baseline drive");
        var idleGap = ManeuverRecurrence.Analyze(visit, false, 0, [(1, Row(Fuel, 0, 2)), (2, Row(Fuel, 1, 1)), (3, Row(Fuel, 2, 1))]);
        check(Reassess(idleGap, "fuel-rate", "fuel-demand", Row(Fuel, 4, 2).Recording!.Value).Outcome == CheckOutcome.Supports,
            "A stable warm drive can complete an idle fuel comparison");

        ManeuverCheckSuggestion Pair(ManeuverRecurrence report, string id, string cause, string first, string second) =>
            ManeuverCaptureReview.Manual(Pending(report, id, cause).Plan.Capture!, first, second, "Prüfstand").Suggestion!;
        var opposing = Compare(Opposite, rows: 4);
        check(Reassess(opposing, "map", "air-path", candidate).Reason.Contains("widersprechen") &&
            Pair(opposing, "map", "measurement", "70", "100").Outcome == CheckOutcome.Inconclusive,
            "A single recording or manual pair cannot resolve conflicting earlier observations");
        check(Pair(limited, "voltage", "supply", "13", "13.1").Outcome == CheckOutcome.Inconclusive,
            "A close voltage pair leaves charging conditions open");

        var offset = Pair(joint, "maf", "measurement", "40", "60");
        check(offset is { Outcome: CheckOutcome.Supports, Source: "manual-unverified" } &&
            offset.Evidence.Contains("-20 g/s") && offset.Evidence.Contains("10 g/s") &&
            Pair(joint, "maf", "measurement", "60,1", "60.2").Outcome == CheckOutcome.Contradicts &&
            Pair(joint, "maf", "measurement", "60", "40").Outcome == CheckOutcome.Inconclusive &&
            Pair(joint, "maf", "measurement", "60", "700").Outcome == CheckOutcome.Inconclusive,
            "A manual pair uses the correct unit, symmetric threshold, direction and channel range");
        check(Pair(joint, "maf", "boost-control", "160", "180").Outcome == CheckOutcome.Supports &&
            Pair(joint, "map", "boost-control", "161", "180").Outcome == CheckOutcome.Contradicts &&
            Pair(limited, "rail", "rail-control", "600", "400").Outcome == CheckOutcome.Supports &&
            Pair(limited, "rail", "rail-control", "600", "600").Outcome == CheckOutcome.Inconclusive &&
            Pair(limited, "voltage", "supply", "13", "13,5").Outcome == CheckOutcome.Supports,
            "Target and supply pairs keep their own scale and do not rule out a changed demand");
        check(Pair(joint, "map", "measurement", "89", "100").Outcome == CheckOutcome.Supports &&
            Pair(joint, "map", "measurement", "90", "100").Outcome == CheckOutcome.Inconclusive &&
            Pair(joint, "map", "measurement", "95", "100").Outcome == CheckOutcome.Contradicts,
            "Manual engine-off pressure uses the same boundary values as recorded pairs");
        var stoppedGap = ManeuverRecurrence.Analyze(visit, false, 0,
            [(1, StoppedRow(0, true)), (2, StoppedRow(1, false)), (3, StoppedRow(2, false))]);
        ManeuverBoundaryChecks.PressureReference(stoppedGap.Findings.Single(f => f.MetricId == "map"), check);
        check(Pair(stoppedGap, "map", "pressure-reference", "85", "85").Outcome == CheckOutcome.Supports &&
            Pair(stoppedGap, "map", "pressure-reference", "85", "100").Outcome == CheckOutcome.Contradicts &&
            Pair(Stopped(null, false), "map", "pressure-reference", "85", "85").Outcome == CheckOutcome.Inconclusive,
            "An environmental shift needs a valid pressure reference as well as a matching manual pair");
        check(ManeuverCaptureReview.Manual(conditions, "90 °C", "40 °C", "X").Suggestion?.Outcome == CheckOutcome.Inconclusive &&
            ManeuverCaptureReview.Manual(manual, "NaN", "590", "X").Suggestion == null,
            "Notes cannot vote and invalid readings cannot produce an adjusted result");

        CheckCounterchecks(check, joint, inconsistent, candidate, limited);
        CountercheckPriorityChecks.Run(check, pressure, gap.Findings[number - 1],
            limited.Findings.Single(f => f.MetricId == "rail"));
        CountercheckPriorityChecks.ReferenceControls(check, pressure,
            fuel.Findings.Single(f => f.MetricId == "fuel-rate"), stoppedGap.Findings.Single(f => f.MetricId == "map"));
        CountercheckPriorityChecks.MissingEvidence(check, noSamples,
            idleOnly.Findings.Single(f => f.MetricId == "fuel-rate"),
            Stopped(null, false).Findings.Single(f => f.MetricId == "map"));
    }

    private static void CheckCounterchecks(Action<bool, string> check, ManeuverRecurrence joint,
        ManeuverRecurrence inconsistent, TelemetryRecording candidate, ManeuverRecurrence limited)
    {
        static RecurringManeuverFinding Answer(RecurringManeuverFinding finding, string id, CheckOutcome? outcome)
        {
            var results = finding.Hypotheses.Select(h => h.Id != id ? h : h.WithResult(outcome == null ? null :
                new(outcome.Value, "private note", DateTimeOffset.UnixEpoch)));
            return finding with { Hypotheses = ManeuverHypothesis.RankBySupport(results) };
        }

        var air = joint.Findings.Single(f => f.MetricId == "map");
        var unclear = Answer(air, "air-path", CheckOutcome.Inconclusive);
        var plan = unclear.Plan;
        check(air.Plan.Counterchecks.Count == 0 && plan.Counterchecks is
            [{ CauseId: "air-path", Trigger: CountercheckTrigger.Inconclusive, Capture.Kind: ManeuverCaptureKind.Recording }] &&
            plan.Counterchecks[0].Step.Contains("Last") && !plan.Counterchecks[0].Reason.Contains("private note") &&
            plan.Completed.Count == 1 && plan.Remaining.All(h => h.CauseId != "air-path"),
            "A targeted recheck stays separate from pending causes and never copies a private note");
        var review = ManeuverCaptureReview.Inspect(joint with { Findings = [unclear] }, 1, candidate, "air-path");
        check(review.Suggestion is { Outcome: CheckOutcome.Supports, CauseId: "air-path" } &&
            review.FurtherCheck == null && unclear.Plan.Completed.Single().Outcome == CheckOutcome.Inconclusive &&
            plan.CaptureFor("other") == null, "Reassessing a completed cause leaves its stored outcome untouched");
        var conflict = Answer(air, "air-path", CheckOutcome.Contradicts);
        var two = Answer(conflict, "measurement", CheckOutcome.Inconclusive).Plan;
        check(two.Counterchecks is [{ CauseId: "air-path", Trigger: CountercheckTrigger.Conflict },
                { CauseId: "measurement", Trigger: CountercheckTrigger.Inconclusive, Capture.Kind: ManeuverCaptureKind.Pair }] &&
            two.Counterchecks[0].Reason.Contains("Messreihen") &&
            Answer(conflict, "air-path", CheckOutcome.Supports).Plan.Counterchecks.Count == 0 &&
            Answer(conflict, "air-path", null).Plan.Counterchecks.Count == 0,
            "A same-cause conflict takes priority and disappears when corrected or cleared");
        var supports = Answer(air, "air-path", CheckOutcome.Supports);
        check(Answer(supports, "conditions", CheckOutcome.Contradicts).Plan.Counterchecks.Count == 0 &&
            Answer(air, "conditions", CheckOutcome.Supports).Plan.Counterchecks.Single().Trigger == CountercheckTrigger.Conflict,
            "Opposite answers on different causes are not a conflict, a result against the measured conditions is");
        var alternatives = Answer(supports, "reference", CheckOutcome.Supports);
        check(alternatives.Plan.Counterchecks.Count == 2 &&
            alternatives.Plan.Counterchecks.All(c => c.Trigger == CountercheckTrigger.Alternatives),
            "Competing supported alternatives invite separate controls without claiming a contradiction");
        var mixed = inconsistent.Findings.Single(f => f.MetricId == "map");
        check(mixed.Plan.FurtherCheck != null &&
            Answer(mixed, "air-path", CheckOutcome.Supports).Plan.Counterchecks.Single().Trigger == CountercheckTrigger.MixedEvidence,
            "Contrary recording directions are visible before and after the first decision");
        var finished = air.Hypotheses.Aggregate(air, (f, h) => Answer(f, h.Id, CheckOutcome.Inconclusive)).Plan;
        check(finished.CurrentStep == null && finished.Counterchecks.Count == finished.Total &&
            finished.Counterchecks.Select(c => c.CauseId).Distinct().Count() == finished.Total &&
            finished.Counterchecks.All(c => c.Capture?.CauseId == c.CauseId && c.Interpretation.Length > 0),
            "Every unresolved cause has one independent, actionable countercheck even after completion");
        var rejected = air.Hypotheses.Aggregate(air, (f, h) => Answer(f, h.Id, CheckOutcome.Contradicts)).Plan;
        check(rejected.Counterchecks.Any(c => c is { Trigger: CountercheckTrigger.Unexplained, CauseId: "reference" }),
            "Excluding every candidate leaves the reference to be checked");
        var rail = limited.Findings.Single(f => f.MetricId == "rail");
        ManeuverBoundaryChecks.Counterchecks(rail, check);
        var pair = Answer(rail, "rail-control", CheckOutcome.Inconclusive).Plan.CaptureFor("rail-control")!;
        check(ManeuverCaptureReview.Manual(pair, "600", "600", "Test").FurtherCheck?.Contains("Raildruck") == true &&
            ManeuverCaptureReview.Manual(pair, "600", "400", "Test").FurtherCheck == null &&
            ManeuverCaptureReview.Manual(pair, "invalid", "400", "Test").FurtherCheck == null,
            "Only a complete but inconclusive pair suggests another targeted observation");
    }
}
