using System.Globalization;

namespace OBDetektiv.Core;

public sealed record CycleCount(int Complete, int Atypical);
public sealed record CycleSignal(string Module, string Step, CycleCount Working, CycleCount Failed,
    int Unknown, int Incomplete, int Stopped, int Blocked, string[] Reasons);
public sealed record CycleRevision(string Id, string Revision, string? CapturedUtc, string Reported);
public sealed record GraCycleSeries(string Schema, string Source, string? ProfileId,
    CycleRevision[] Cycles, CycleSignal[] Signals)
{
    public const int Limit = 32;
    public string Summary => $"{Source} · {Cycles.Length} Zündzyklen · auffällig / vollständig je gemeldeter Funktion. Keine Ursache belegt.\n" +
        string.Join("\n", Signals.Select(s => $"{GraFollowUp.Name(s.Module, s.Step)} · funktioniert {s.Working.Atypical}/{s.Working.Complete}" +
            $" · ausgefallen {s.Failed.Atypical}/{s.Failed.Complete} · unbekannt {s.Unknown} · Lücken {s.Incomplete} · Stopp {s.Stopped} · gesperrt {s.Blocked}" +
            (s.Reasons.Length > 0 ? " · " + string.Join(", ", s.Reasons) : "")));

    public static GraCycleSeries Load(string[] paths)
    {
        CheckCount(paths.Length);
        return Build(paths.Select(GraCycles.Load).ToArray());
    }

    private static void CheckCount(int count)
    {
        if (count is < 2 or > Limit) throw new InvalidDataException($"2 bis {Limit} Zündzyklen auswählen.");
    }

    internal static CycleRevision[] DistinctRevisions(IEnumerable<GraCycle> cycles)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashes = new HashSet<string>();
        var times = new HashSet<DateTimeOffset>();
        var revisions = new List<CycleRevision>();
        foreach (var cycle in cycles)
        {
            var ctx = cycle.Context;
            if (!ids.Add(ctx.CycleId) || !hashes.Add(GraCycles.Revision(cycle.Capture)) ||
                cycle.Capture.CapturedUtc is { } time && !times.Add(DateTimeOffset.Parse(time, CultureInfo.InvariantCulture)))
                throw new InvalidDataException("Doppelter Zyklus, Aufnahme oder Erfassungszeit.");
            revisions.Add(new(ctx.CycleId, GraCycles.Revision(cycle), cycle.Capture.CapturedUtc, ctx.ReportedCruise));
        }
        return revisions.ToArray();
    }

    public static GraCycleSeries Build(IReadOnlyList<GraCycle> cycles)
    {
        CheckCount(cycles.Count);
        var reviews = cycles.Select(GraCycles.Review).ToArray();
        var profile = cycles[0].Context.VehicleProfileId;
        if (reviews.Any(r => r.Source != reviews[0].Source) || cycles.Any(c => c.Context.VehicleProfileId != profile))
            throw new InvalidDataException("Unterschiedliche Quellen oder Profile.");
        var revisions = DistinctRevisions(cycles);

        CycleSignal Count(string module, string step)
        {
            var reasons = new HashSet<string>();
            int working = 0, workingOdd = 0, failed = 0, failedOdd = 0;
            int incomplete = 0, unknown = 0, stopped = 0, blocked = 0;
            (GraIdentity Identity, GraTrack Track)? baseline = null;
            for (int i = 0; i < cycles.Count; i++)
            {
                var ctx = cycles[i].Context;
                if (GraFollowUp.OutsideSupplyRange(ctx.SupplyVolts)) { stopped++; continue; }
                var review = reviews[i];
                var track = review.Tracks.FirstOrDefault(t => t.Signal.Channel == module && t.Signal.Step == step);
                if (track is null) { incomplete++; continue; }
                var identity = review.Identities.Single(x => x.Module == module);
                if (GraCycles.Incompatible(baseline?.Identity ?? identity, identity, baseline?.Track ?? track, track) is { } reason)
                {
                    blocked++;
                    reasons.Add(reason);
                    continue;
                }
                if (track.Points.Any(p => !p.Active.HasValue)) { incomplete++; continue; }
                if (ctx.ReportedCruise == "unknown") { unknown++; continue; }
                baseline ??= (identity, track);
                bool atypical = track.State != "expected";
                if (ctx.ReportedCruise == "working") { working++; if (atypical) workingOdd++; }
                else { failed++; if (atypical) failedOdd++; }
            }
            return new(module, step, new(working, workingOdd), new(failed, failedOdd),
                unknown, incomplete, stopped, blocked, reasons.ToArray());
        }

        var signals = reviews.SelectMany(r => r.Tracks).Select(t => (t.Signal.Channel, t.Signal.Step)).Distinct()
            .Select(k => Count(k.Channel, k.Step)).OrderByDescending(s => s.Failed.Atypical).ThenBy(s => s.Module).ThenBy(s => s.Step).ToArray();
        return new("autodiag.gra-series.v1", reviews[0].Source, profile, revisions, signals);
    }
}
