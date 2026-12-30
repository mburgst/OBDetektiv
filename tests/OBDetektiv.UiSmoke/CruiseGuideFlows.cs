using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using OBDetektiv.Desktop;
using OBDetektiv.History;
using OBDetektiv.J2534;

internal static partial class OfflineWorkflows
{
    private static void CruiseGuideFlows(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        var db = new HistoryStore(Path.Combine(dir, "guides.db"));
        string Profile() => db.AddVehicle("Q5", "Test", "unknown", 2010, "unknown").Id;
        string owner = Profile(), other = Profile();
        var a = StandSessions.Create(owner, "A", null, "on", "working", "none", "", null, null);
        var b = a with { CycleId = "B", ReportedCruise = "failed" };
        var series = StandSeries.Review([a, b]);
        var history = new StandSeriesViewModel(db);
        history.SelectProfile(null, visible: false);
        history.ShowForProfile(StandSeries.Review([a, b with { Stop = "supply" }]), null);
        check(!history.HasGuide && history.StorageHint == "", "stopped-guide-no-save-prompt", history.StorageHint);
        history.ShowForProfile(series, null);
        history.Answer("yes");
        check(history.StorageHint.Contains("Ohne Profilauswahl") && history.CanUndo && db.CruiseGuides(owner).Count == 0,
            "unassigned-guide-stays-local-to-form", history.StorageHint);
        history.SelectProfile(other, visible: true);
        check(!history.HasResult && db.CruiseGuides(other).Count == 0, "no-adoption-by-same-name", history.Status);

        history.SelectProfile(null, visible: false);
        history.ShowForProfile(series, null);
        history.Answer("yes");
        history.SelectProfile(owner, visible: false);
        var saved = history.SavedGuides.Single();
        check(saved.Revision == 1 && db.LoadCruiseGuide(owner, saved.Basis).Answers == "inhibit=yes",
            "matching-profile-adopts-pending-answer", history.StorageHint);
        history.ShowForProfile(series, owner);
        VisitRestartSmoke.WaitUntil(() => history.HasGuide, "existing guide for reimported observations");
        var restored = history.Result;
        check(restored?.AnswerLog() == "inhibit=yes" && history.Status.Contains("wieder geöffnet"),
            "reimport-restores-answer", history.Status);
        foreach (var stale in new[] { saved with { ProfileId = other }, saved with { Revision = 42 } })
            check(history.ResumeAsync(stale).IsCompletedSuccessfully && ReferenceEquals(history.Result, restored),
                "ignore-outdated-guide-selection", history.Status);

        history.SelectProfile(owner, visible: false);
        history.Example();
        var example = history.Result;
        history.Enter();
        check(example != null && ReferenceEquals(history.Result, example), "enter-keeps-open-example", history.Status);

        // A stored answer from an unrelated path must fail replay. A late failure cannot clear a newer selection.
        db.SaveCruiseGuide(owner, saved.Basis, saved.Title, "transfer=yes", saved.Revision, null);
        var pending = history.ResumeAsync(saved);
        history.Example();
        example = history.Result;
        VisitRestartSmoke.WaitUntil(() => pending.IsCompleted, "superseded guide failed replay");
        check(ReferenceEquals(example, history.Result) && history.Status == "", "ignore-late-guide-error", history.Status);
        var current = history.ResumeAsync(saved);
        VisitRestartSmoke.WaitUntil(() => current.IsCompleted, "invalid answer reported");
        check(!history.HasResult && history.Status.Contains("nicht geöffnet") && history.HasSavedGuides,
            "failed-replay-retains-list-only", history.Status);
        history.SelectProfile("invalid", visible: true);
        check(!history.HasResult && !history.HasSavedGuides && history.Status.Contains("nicht verfügbar"),
            "invalid-guide-profile-clears-list", history.Status);

        // Dispatch clicks from a detached template and from controls without a guide.
        var view = new StandSeriesView();
        var click = typeof(StandSeriesView).GetMethod("Resume", BindingFlags.NonPublic | BindingFlags.Instance)!
            .CreateDelegate<EventHandler<RoutedEventArgs>>(view);
        vm.StandHistory.Example();
        var before = vm.StandHistory.Result;
        click(new Button { Tag = saved }, new(Button.ClickEvent));
        view.DataContext = vm;
        click(view, new(Button.ClickEvent));
        click(new Button { Tag = saved.Title }, new(Button.ClickEvent));
        check(ReferenceEquals(before, vm.StandHistory.Result), "ignore-detached-or-unbound-guide-click", vm.StandHistory.Status);
    }
}
