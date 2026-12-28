using OBDetektiv.Core;

internal static class GraLabRejectionChecks
{
    internal static void Verify(Action<bool,string> check)
    {
        foreach (var name in new[] { "pending", "mismatch" })
        {
            var report = GraLab.Run(name);
            var withoutSet = report.Tracks.Where(t => t.Signal is not { Step:"set", Channel:"01" }).ToArray();
            check(!GraLab.Passed(name,report with { Tracks=withoutSet }), name+" needs the engine SET channel");
        }

        var gap = GraLab.Run("brake-gap");
        foreach (var replacement in new GraPoint?[]{null,gap.Tracks[0].Points[2] with { Quality="ok" }})
        {
            var tracks = gap.Tracks.ToArray();
            tracks[0] = tracks[0] with { Points=[..tracks[0].Points[..2],replacement!] };
            check(!GraLab.Passed("brake-gap",gap with { Tracks=tracks }),
                "missing point or a different quality cannot certify the expected timeout");
        }
        foreach (var invalid in new[]{null,"brake-timeout","identity?","mismatched","pending?"})
            check(!GraLab.Passed(invalid!,gap),"unrecognized signal scenario "+invalid);

        var missing = GraCycleLab.Run("gap");
        foreach (string[]? phases in new string[]?[]{null, [], ["after","during"]})
        {
            var rows = missing.Rows.ToArray();
            rows[0] = rows[0] with { UnknownPhases=phases! };
            check(!GraCycleLab.Passed("gap",missing with { Rows=rows }),"a gap needs exactly the expected missing phase");
        }

        var partial = GraCycleLab.Run("partial");
        var brake = partial.Rows.Single(r=>r.Step=="brake-pedal");
        foreach (var row in new[]{brake with { Step="brake-switch" }, brake with { UnknownPhases=null! },
            brake with { UnknownPhases=[] }, brake with { ChangedPhases=null! },
            brake with { ChangedPhases=[] }, brake with { ChangedPhases=["after"] }})
        {
            var rows = partial.Rows.Select(r=>r==brake ? row : r).ToArray();
            check(!GraCycleLab.Passed("partial",partial with { Rows=rows }),
                "aggregate counts cannot replace the expected brake-pedal phases");
        }
    }
}
