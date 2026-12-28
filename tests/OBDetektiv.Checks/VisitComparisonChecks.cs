using OBDetektiv.Core;
using System.Text;

internal static class VisitComparisonChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var series=ElmLiveLab.Run("drive-boost-low").Result.Recording!;
        var snapshot=ElmDataLab.Run("mil-on").Result.Data!;
        var capture=Guid.NewGuid();
        var battery=VisitBattery.From(ElmBatteryLab.Run("weak").Result);
        var fault=VisitFaultReading.From(ElmFaultLab.Run("multi").Result,true)!;
        var empty=new VisitSnapshot(Guid.NewGuid(),null,DateTimeOffset.UnixEpoch,VisitOrigin.Example,"demo","","","","",
            null,"",null,null,null,null);
        var full=empty with { Faults=new(capture,fault), Recording=new(capture,series), Battery=new(capture,battery),
            Data=new(capture,snapshot), ScenarioCodes=["P0128"] };
        void BadSelection(Action read, string message)
        {
            try { read(); check(false, message); }
            catch (ArgumentException) { check(true, message); }
        }
        BadSelection(() => VisitComparison.Inspect(empty, full, (VisitTimeBasis)999), "Reject unknown alignment basis");
        var differences = VisitComparison.Inspect(empty, full).SeriesDetails;
        BadSelection(() => differences.Page(0), "Detail pages start at one");
        BadSelection(() => differences.Page(differences.Page(1).PageCount + 1), "No page after final differences");
        BadSelection(() => differences.Page(1, "unknown"), "Unknown group is not an empty series");
        foreach (var group in differences.Groups)
        {
            var page = differences.Page(1, group);
            check(page.Total > 0 && page.Rows.All(row => (row.Field.StartsWith(group + " · ") ||
                row.Field.Contains(" · " + group + " (")) && row.Before != row.After) &&
                differences.Page(1, group, true).Total == 0, "One-sided additions stay unpaired: " + group);
        }
        var failed = ElmDataLab.Run("mode06-fail").Result.Data!;
        var withTests = empty with { Data = new(capture, failed) };
        var rows = VisitComparison.Inspect(empty, withTests).SeriesDetails.Page(1, "Bordtests").Rows;
        check(rows.Any(x => x.After.Contains("nicht bestanden")) && rows.Any(x => x.After.Contains("Ergebnis offen")),
            "Detailed monitor results distinguish failed tests from counters without verdict");
        var byIndex = VisitComparison.Inspect(full, full, VisitTimeBasis.Position);
        check(byIndex.Summary.Count == 0 && byIndex.SeriesDetails.Count == 0, "Position comparison of same battery and recording");
        void Reversible(VisitSnapshot a,VisitSnapshot b,string reason)
        {
            var added=VisitComparison.Compare(a,b);
            var removed=VisitComparison.Compare(b,a);
            check(added.Count>0 && added.Count==removed.Count &&
                added.Zip(removed).All(pair=>pair.First.Field==pair.Second.Field && pair.First.Before==pair.Second.After &&
                    pair.First.After==pair.Second.Before && pair.First.Before!=pair.First.After),reason);
        }
        // A missing observation on either side is not the same as a present, empty observation.
        Reversible(empty,full,"Add and remove all four observations");
        Reversible(empty,empty with {ScenarioCodes=[]},"Explicit empty scenario");
        Reversible(empty,empty with {Data=new(capture,snapshot with {Readiness=null,FreezeFrame=[],Tests=[]})},
            "Incomplete vehicle snapshot");
        Reversible(full,full with {Data=new(capture,snapshot with {Readiness=null,Values=[],FreezeFrame=[],Tests=[]})},
            "Remove fields from an existing snapshot");
        Reversible(full,full with {Battery=new(capture,new VisitBattery(battery.Source,battery.State,
            battery.Message,battery.CapturedUtc,battery.Points.Skip(1).ToArray()))},
            "Different curve lengths");
        Reversible(full,full with {Recording=new(capture,series with {Stop=new("rpm","timeout")})},
            "Late stop reason remains visible");
        var other=Guid.NewGuid();
        var again=full with {Faults=new(other,fault),Data=new(other,snapshot),Recording=new(other,series),Battery=new(other,battery)};
        check(VisitComparison.Compare(full,again).Count==4,"Separate acquisitions even with identical payloads");

        var values=series.Frames[0].Values.ToArray();
        values[0]=values[0] with {Value=null,Quality="unsupported",ReceivedUtc=null};
        var changed=series.Frames.ToArray();
        changed[0]=changed[0] with { Values=values };
        changed[^1]=changed[^1] with { CapturedAt=changed[^1].CapturedAt.AddSeconds(1) };
        var edits=VisitComparison.Compare(full,full with {Recording=new(capture,series with {Frames=changed})});
        check(edits.Count>=2 && edits.Any(c=>c.After.Contains("unsupported")),"Missing reading plus a later frame edit");
        var a=snapshot.Values[0];
        var different=snapshot with {Values=[a with {Raw="synthetic-detail"},..snapshot.Values.Skip(1)]};
        check(VisitComparison.Compare(full,full with {Data=new(capture,different)}) is [{ } delta] &&
            delta.Before!=delta.After && !delta.After.Contains("synthetic-detail"),"Detail-only edit stays visible without raw bytes");

        var mask=new string('X',16);
        check(VisitComparison.Compare(empty with {Notes=mask+"1"},empty with {Notes=mask+"2"}) is [{ } masked] &&
            masked.Before!=masked.After && masked.Before.Contains(VinMask.Placeholder) &&
            masked.After.Contains(VinMask.Placeholder) && !masked.After.Contains(mask),"Different masked notes still signal a change");
        var strict=new UTF8Encoding(false,true);
        // Place a surrogate pair across both potential excerpt boundaries.
        foreach (var (prefix,suffix) in new[]{ (new string('a',70)+"🚙"+new string('x',47),new string('b',320)),
            ("",new string('a',238)+"🚙"+new string('b',160)) })
        {
            var edit=VisitComparison.Compare(empty with {Notes=prefix+"A"+suffix},empty with {Notes=prefix+"B"+suffix}).Single();
            check(edit.Before.Contains('A') && edit.After.Contains('B') && strict.GetByteCount(edit.Before)>0 &&
                strict.GetByteCount(edit.After)>0 && edit.After.EndsWith("…"),"UTF-16 safe note excerpts");
        }
    }
}
