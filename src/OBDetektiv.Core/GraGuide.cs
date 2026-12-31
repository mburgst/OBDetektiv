namespace OBDetektiv.Core;

public sealed record GraQuestion(string Id, string Title, string Question, string Instruction);

public sealed record GraAnswer(GraQuestion Step, string Value)
{
    internal bool Prioritized { get; init; }
    public string Label => Value switch { "yes" => "Ja", "no" => "Nein", _ => "Unklar" };
}

public sealed record GraGuide(EvidenceHypothesis[] Causes, GraQuestion? Next, GraAnswer[] Answers, string Advice)
{
    private static readonly GraQuestion Assignment = new("assignment", "Zuordnung abgleichen",
        "Passen die Signalzuordnung und die Bedienfolge in A und B laut unabhängiger Dokumentation?",
        "Vergleiche Steuergerät, Softwarestand, Signalbedeutung und Polarität mit den Originalunterlagen. " +
        "Prüfe die Phasen vor, während und nach der Betätigung. Ohne Nachweis „Unklar“ wählen.");

    // The order of these questions is also the tie-breaker when no evidence discriminates.
    private static readonly GraQuestion[] Checks =
    [
        new("inhibit", "Andere Freigabebedingung des Tempomaten",
            "Ist nur für B ein anderer Sperrgrund für den Tempomat dokumentiert?",
            "Suche in den vorhandenen Werkstattbefunden nach dem Freigabestatus und dem konkreten Sperrgrund. " +
            "Vergleiche dieselbe Betriebsbedingung in A und B. Ein leerer Fehlerspeicher reicht nicht."),
        new("brake", "Sperre durch ein abweichendes Bremssignal",
            "Zeigt nur B bei gleicher Pedalstellung ein abweichendes Bremssignal?",
            "Vergleiche Bremslicht und Bremspedal im Motorsteuergerät (01). Prüfe pro Phase beide Kanäle aus derselben Antwort. " +
            "Fehlt ein Kanal oder ist die Bedeutung ungeklärt, wähle „Unklar“."),
        new("origin", "Fehlende Erkennung des Hebelbefehls an der Lenksäule",
            "Fehlt die dokumentierte Betätigung nur in B bereits an der Lenksäule (16) und auch im Motor (01)?",
            "Vergleiche denselben Befehl, etwa SET, in beiden Starts. Prüfe zuerst die Lenksäule, dann den Motor. " +
            "Ein Wechsel nur im Motor spricht für eine erneute Prüfung der Zuordnung."),
        new("transfer", "Unterbrechung im Signalweg zum Motorsteuergerät",
            "Erkennt die Lenksäule den Befehl in beiden Starts, der Motor aber nur in A?",
            "Vergleiche in den Unterlagen denselben Befehl in 16 und 01 vor, während und nach der Betätigung. " +
            "Nur bei vollständigen Phasen bewerten. Getrennte Aufnahmen sind nicht zeitgleich.")
    ];

    public string Limit => "Prüfreihenfolge für A und B, keine Ausfallwahrscheinlichkeit. Nur vorhandene Unterlagen auswerten. " +
        "Antworten sind manuelle Angaben. Kein Bauteildefekt bestätigt.";

    public static string Status(EvidenceHypothesis cause) => cause.Status switch
    {
        "supported-for-review" => "Hinweis",
        "mixed" => "Widerspruch",
        "counterevidence" => "Gegenbeleg",
        _ => "Offen"
    };

    public static string Reason(EvidenceHypothesis cause) => cause.Evidence.Count == 0
        ? "Es fehlt ein unterscheidender Befund."
        : string.Join("\n", cause.Evidence.Select(e => e.Detail));

    internal static GraGuide Build(GraCycleComparison? pair, GraAnswer[] answers,
        GraHistory? history = null, string? preferred = null)
    {
        var assignment = answers.FirstOrDefault(a => a.Step.Id == Assignment.Id);
        if (assignment?.Value == "no")
            return new([], null, answers, "Prüfung angehalten. Zuordnung oder Bedienfolge stimmt nicht. " +
                "Originalprotokolle klären und korrigierte Gegenprobe neu öffnen. Die bisherige Rangfolge ist nicht belastbar.");

        var observations = pair == null ? [] : GraCountercheckEvidence.Read(pair).ToArray();
        if (pair != null && assignment?.Value != "yes") history = null;
        var causes = Checks.Select(Assess)
            .OrderBy(c => c.Status switch { "supported-for-review" => 0, "mixed" => 1, "open" => 2, _ => 3 })
            .ThenByDescending(c => c.Evidence.Any(e => e.State == "repeat" && e.Relation == "supports"))
            .ThenByDescending(c => history?.Priority(c).Rank)
            .ThenByDescending(c => c.Id == preferred)
            .ToArray();
        var next = NextStep();
        string advice = next == null ? Conclusion(causes) :
            "„Nein“ nur bei belegtem Gegenbefund wählen. Fehlen Angaben, bleibt die Frage mit „Unklar“ offen.";
        if (pair == null)
            advice = "Kein auswertbares Signalpaar. Nur Angaben aus vorhandenen Befunden verwenden. " + advice;
        else if (assignment?.Value == "unknown")
            advice = "Zuordnung offen. Die Signalhinweise bleiben vorläufig. " + advice;
        return new(causes, next, answers, advice);

        EvidenceHypothesis Assess(GraQuestion check)
        {
            var links = observations.Where(e => e.Id == check.Id).ToList();
            foreach (var answer in answers.Where(a => a.Step.Id == check.Id || a.Step.Id == RepeatId(check)))
            {
                bool repeat = answer.Step.Id != check.Id;
                string relation = answer.Value switch { "yes" => "supports", "no" => "against", _ => "unknown" };
                string detail = (repeat ? "Weitere Gegenprobe" : "Manueller Abgleich") + " · " + answer.Label;
                links.Add(new(answer.Step.Id, repeat ? "repeat" : "manual", detail, relation));
            }
            if (history != null)
                foreach (var pattern in history.Patterns.Where(p => p.Cause == check.Id))
                    links.Add(new(check.Id, "history", pattern.Detail, "context"));
            return HypothesisWorkbench.Assess(check.Id, check.Title, links, check.Instruction);
        }

        GraQuestion? NextStep()
        {
            if (pair != null && assignment == null) return Assignment;
            foreach (var cause in causes)
            {
                var check = Checks.Single(c => c.Id == cause.Id);
                var answer = answers.FirstOrDefault(a => a.Step.Id == cause.Id);
                if (answer == null)
                {
                    if (cause.Id is not ("origin" or "transfer")) return check;
                    var commands = observations.Where(e => e.Id == cause.Id && e.Relation == "supports")
                        .Select(e => GraFollowUp.Control(e.State)).ToArray();
                    return commands.Length == 0 ? check : check with
                    {
                        Title = string.Join(", ", commands) + " · " + check.Title
                    };
                }
                if ((answer.Value == "yes" || cause.Status == "mixed") && !answers.Any(a => a.Step.Id == RepeatId(check)))
                    return new(RepeatId(check), cause.Status == "mixed" ? "Widerspruch klären" : "Hinweis gegenprüfen",
                        "Weiteres unabhängiges Startpaar · " + answer.Step.Question,
                        "Prüfe ein anderes dokumentiertes Paar desselben Fahrzeugs bei gleicher Hebelstellung. " +
                        "Vergleiche denselben Befund. A funktionierte, B fiel aus. Fehlt ein weiteres Paar, wähle „Unklar“.");
            }
            return null;
        }
    }

    private static string RepeatId(GraQuestion check) => "repeat-" + check.Id;

    private static string Conclusion(EvidenceHypothesis[] causes)
    {
        var first = causes[0];
        return first.Status switch
        {
            "supported-for-review" => "Prüffokus für die Werkstatt · " + first.Title + ". " + first.DistinguishingTest,
            "mixed" => "Widersprüchliche Angaben zur Ursache „" + first.Title + "“. Originalbefunde getrennt prüfen lassen.",
            _ => "Keine Ursache ausreichend gestützt. Für die Werkstatt die offenen Punkte und den Sperrgrund in A und B dokumentieren."
        };
    }
}
