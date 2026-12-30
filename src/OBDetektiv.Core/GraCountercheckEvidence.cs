namespace OBDetektiv.Core;

// Only the selected, validated pair is compared. A worked, B failed.
internal static class GraCountercheckEvidence
{
    internal static IEnumerable<HypothesisEvidence> Read(GraCycleComparison pair)
    {
        var commands = pair.Rows.Where(r => !DigitalSignals.Pedal(r.Step)).ToArray();
        var contrasts = pair.Plan.Contrasts.ToDictionary(c => (c.Module, c.Step));
        foreach (var command in commands.GroupBy(r => r.Step))
        {
            var column = command.FirstOrDefault(r => r.Module == "16");
            var engine = command.FirstOrDefault(r => r.Module == "01");
            var name = GraFollowUp.Control(command.Key);
            var location = $"16 und 01 · {name}";
            if (column == null || engine == null || !Comparable(column) || !Comparable(engine))
            {
                string problem = column?.Reason ?? engine?.Reason ?? "Spur oder Phase fehlt";
                yield return new("transfer", command.Key, $"{location} nicht vergleichbar · {problem}.", "unknown");
                continue;
            }
            var origin = Contrast(column);
            var motor = Contrast(engine);
            if (origin == "failed-only")
            {
                if (motor == "failed-only")
                    yield return new("origin", command.Key, $"{location} weicht nur beim Ausfall in beiden Steuergeräten ab.", "supports");
                else
                    yield return new("origin", command.Key, $"{location} · Nur an der Lenksäule trennt die Auffälligkeit A und B. Zuordnung prüfen.", "context");
            }
            else if (origin != null)
                yield return Counter("origin", column);

            if (motor is "both" or "working-only")
                yield return Counter("transfer", engine);
            else if (origin == null && motor == "failed-only" && engine.B?.State == "unchanged")
                yield return new("transfer", command.Key,
                    $"{name} · Die Lenksäule (16) erkennt den Wechsel in A und B. Im Motor (01) bleibt er nur bei Ausfall B aus.", "supports");
            else if (motor == "failed-only" && origin == null)
                yield return new("transfer", command.Key, $"{name} · Abweichende Motorphasen in B. Bedienfolge und Polarität abgleichen.", "context");
        }

        var brakes = pair.Rows.Where(r => r.Module == "01" && r.Step is "brake-light" or "brake-pedal").ToArray();
        if (pair.A.BrakeComparison is "agree" or "disagree" && pair.B.BrakeComparison is "agree" or "disagree" &&
            brakes.Length == 2 && brakes.All(Comparable))
        {
            foreach (var row in brakes)
            {
                if (Contrast(row) == "failed-only")
                    yield return new("brake", row.Step, $"{GraFollowUp.Name(row.Module, row.Step)} weicht nur in B ab. " +
                        $"Betroffene Phasen · {GraFollowUp.Phases(row.ChangedPhases)}.", "supports");
                else if (Contrast(row) != null)
                    yield return Counter("brake", row);
            }
            if (brakes.All(r => Contrast(r) == null))
                yield return new("brake", "expected", "Beide Bremskanäle folgen in A und B der erwarteten Bedienfolge.", "against");
        }
        else
            yield return new("brake", "unavailable", "Kein vollständiger, vergleichbarer Befund beider Bremskanäle aus gemeinsamen Antworten.", "unknown");

        // A single normal command cannot exonerate the entire signal path.
        if (pair.Plan.Complete == pair.Plan.Planned)
        {
            if (commands.Where(r => r.Module == "16").All(Expected))
                yield return new("origin", "expected", "Alle erfassten Hebelbefehle in 16 folgen in A und B der erwarteten Bedienfolge.", "against");
            if (commands.All(Expected))
                yield return new("transfer", "expected", "Alle erfassten Hebelbefehle folgen in 16 und 01 in beiden Starts der erwarteten Bedienfolge.", "against");
        }

        string? Contrast(GraComparisonRow row) => contrasts.GetValueOrDefault((row.Module, row.Step))?.Pattern;

        HypothesisEvidence Counter(string id, GraComparisonRow row) =>
            new(id, row.Step, contrasts[(row.Module, row.Step)].Finding, "against");
    }

    private static bool Comparable(GraComparisonRow row) => row.ComparisonState is "same" or "changed";
    private static bool Expected(GraComparisonRow row) => row is { A.State: "expected", B.State: "expected" } && Comparable(row);
}
