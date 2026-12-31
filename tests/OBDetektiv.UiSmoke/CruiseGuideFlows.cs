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

        var next = StandSeries.Review([a with { CycleId = "C" }, b with { CycleId = "D" }]);
        void SupersedeComparison(string name)
        {
            var opening = history.ShowForProfile(next, owner);
            history.Example();
            var replacement = history.Result;
            VisitRestartSmoke.WaitUntil(() => opening.IsCompleted, name);
            check(opening.IsCompletedSuccessfully && replacement?.Source == "simulation" &&
                ReferenceEquals(history.Result, replacement) && history.Status == "", name, history.Status);
        }
        SupersedeComparison("late-history-comparison-keeps-new-selection");
        // Preserve the cached list while the private database is temporarily unavailable.
        var offline = db.DatabasePath + ".offline";
        File.Move(db.DatabasePath, offline);
        try
        {
            SupersedeComparison("late-history-error-keeps-new-selection");
            var unavailable = history.ShowForProfile(next, owner);
            VisitRestartSmoke.WaitUntil(() => unavailable.IsCompleted, "unavailable earlier guides");
            check(unavailable.IsCompletedSuccessfully && ReferenceEquals(history.Result, next) &&
                history.Status.Contains("Verlauf nicht verglichen") && history.CanAnswer,
                "history-error-preserves-current-pair", history.Status);
        }
        finally { File.Move(offline, db.DatabasePath); }
        var reopened = history.ShowForProfile(next, owner);
        VisitRestartSmoke.WaitUntil(() => reopened.IsCompleted, "earlier guides available again");
        check(history.Result?.History is { Compared: 1, Skipped: 0 } && history.Status == "" &&
            db.CruiseGuides(owner).Single() == saved, "history-comparison-recovers-without-writing", history.Status);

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
