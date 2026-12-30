using System.Globalization;
using OBDetektiv.Core;

namespace OBDetektiv.J2534;

public sealed record StandStart(string CycleId, string? IgnitionUtc, string Lever, string Function,
    bool Stopped, bool HasSignals, string Revision);

public sealed record StandCounts(string Lever, int Working, int Failed, int Unknown, int Stopped);

public sealed partial record StandSeries(string Source, string? VehicleProfileId, StandStart[] Starts, StandCounts[] Counts,
    StandStopCheck[] Stops, StandSessionReview? Pair, string NextCheck)
{
    public string Schema => "autodiag.stand-series.v1";
    public GraGuide? Guide { get; private init; }
    public string Label => Source == "simulation" ? "SIMULATION" : "Manuell zugeordnet · ungeprüft";
    public string Context => VehicleProfileId == null ? Label : $"{Label} · Profil {VehicleProfileId}";
    public string Limit => "Funktion und Hebelstellung laut Angabe. Stopps zählen separat. Keine bestätigte Ursache oder Live-Freigabe.";
    public string Selection => Pair is { B: { } b } pair
        ? $"Gegenprobe bei Hebel {pair.A.Lever} vor der Zündung\nA · {pair.A.CycleId} · funktionierte\nB · {b.CycleId} · ausgefallen"
        : "";

    public static StandSeries Load(string[] paths)
    {
        CheckCount(paths.Length);
        return Review(paths.Select(StandSessions.Load).ToArray());
    }

    private static void CheckCount(int count)
    {
        if (count is < 2 or > GraCycleSeries.Limit)
            throw new InvalidDataException($"Bitte 2 bis {GraCycleSeries.Limit} Standprotokolle auswählen.");
    }

    public static StandSeries Review(IReadOnlyList<StandSession> sessions)
    {
        CheckCount(sessions.Count);
        var entries = sessions.Select(StandSessions.Inspect).ToArray();
        var first = sessions[0];
        if (sessions.Any(s => s.Source != first.Source || s.VehicleProfileId != first.VehicleProfileId))
            throw new InvalidDataException("Nur Standprotokolle derselben Quelle und desselben Fahrzeugprofils auswählen.");

        // Check the whole selection, including starts that will not be recommended.
        GraCycleSeries.DistinctRevisions(sessions.Select(s => s.Gra).OfType<GraCycle>());
        for (int i = 1; i < entries.Length; i++)
        for (int j = 0; j < i; j++)
            StandSessions.RequireDistinct(entries[j], entries[i]);

        var starts = entries.Select(e => new StandStart(e.CycleId, e.IgnitionUtc, e.Lever, e.Function,
            e.HasStop, e.Gra != null, e.Revision)).ToArray();
        var counts = entries.GroupBy(e => e.LeverBefore).Select(group => new StandCounts(group.First().Lever,
            group.Count(e => !e.HasStop && e.ReportedCruise == "working"),
            group.Count(e => !e.HasStop && e.ReportedCruise == "failed"),
            group.Count(e => !e.HasStop && e.ReportedCruise == "unknown"),
            group.Count(e => e.HasStop))).ToArray();
        var stops = StandStopPlan.Build(entries.Select(e => (e.CycleId, (StandObservation?)e)).ToArray());
        var pair = stops.Length == 0 ? SelectPair(sessions, entries) : null;
        string next = stops.Length > 0 ? "Stopp · " + stops[0].Summary :
            pair == null ? MissingEvidence(entries) : FollowUp(pair);
        return new(first.Source, first.VehicleProfileId, starts, counts, stops, pair, next)
        {
            Guide = pair == null ? null : GraGuide.Build(pair.Signals, []),
            Inputs = pair?.VehicleProfileId == null ? [] : sessions.ToArray()
        };
    }

    public StandSeries Answer(string step, string value)
    {
        if (Guide?.Next is not { } current || current.Id != step || value is not ("yes" or "no" or "unknown"))
            throw new InvalidDataException("Nur die aktuelle Prüffrage mit yes, no oder unknown beantworten.");
        bool prioritized = History != null && GraGuide.Build(Pair?.Signals, Guide.Answers).Next?.Id != step;
        return RecordAnswer(current, value, prioritized);
    }

    private StandSeries RecordAnswer(GraQuestion step, string value, bool prioritized) =>
        this with { Guide = GraGuide.Build(Pair?.Signals,
            [.. Guide!.Answers, new(step, value) { Prioritized = prioritized }], History) };

    public StandSeries Undo() => Guide is { Answers.Length: > 0 }
        ? this with { Guide = GraGuide.Build(Pair?.Signals, Guide.Answers[..^1], History) }
        : this;

    private static string FollowUp(StandSessionReview pair)
    {
        if (pair.Signals != null) return pair.NextCheck;
        var missing = pair.A.Gra != null ? "B" : pair.B?.Gra != null ? "A" : "A und B";
        return $"Für {missing} fehlen Signalaufnahmen. Bitte die Werkstatt um einen Vergleich der SET-Signale " +
            "in Lenksäule und Motorsteuergerät sowie der Brems- und Sperrsignale in beiden Zuständen.";
    }

    private static string MissingEvidence(StandObservation[] entries)
    {
        if (entries.All(e => e.ReportedCruise == "unknown"))
            return "Die Funktion ist bei allen Starts offen. Eine bekannte Funktion oder einen Ausfall getrennt von der Hebelstellung dokumentieren.";
        if (!entries.Any(e => e.ReportedCruise == "failed"))
            return "Ein dokumentierter Ausfall fehlt. Ein Protokoll mit Ausfall und gleicher Hebelstellung ergänzen.";
        if (!entries.Any(e => e.ReportedCruise == "working"))
            return "Eine Gegenprobe mit funktionierendem Tempomat und gleicher Hebelstellung fehlt.";
        return "Für Funktion und Ausfall fehlt eine gemeinsame bekannte Hebelstellung. Die Stellung vor der Zündung in den ursprünglichen Aufzeichnungen prüfen.";
    }

    // Prefer comparable evidence, never the number of discrepancies. Unknown times sort last.
    private static StandSessionReview? SelectPair(IReadOnlyList<StandSession> sessions, StandObservation[] entries)
    {
        var candidates =
            from a in entries
            where a.LeverBefore != "unknown" && a.ReportedCruise == "working"
            from b in entries
            where a.LeverBefore == b.LeverBefore && b.ReportedCruise == "failed"
            let complete = a.Gra != null && b.Gra != null
                ? GraCycles.CompareTracks(a.Gra, b.Gra).Count(r => r.State is "same" or "changed") : 0
            let distance = a.IgnitionUtc != null && b.IgnitionUtc != null
                ? (Utc(a.IgnitionUtc) - Utc(b.IgnitionUtc)).Duration() : TimeSpan.MaxValue
            select new { A = a.CycleId, B = b.CycleId, Complete = complete, Distance = distance };

        var best = candidates.OrderByDescending(c => c.Complete).ThenBy(c => c.Distance)
            .ThenBy(c => c.A, StringComparer.Ordinal).ThenBy(c => c.B, StringComparer.Ordinal).FirstOrDefault();
        return best == null ? null : StandSessions.Review(sessions.Single(s => s.CycleId == best.A),
            sessions.Single(s => s.CycleId == best.B));

        static DateTimeOffset Utc(string time) => DateTimeOffset.Parse(time, CultureInfo.InvariantCulture);
    }

    public string Html()
    {
        var sheet = new OfflineTestSheet("Tempomat · Vergleich der Starts", Label);
        sheet.Heading(Guide == null ? "Nächster Schritt" : "Ausgangsbefund");
        sheet.Text(NextCheck);
        foreach (var stop in Stops.Skip(1)) sheet.Text(stop.Summary);
        if (Pair != null)
        {
            sheet.Heading("Gegenprobe");
            sheet.Text(Selection);
            foreach (var finding in Pair.Findings) sheet.Text(finding);
        }
        if (Guide != null)
        {
            WriteGuide(sheet, Guide);
            if (HistorySummary.Length != 0) sheet.Text(HistorySummary);
        }
        sheet.Heading("Alle Starts");
        sheet.StartTable("Hebel vorher", "Funktioniert", "Ausfall", "Offen", "Stopp");
        foreach (var row in Counts)
            sheet.Row(row.Stopped > 0, row.Lever, $"{row.Working}", $"{row.Failed}", $"{row.Unknown}", $"{row.Stopped}");
        sheet.EndTable();
        sheet.StartTable("Start", "Zündung (UTC)", "Hebel", "Tempomat", "Signale", "Stopp");
        foreach (var row in Starts)
            sheet.Row(row.Stopped, row.CycleId, row.IgnitionUtc ?? "unbekannt", row.Lever, row.Function,
                row.HasSignals ? "vorhanden" : "offen", row.Stopped ? "ja" : "kein Eintrag");
        sheet.EndTable();
        sheet.Text(Limit);
        return sheet.Finish();
    }

    private static void WriteGuide(OfflineTestSheet sheet, GraGuide guide)
    {
        sheet.Heading("Q5 · Geführte Prüfung");
        sheet.Text(guide.Advice);
        if (guide.Next is { } next)
        {
            sheet.Text($"Schritt {guide.Answers.Length + 1} · {next.Question}");
            sheet.Text(next.Instruction);
        }
        if (guide.Causes.Length > 0)
        {
            sheet.StartTable("Rang", "Mögliche Ursache", "Einordnung", "Begründung");
            int rank = 0;
            foreach (var cause in guide.Causes)
                sheet.Row(cause.Status == "mixed", (++rank).ToString(CultureInfo.InvariantCulture), cause.Title,
                    GraGuide.Status(cause), GraGuide.Reason(cause));
            sheet.EndTable();
        }
        if (guide.Answers.Length > 0)
        {
            sheet.Heading("Manuelle Angaben");
            foreach (var answer in guide.Answers) sheet.Text(answer.Step.Question + " · " + answer.Label);
        }
        sheet.Text(guide.Limit);
    }
}
