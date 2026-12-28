using Avalonia.Controls;
using Avalonia.Controls.Templates;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.J2534;

internal static partial class OfflineWorkflows
{
    private sealed class EmptyPageTemplate : IDataTemplate
    {
        public bool Match(object? data) => true;
        public Control? Build(object? data) => null;
    }

    private static void DesktopBoundaries(string root, Action<bool, string, string> check)
    {
        var missing = new ExportPaths("", () => throw new Exception("Resolved an absent profile"), false);
        var target = Path.Combine(root, "unrelated", "example.json");
        check(missing.DefaultPath("example.json") == "" && missing.PrepareExport(target) == target &&
            !Directory.Exists(Path.GetDirectoryName(target)), "missing-profile-does-not-create-relative-export", target);
        var privateFolder = Path.Combine(root, "ExportFolder");
        var windows = new ExportPaths(root, () => privateFolder, true);
        var unix = new ExportPaths(root, () => privateFolder, false);
        var alias = Path.Combine(root, "exportfolder", "filename.json");
        check(unix.PrepareExport(alias) == alias && !Directory.Exists(privateFolder),
            "case-sensitive-export-must-match-exactly", privateFolder);
        check(windows.PrepareExport(alias) == alias && Directory.Exists(privateFolder) &&
            windows.DefaultPath("a.json") == Path.Combine(privateFolder, "a.json"),
            "windows-creates-only-configured-export-folder", privateFolder);

        var snapshot = new SupplyReplay("simulation","simulation",
            [new(1,null,12.6m,"ok",false,"fixture")],12.6m,12.6m,0,1,false,null,"fixture");
        var summary = MainViewModel.SnapshotSummary(snapshot, true);
        check(summary.Contains("Zeit unbekannt") && summary.Contains("SIMULATION") && summary.Contains("unverändert"),
            "snapshot-does-not-invent-capture-time", summary);
        string names = MainViewModel.LiveNames(["rpm","fixture-metric"]);
        check(names == ObdMode01.Find("rpm")!.Label + ", fixture-metric", "preserve-unknown-metric-label", names);
        var picture = new PictureItem("fixture","report",FindingLevel.Normal,"unchanged","");
        var row = VisitReportViewModel.PictureLine(picture);
        check(row.LevelText == "unauffällig" && row.Next == "", "no-fabricated-followup", row.Text);
        check(VisitReportViewModel.PictureLine(picture with { NextStep = null! }).Next == "",
            "absent-followup-has-no-prefix", row.Text);
        var notice = VisitReportViewModel.PictureLine(picture with { Level=FindingLevel.Notice, NextStep="prüfen" });
        check(notice.LevelText == "beobachten" && notice.Next.EndsWith("prüfen"), "notice-retains-followup", notice.Next);

        var page = new DeferredPage { IsVisible = false, PageTemplate = new EmptyPageTemplate() };
        var window = new Window { Content = page };
        try
        {
            window.Show();
            try
            {
                page.IsVisible = true;
                check(false, "empty-template-rejected", "missing template unexpectedly accepted");
            }
            catch (InvalidOperationException ex) when (ex.Message == "Tab template produced no view.")
            {
                check(page.Child == null, "empty-template-rejected", ex.Message);
            }
        }
        finally { window.Close(); }
    }
}
