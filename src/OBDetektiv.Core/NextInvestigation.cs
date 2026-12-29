namespace OBDetektiv.Core;

public sealed record Explanation(string Title, string For, string Against, string Outcome);
public sealed record QuestionQuality(int Complete, int Planned, int Pairs, double? LargestGapSeconds,
    IReadOnlyList<string> Required, IReadOnlyList<string> Gaps);

public sealed record NextInvestigation(string Source, string Revision, string Question, string Next,
    IReadOnlyList<Explanation> Alternatives, QuestionQuality? Quality, IReadOnlyList<string> Modules)
{
    public string[] MinimumSignals { get; init; } = [];

    public string Summary => string.Join("\n", new[]
    {
        $"{(Source == "simulation" ? "SIMULATION" : Source + " · ungeprüft")} · {Question}",
        "Als Nächstes " + Next,
        Quality is { } q ? $"{string.Join(" + ", q.Required)} · vollständig {q.Complete}/{q.Planned} · {q.Pairs} Phasenpaare · " +
            (q.LargestGapSeconds is { } seconds ? $"größte Lücke innerhalb einer Spur {seconds:0.###} s" : "Zeitabstand unbekannt") +
            (q.Gaps.Count == 0 ? "" : "\n" + string.Join("\n", q.Gaps)) : "",
        string.Join("\n", Alternatives.Select(a => $"• {a.Title}\n  Dafür spricht {a.For} · Dagegen spricht {a.Against}\n  {a.Outcome}")),
        MinimumSignals.Length > 0 ? "Messauswahl für diese Frage · " + string.Join(" + ", MinimumSignals) : "",
        string.Join(" · ", Modules),
        "Keine Bauteilfreigabe. Angaben und Zuordnung unabhängig prüfen."
    }.Where(x => x.Length > 0));

    public static NextInvestigation FromDossier(DossierInput input)
    {
        var (dossier, hypotheses, acquisition) = HypothesisWorkbench.EvaluateWithAcquisition(input);
        return FromCase(dossier, hypotheses, InvestigationPlan.FromCase(dossier, hypotheses), acquisition);
    }

    internal static NextInvestigation FromCase(DossierReview dossier, HypothesisReview hypotheses, InvestigationReview plan, AcquisitionReview acquisition)
    {
        if (dossier.EvidenceRevision != hypotheses.EvidenceRevision || dossier.EvidenceRevision != plan.EvidenceRevision || dossier.EvidenceRevision != acquisition.EvidenceRevision)
            throw new InvalidDataException("Unterschiedliche Evidenzrevisionen.");
        var next = plan.Next;
        var relevant = next?.Links.Select(l => l.HypothesisId).ToHashSet() ?? [];
        var candidates = hypotheses.Hypotheses.OrderByDescending(h => relevant.Contains(h.Id))
            .ThenByDescending(h => h.Evidence.Any(e => e.Relation == "supports")).Take(2);
        static string Detail(EvidenceHypothesis h, string relation) =>
            h.Evidence.FirstOrDefault(e => e.Relation == relation)?.Detail ?? "bisher kein belegter Hinweis";
        var alternatives = candidates.Select(h => new Explanation(h.Title, Detail(h, "supports"), Detail(h, "against"),
            "Zur Unterscheidung " + h.DistinguishingTest)).ToArray();
        var modules = dossier.ReferenceEvidence?.Plan.Focus ?? [];
        var keys = next?.Step.EvidenceIds.ToHashSet() ?? [];
        var signals = acquisition.Items.Where(i => i.State != "not-applicable" &&
            (keys.Contains("primary/" + i.Id) || keys.Contains(i.Id))).ToArray();
        if (signals.Length == 0 && acquisition.Next is { } single) signals = [single];
        return new(dossier.Source, dossier.EvidenceRevision, next?.Step.Reason ?? "Kein offener Schritt in dieser Akte.",
            next?.Step.Action ?? "den dokumentierten Stand und offene Zuordnungen prüfen.", alternatives, null, modules)
        {
            MinimumSignals = signals.Select(s => $"{s.Module} {s.Label} ({s.Known}/{s.Expected?.ToString() ?? "?"})").ToArray()
        };
    }

    public static NextInvestigation FromCycles(GraCycleComparison pair)
    {
        var revision = pair.A.Revision + "/" + pair.B.Revision;
        if (pair.Plan.SupplyStops.Length > 0)
            return new(pair.Source, revision, "Versorgung ungeklärt", pair.NextCheck, [], null, []);

        var first = pair.Rows.FirstOrDefault(r => r.ComparisonState is "blocked" or "incomplete") ??
            pair.Rows.FirstOrDefault(r => r.State == "changed" || !r.ExpectedInFirstCycle) ??
            pair.Rows.FirstOrDefault(r => r.Step == "set") ?? pair.Rows.First();
        var step = first.Step;
        var pedal = DigitalSignals.Pedal(step);
        var required = pedal ? new[] { ("01","brake-light"), ("01","brake-pedal") } : [("16",step), ("01",step)];
        var rows = required.Select(k => pair.Rows.FirstOrDefault(r => r.Module == k.Item1 && r.Step == k.Item2)).ToArray();
        var names = required.Select(k => GraFollowUp.Name(k.Item1, k.Item2)).ToArray();
        var gaps = new List<string>();
        double? largest = null;
        int pairs = 0, complete = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (row == null) { gaps.Add(names[i] + " fehlt."); continue; }
            if (row.State == "blocked") { gaps.Add(names[i] + " · " + row.Reason); continue; }
            if (row.State == "incomplete") gaps.Add(names[i] + " · " + GraFollowUp.Phases(row.UnknownPhases) + " fehlt oder ist unbrauchbar.");
            else if (row.A is null || row.B is null) gaps.Add(names[i] + " · Spur fehlt.");
            foreach (var track in new[] { row.A, row.B })
            {
                if (track == null) continue;
                if (track.Points.All(p => p.Active.HasValue)) complete++;
                int? previous = null;
                foreach (var p in track.Points.Where(p => p.Active.HasValue))
                {
                    if (previous is { } ms) largest = Math.Max(largest ?? 0, (p.Milliseconds - ms) / 1000.0);
                    previous = p.Milliseconds;
                }
            }
            if (row.A != null && row.B != null)
                pairs += row.A.Points.Zip(row.B.Points).Count(p => p.First.Active.HasValue && p.Second.Active.HasValue);
        }
        var quality = new QuestionQuality(complete, 4, pairs, largest, names, gaps);
        string title = string.Join(" und ", names) + " · Was unterscheidet die Zyklen?";
        NextInvestigation Result(string next, params Explanation[] alternatives) =>
            new(pair.Source, revision, title, next, alternatives, quality, []);
        if (gaps.Count > 0)
            return Result(rows.Any(r => r?.State == "blocked")
                ? "Steuergerätekennung, Softwarestand und Definition abgleichen. Vergleich gesperrt."
                : "die fehlenden Phasen in der Originalaufnahme klären. Keine Aussage über einen ausgebliebenen Wechsel.");
        if (pair.A.Context.ReportedCruise == pair.B.Context.ReportedCruise ||
            pair.A.Context.ReportedCruise == "unknown" || pair.B.Context.ReportedCruise == "unknown")
            return Result("einen funktionierenden und einen ausgefallenen Zyklus eindeutig dokumentieren.");
        var failedB = pair.B.Context.ReportedCruise == "failed";
        GraTrack Failed(int index) => (failedB ? rows[index]!.B : rows[index]!.A)!;
        GraTrack Working(int index) => (failedB ? rows[index]!.A : rows[index]!.B)!;
        if (!pedal && Working(0).State == "expected" && Working(1).State == "expected" &&
            Failed(0).State == "expected" && Failed(1).State == "unchanged")
        {
            string key = step.ToUpperInvariant();
            return Result($"Definition, Polarität und Bedienfolge für {key} in 16 und 01 mit dem funktionierenden Zyklus abgleichen.",
                new("Abweichende Signalzuordnung oder Bedienfolge", $"01 bleibt bei {key} konstant",
                    "dieselbe Definition zeigt beim funktionierenden Zyklus den Wechsel",
                    "Verschwindet die Differenz nach dem Abgleich, zuerst die Zuordnung korrigieren."),
                new("Weiterleitung oder Freigabebedingung im Motorpfad",
                    $"16 erkennt {key} in beiden Zyklen, 01 nur bei gemeldeter Funktion",
                    "ein durchgängiger Ausfall passt nicht zum funktionierenden Zyklus",
                    "Bleibt die Differenz bei belegter Zuordnung bestehen, Freigabe und Sperrgrund getrennt prüfen."));
        }
        // Missing and blocked rows returned with the other gaps above.
        var observed = string.Join(" ", pair.Plan.Contrasts.Where(c => rows.Any(r => r!.Step == c.Step && r.Module == c.Module)).Select(c => c.Finding));
        bool same = rows.All(r => r!.State == "same");
        return Result(pair.NextCheck,
            new("Signalfolge oder Zuordnung", observed.Length > 0 ? observed : "kein belegter Unterschied",
                same ? "die Phasen stimmen überein" : "eine Abweichung kann auch durch die Bedienung entstehen",
                "Bei abweichender Reihenfolge zuerst die Bedienphasen zuordnen."),
            new("Andere Freigabebedingung", same ? "unterschiedliche Funktion bei gleichen Phasen" : "noch kein unabhängiger Nachweis",
                same ? "noch kein belegter Gegenbefund" : "die sichtbare Abweichung ist noch ungeklärt",
                "Bei gleicher Signalfolge den dokumentierten Sperrgrund prüfen."));
    }
}
