using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;

internal static class MeasurementCaptureChecks
{
    // Use a separate visit and database. The GUI and CLI inspect the same synthetic evidence.
    internal static TelemetryRecording Recording(int row, bool lowerLoad, DateTimeOffset? start = null)
    {
        var frames = new List<TelemetryFrame>();
        for (int section = 0; section < (lowerLoad ? 2 : 1); section++)
        {
            bool reduced = section == 0 && row > 0;
            Dictionary<string, double> readings = new()
            {
                ["speed"] = 80, ["rpm"] = 2100, ["load"] = section == 0 ? 85 : 40,
                ["coolant"] = 88, ["voltage"] = 14, ["iat"] = 32, ["baro"] = 100,
                ["map"] = reduced ? 140 : 180, ["maf"] = reduced ? 40 : 60, ["rail"] = reduced ? 600 : 400
            };
            for (int i = 0; i < 6; i++)
            {
                var values = ObdMode01.Live(true).Where(p => readings.ContainsKey(p.Key))
                    .Select(p => new Measurement(p.Key, p.Label, p.Unit, readings[p.Key], "ok")).ToArray();
                frames.Add(new((start ?? DateTimeOffset.UnixEpoch).AddMinutes(row).AddSeconds(section * 15 + i), values));
            }
        }
        return Telemetry.MakeDemo(1) with { Source = ElmLive.SimulationSource, Frames = frames };
    }

    internal static ManeuverRecurrence Create(string root)
    {
        var store = new HistoryStore(Path.Combine(root, "capture.db"));
        var visit = new VisitSnapshot(Guid.NewGuid(), null, DateTimeOffset.UnixEpoch, VisitOrigin.Example,
            "Demo", "", "", "", "", null, "", null, null, null, null);
        for (int i = 0; i < 3; i++)
            store.SaveVisit(visit with { Recording = new(Guid.NewGuid(), Recording(i, false)) }, i);
        File.WriteAllText(Path.Combine(root, "capture.id"), visit.Id.ToString("N"));
        // Keep the notes-only revision separate from the three observations used for recurrence.
        var notesOnly = visit with { Id = Guid.NewGuid(), Notes = "Ohne Messreihe" };
        store.SaveVisit(notesOnly, 0);
        store.SaveVisit(notesOnly with { Recording = new(Guid.NewGuid(), Recording(0, false)) }, 1);
        if (store.InspectVisitVersions(notesOnly.Id, null, 1, 2).Maneuvers != null)
            throw new InvalidOperationException("The first revision cannot supply a maneuver comparison.");
        File.WriteAllText(Path.Combine(root, "no-series.id"), notesOnly.Id.ToString("N"));
        Telemetry.SaveNew(Recording(4, true), Path.Combine(root, "capture.json"));
        Telemetry.SaveNew(Recording(5, false), Path.Combine(root, "partial.json"));
        var report = store.ReviewVisitManeuvers(visit.Id, null);
        if (report.Findings.Single(f => f.MetricId == "map").Plan.Capture?.Kind != ManeuverCaptureKind.Recording ||
            report.Findings.Single(f => f.MetricId == "rail").Plan.Capture?.Kind != ManeuverCaptureKind.Pair)
            throw new InvalidOperationException("Expected one recording task and one independent pressure pair.");
        return report;
    }

    private static void CountercheckNavigation(ManeuverRecurrence report, int number, Action<bool, string> check)
    {
        var finding = report.Findings[number - 1];
        var answered = finding.Hypotheses.Select(h =>
            h.WithResult(new(CheckOutcome.Inconclusive, "Original note", DateTimeOffset.UnixEpoch))).ToArray();
        var finished = report with { Findings = [finding with { Hypotheses = answered }] };
        ResourceSelection(finished, check);
        int visits = 0;
        ManeuverCountercheck? opened = null;
        void Navigate(VisitCheckGuide owner, ManeuverCountercheck? review)
        {
            visits++;
            opened = review;
        }
        void NoSave(VisitCheckGuide _) => throw new Exception("Navigation cannot submit a decision");
        var partialHistory = report with { DetectedSources = [], UnreadableProfileVersions = 2 };
        var mapNumber = report.Findings.Select(f => f.MetricId).ToList().IndexOf("map") + 1;
        var map = new VisitCheckGuide(partialHistory, mapNumber, NoSave, Navigate);
        var rail = new VisitCheckGuide(partialHistory, number, NoSave, Navigate);
        check(map.ProfileDetails!.Contains("unlesbare Speicherstände · 2") &&
            map.CaptureHistory!.Contains("noch offen") && rail.CaptureHistory!.Contains("manuell bestätigen"),
            "partial-profile-distinguishes-missing-channels-from-manual-evidence");
        var done = new VisitCheckGuide(finished with { DetectedSources = [] }, 1, NoSave, Navigate);
        check(!done.HasCaptureHistory && done.HasProfile, "no-history-prompt-without-an-open-capture");
        var guide = new VisitCheckGuide(finished, 1, NoSave, Navigate);
        var first = guide.Countercheck;
        guide.CountercheckCommand.Execute(null);
        check(guide.Countercheck == first, "empty-countercheck-command-does-not-navigate");
        check(guide.HasOtherCounterchecks && guide.CanOpenCountercheck && !guide.HasStep &&
            first != null, "counterchecks-after-finishing-all-causes");
        for (int i = 0; i < guide.Plan.Counterchecks.Count; i++)
        {
            var item = guide.Plan.Counterchecks[i];
            bool shared = guide.Plan.Counterchecks.Count(c => c.Priority == item.Priority) > 1;
            check(guide.Countercheck == item && guide.BrowsingAlternatives == (i > 0) &&
                guide.CountercheckHeading.Contains(i == 0 ? "empfohlen" : "Weitere") &&
                guide.CountercheckPosition.Contains($"{i + 1} von {guide.Plan.Counterchecks.Count}") &&
                guide.CountercheckPosition.Contains($"Priorität {item.Priority}") &&
                guide.CountercheckPosition.Contains("geteilt") == shared &&
                guide.Benefit.Contains(item.Benefit.Explanation) &&
                (item.Benefit.Limitation == null || guide.Benefit.Contains(item.Benefit.Limitation)),
                $"countercheck-current-page-{i}");
            guide.CountercheckCommand.Execute("next");
        }
        check(guide.Countercheck == first, "countercheck-next-wraps-once");
        guide.CountercheckCommand.Execute("next");
        guide.CountercheckCommand.Execute("recommended");
        guide.CountercheckCommand.Execute("recommended");
        check(guide.Countercheck == first && first?.CauseId == guide.Plan.RecommendedCountercheckId &&
            !guide.BrowsingAlternatives && visits == 0, "return-to-recommendation-does-not-open-a-draft");
        guide.Note = "pending";
        guide.CountercheckCommand.Execute("open");
        guide.Note = "";
        guide.SelectedAnswer = guide.Answers[0];
        guide.CountercheckCommand.Execute("open");
        check(visits == 0 && !guide.CanOpenCountercheck, "pending-answer-or-note-blocks-navigation");
        guide.SelectedAnswer = null;
        guide.CountercheckCommand.Execute("open");
        check(visits == 1 && opened == first, "countercheck-open-dispatches-selected-cause");
        var pair = guide.Plan.Counterchecks.Single(c => c.CauseId == "rail-control");
        var recent = DateTimeOffset.UtcNow.AddHours(-12);
        var visit = new VisitSnapshot(Guid.NewGuid(), "guide", recent.AddDays(-2), VisitOrigin.Example,
            "Demo", "", "", "", "", null, "", null, null, null, null);
        VisitSnapshot Series(TelemetryRecording data) => visit with { Recording = new(Guid.NewGuid(), data) };
        var yesterday = Series(Recording(0,false,recent.AddDays(-1)));
        var today = Series(Recording(0,false,recent));
        var single = ManeuverRecurrence.Analyze(today,false,0,[(1,today)]);
        var current = new VisitCheckGuide(finished with { DetectedSources=single.DetectedSources }, 1, NoSave, Navigate, pair);
        check(current.ProfileDetails!.Contains("unter einem Tag alt · eine Aufnahme") && !current.HasCaptureHistory,
            "a single recent observation is historical context, not a new countercheck");
        var incomplete = Recording(1,false,recent);
        incomplete = incomplete with { Frames=incomplete.Frames.Select(frame=>frame with
            { Values=frame.Values.Select(m=>m.Id=="rpm" ? m with { Value=null, Quality="no-response" } : m).ToArray() }).ToArray() };
        var gap = ManeuverRecurrence.Analyze(yesterday,false,0,[(1,yesterday),(2,Series(incomplete))]);
        var old = new VisitCheckGuide(finished with { DetectedSources=gap.DetectedSources }, 1, NoSave, Navigate, pair);
        check(old.ProfileDetails!.Contains("1 Tag alt · lückenhaft · kein Vorrang"),
            "an incomplete follow-up prevents preferring the older observation");

        var pending = new VisitCheckGuide(report, number, NoSave, Navigate, pair);
        var stale = new VisitCheckGuide(finished, 1, NoSave, Navigate, pair with { CauseId="unknown" });
        check(pending.Current?.Result==null && stale.Current==null && pending.Heading==stale.Heading &&
            !stale.HasStep && !stale.CanSubmit, "an unavailable or unanswered cause has no previous decision");

        var review = new VisitCheckGuide(finished, 1, NoSave, Navigate, pair);
        check(review.Reviewing && !review.HasSuggestion && !review.HasFurtherCheck && review.Note == "Original note" &&
            !review.CanSubmit, "countercheck-keeps-note-without-copying-prior-choice");
        review.SelectedAnswer = review.Answers.Single(a => a.Outcome == CheckOutcome.Inconclusive);
        check(review.HasFurtherCheck && review.FurtherCheck.Contains("Raildruck"), "countercheck-follow-up-for-unknown-pair");
        review.Capture!.NavigateCommand.Execute("begin");
        review.CountercheckCommand.Execute("open");
        review.CountercheckCommand.Execute("next");
        review.CountercheckCommand.Execute("return");
        check(visits == 1 && !review.CanNavigate && !review.CanSubmit, "active-capture-cannot-leave-review");
        review.Capture.NavigateCommand.Execute("cancel");
        review.CountercheckCommand.Execute("return");
        check(visits == 2 && opened == null && review.Current?.Result?.Note == "Original note",
            "countercheck-return-does-not-submit-the-draft");

        var detached = new VisitCheckGuide(finished, 1, NoSave, Navigate, pair with { Capture = null });
        detached.CountercheckCommand.Execute("return");
        check(visits == 3 && opened == null && detached.HasStep && detached.CanNavigate && detached.Capture == null,
            "a-countercheck-without-a-capture-allows-return");

        var manual = new VisitCheckGuide(finished, 1, NoSave, Navigate, pair);
        var capture = manual.Capture!;
        void EnterPair(string second)
        {
            capture.NavigateCommand.Execute("begin");
            capture.NavigateCommand.Execute("enter");
            capture.First = "600";
            capture.Second = second;
            capture.Context = "Prüfstand";
            capture.NavigateCommand.Execute("review");
        }

        check(capture.FurtherCheck == null, "an-empty-pressure-pair-has-no-follow-up");
        EnterPair("600");
        check(capture.Reviewing && manual.FurtherCheck.Contains("Raildruck") && !manual.CanUseSuggestion,
            "inconclusive-pair-previews-its-own-next-step");
        capture.NavigateCommand.Execute("append");
        check(manual.HasFurtherCheck && manual.FurtherCheck.Contains("Raildruck") && !manual.CanSubmit,
            "accepted-inconclusive-pair-keeps-next-step-without-selecting-an-answer");
        EnterPair("400");
        check(capture.Reviewing && !manual.HasFurtherCheck,
            "new-directional-preview-hides-earlier-inconclusive-hint");
        capture.NavigateCommand.Execute("append");
        var suggested = manual.Suggestion!.Outcome;
        check(suggested != CheckOutcome.Inconclusive && !manual.HasFurtherCheck,
            "accepted-directional-pair-removes-old-hint");
        manual.SelectedAnswer = manual.Answers.Single(a => a.Outcome != suggested && a.Outcome != CheckOutcome.Inconclusive);
        check(manual.FurtherCheck.Contains("widerspricht") && manual.FurtherCheck.Contains("Raildruck") &&
            manual.Current?.Result?.Outcome == CheckOutcome.Inconclusive, "manual-conflict-warns-before-any-save");
        manual.SelectedAnswer = manual.Answers.Single(a => a.Outcome == suggested);
        check(!manual.HasFurtherCheck && manual.CanSubmit && manual.Current?.Result?.Note == "Original note",
            "aligning-the-draft-removes-the-warning-without-changing-history");
    }

    private static void ResourceSelection(ManeuverRecurrence finished, Action<bool, string> check)
    {
        static void NoSave(VisitCheckGuide _) => throw new Exception("Changing filters cannot save an answer");
        ManeuverCountercheck? opened = null;
        var guide = new VisitCheckGuide(finished, 1, NoSave, (_, item) => opened = item);
        var settings = guide.Settings;
        var original = guide.Plan;
        var flags = settings.Sources.Select(s => s.Source).ToArray();
        check(flags.Distinct().Count() == 6 && !flags.Contains(CountercheckSource.None) &&
            !flags.Contains(CountercheckSource.All) && flags.Aggregate((a, b) => a | b) == CountercheckSource.All &&
            settings.Sources.All(s => s.Label == CountercheckEffort.Describe(s.Source)),
            "every-individual-source-has-its-own-switch-and-label");
        int updates = 0;
        guide.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(guide.Plan)) updates++; };
        settings.Limit = null!;
        settings.Limit = new(12);
        settings.Limit = settings.Limit;
        check(updates == 0 && guide.Plan == original && guide.SettingsSummary.Contains("Ohne Zeitlimit") &&
            settings.Sources.Select(s => s.Label).Distinct().Count() == 6, "empty-unknown-and-unchanged-limits-ignored");

        guide.Note = "pending";
        guide.CountercheckCommand.Execute("next");
        settings.Limit = new(3);
        check(updates == 1 && guide.SettingsSummary.Contains("Bis 3 Min.") &&
            guide.Countercheck?.Effort is { Source: CountercheckSource.Context, Minutes: 3 } &&
            guide.Effort.StartsWith("Ca. 3 Min.") && !guide.BrowsingAlternatives && guide.Note == "pending",
            "budget-restarts-at-first-eligible-check-without-losing-draft");
        foreach (var choice in settings.Sources)
        {
            choice.Available = false;
            choice.Available = false;
        }
        check(updates == 7 && guide.SettingsSummary.Contains("0 von 6") && !guide.CanOpenCountercheck &&
            guide.Plan.RecommendedCountercheckId == null && guide.CountercheckHeading.Contains("Keine passende") &&
            guide.CountercheckPosition.StartsWith("Zurückgestellt · 1 von"), "deselecting-all-sources-clears-priorities-once");
        guide.Note = "";
        guide.CountercheckCommand.Execute("next");
        guide.CountercheckCommand.Execute("recommended");
        guide.CountercheckCommand.Execute("open");
        check(opened != null && opened == guide.Plan.Counterchecks[1] && !guide.BrowsingAlternatives &&
            guide.Effort.Contains(opened.DeferredReason!) && guide.CountercheckPosition.Contains("2 von"),
            "deferred-check-can-be-reviewed-but-has-no-recommended-shortcut");
        var review = new VisitCheckGuide(finished, 1, NoSave, (_, _) => { }, opened, settings);
        check(review.Reviewing && review.Effort == guide.Effort && review.Benefit == guide.Benefit &&
            review.SettingsSummary == guide.SettingsSummary && review.Note == "Original note" && !review.CanSubmit,
            "manual-review-retains-constraints-and-original-result");
        settings.Limit = settings.Limits[0];
        foreach (var source in settings.Sources) source.Available = true;
        check(updates == 14 && guide.Plan.RecommendedCountercheckId == original.RecommendedCountercheckId &&
            guide.SettingsSummary.Contains("6 von 6") && guide.Plan.Completed.SequenceEqual(original.Completed),
            "restoring-sources-keeps-completed-checks");

        var empty = finished with { Findings = [finished.Findings.Single() with { Hits = [] }] };
        var unavailable = new VisitCheckGuide(empty, 1, NoSave, (_, _) => { });
        unavailable.Settings.Limit = new(5);
        check(unavailable.SettingsSummary.Contains("Bis 5 Min.") &&
            unavailable.Countercheck is { Capture: null, Effort.Minutes: null } && unavailable.CountercheckControl == null &&
            unavailable.Effort.StartsWith("Keine Erfassung") && !unavailable.Effort.Contains("Min.") &&
            unavailable.Benefit.Contains("Abschnittswerte") && unavailable.Plan.RecommendedCountercheckId == null,
            "unavailable-capture-never-displays-a-zero-minute-estimate");
    }

    private static void ProfilePreferences(Action<bool, string> check)
    {
        // A save may fail before the controls are bound. The error must survive until an explicit retry.
        var detached = new VisitCountercheckSettings(_ => { }, new(), (_, _) => throw new IOException("Detached"));
        detached.Limit = new(5);
        VisitRestartSmoke.WaitUntil(() => detached.Completion.IsCompleted, "unbound preference write");
        check(detached.HasError && detached.Error.Contains("Detached") && detached.Limit.Minutes == 5 &&
            detached.Scope.Contains("für dieses Fahrzeugprofil"), "profile-error-persists-without-bound-controls");
        detached.Close();

        int attempts = 0;
        var persisted = new CountercheckResources();
        int updates = 0;
        var local = new VisitCountercheckSettings(_ => updates++, persisted);
        local.Limit = new(3);
        local.ResetCommand.Execute(null);
        local.ResetCommand.Execute(null);
        check(local.Scope.Contains("nur für diesen Vergleich") && updates == 2 &&
            local.Resources == persisted && local.Completion.IsCompletedSuccessfully,
            "without-a-profile-reset-is-local-and-idempotent");
        var editor = new VisitCountercheckSettings(_ => { }, persisted, (next, expected) =>
        {
            if (++attempts == 1) throw new IOException("Synthetic storage failure");
            if (persisted != expected) throw new InvalidOperationException("Stale settings");
            persisted = next;
        });

        var notifications = new List<string?>();
        editor.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
        editor.Limit = new(3);
        editor.Limit = new(10);
        editor.Sources[0].Available = false;
        VisitRestartSmoke.WaitUntil(() => editor.Completion.IsCompleted, "failed preference write");
        check(editor.HasError && editor.Error.Contains("Synthetic storage failure") && persisted == new CountercheckResources() &&
            editor.Resources.Minutes == 10 && attempts == 1, "failed-profile-write-retains-latest-selection");
        editor.RetryCommand.Execute(null);
        VisitRestartSmoke.WaitUntil(() => editor.Completion.IsCompleted, "preference retry");
        check(!editor.HasError && persisted == editor.Resources && attempts == 2, "profile-retry-commits-only-the-latest-selection");
        editor.ResetCommand.Execute(null);
        editor.Close();
        editor.Limit = new(15);
        editor.RetryCommand.Execute(null);
        editor.ResetCommand.Execute(null);
        VisitRestartSmoke.WaitUntil(() => editor.Completion.IsCompleted, "pending reset at close");
        check(persisted == new CountercheckResources() && editor.Resources == persisted && attempts == 3,
            "closing-flushes-reset-and-rejects-late-profile-edits");
        check(notifications.Count(n => n == nameof(editor.Error)) == 2 &&
            notifications.Count(n => n == nameof(editor.HasError)) == 2 &&
            notifications.Count(n => n == nameof(editor.Limit)) == 1 &&
            notifications.Count(n => n == nameof(editor.Sources)) == 1,
            "bound-profile-surfaces-error-recovery-and-refreshes-both-reset-controls-once");
    }

    internal static (ManeuverRecurrence Report, int Number) ControlVisit(string root)
    {
        var store = new HistoryStore(Path.Combine(root, "control.db"));
        var profile = store.AddVehicle("Demo", "Test", "Unknown", 2010, "Unknown");
        var visit = new VisitSnapshot(Guid.NewGuid(), profile.Id, DateTimeOffset.UnixEpoch, VisitOrigin.Example,
            "Demo", "", "", "", "", null, "", null, null, null, null);
        for (int i = 0; i < 3; i++)
            store.SaveVisit(visit with { Recording = new(Guid.NewGuid(), Recording(i, true)) }, i);
        var report = store.ReviewVisitManeuvers(visit.Id, profile.Id);
        int number = report.Findings.Select(f => f.MetricId).ToList().IndexOf("map") + 1;
        File.WriteAllLines(Path.Combine(root, "control.ids"), [profile.Id, visit.Id.ToString("N"), number.ToString()]);
        Telemetry.SaveNew(Recording(4, true, DateTimeOffset.UtcNow.AddDays(-1)), Path.Combine(root, "current.json"));
        return (report, number);
    }

    private static void ControlMeasurement(string root, Action<bool, string> check)
    {
        var (report, number) = ControlVisit(root);
        var finding = report.Findings[number - 1];
        var now = DateTimeOffset.UtcNow;
        foreach (var (start, warning) in new[]
        {
            (DateTimeOffset.UnixEpoch.AddDays(-1),true),
            (now.AddDays(-MeasurementObservation.WindowDays),true),
            (now.AddDays(-MeasurementObservation.WindowDays).AddHours(1),false),
            (now.AddHours(1),true)
        })
        {
            var inspected = ManeuverCaptureReview.Inspect(report,number,Recording(4,true,start.AddMinutes(-4)));
            check(inspected.Complete && inspected.Summary.Contains("keine aktuelle Kontrolle")==warning,
                "control-time-window-"+start.ToString("O"));
        }
        var guide = new VisitCheckGuide(report, number,
            _ => throw new Exception("Unexpected save"), (_, _) => throw new Exception("Unexpected navigation"));
        var view = new VisitCheckGuideView { DataContext = guide };
        var window = new Window { Content = view };
        bool Visible(string text)
        {
            Dispatcher.UIThread.RunJobs();
            return view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == text);
        }
        try
        {
            window.Show();
            const string label = "Kontrollmessung empfohlen";
            check(guide.CaptureControl is { Trigger: MeasurementControlTrigger.Historical } task &&
                Visible(label) && Visible(task.Instruction) && guide.Suggestion?.Outcome == CheckOutcome.Supports,
                "control-shows-exact-task-alongside-original-suggestion");
            guide.Settings.Limit = new(5);
            check(!Visible(label) && !guide.HasCapture && !guide.HasCaptureHistory, "control-hidden-when-over-budget");
            guide.Settings.ResetCommand.Execute(null);
            var draft = guide.Capture!;
            draft.NavigateCommand.Execute("begin");
            draft.NavigateCommand.Execute("enter");
            guide.Settings.Limit = new(5);
            check(guide.Capture == draft && draft.Entering, "control-filter-change-preserves-active-draft");
            draft.NavigateCommand.Execute("cancel");
            check(!guide.HasCapture && guide.Note == "", "control-cancel-applies-pending-limit");
            guide.Settings.ResetCommand.Execute(null);
            draft = guide.Capture!;
            draft.NavigateCommand.Execute("begin");
            draft.NavigateCommand.Execute("enter");
            var read = draft.OpenRecordingAsync(() => Task.FromResult<string?>(Path.Combine(root, "current.json")));
            VisitRestartSmoke.WaitUntil(() => read.IsCompleted, "control file review");
            read.GetAwaiter().GetResult();
            check(draft.Reviewing && !Visible(label) && draft.Preview.Contains("nur historisch → einmal belegt"),
                "control-reviewed-by-existing-wizard");
            draft.NavigateCommand.Execute("append");
            check(!Visible(label) && guide.Note.Contains("map=140kPa") && guide.ControlRecording != null &&
                guide.SuggestionHint.Contains("im Profil gespeichert") && guide.SelectedAnswer == null &&
                guide.Plan.Completed.Count == 0 && guide.Suggestion?.Source == "recording-capture",
                "control-acceptance-keeps-decision-explicit");
            guide.Note = "";
            check(Visible(label) && guide.Suggestion == finding.Plan.Suggestion && guide.ControlRecording == null,
                "control-removing-note-restores-prompt");

            var answered = finding.Hypotheses.Select(h => h.Id == "air-path"
                ? h.WithResult(new(CheckOutcome.Inconclusive, "", DateTimeOffset.UnixEpoch)) : h).ToArray();
            var updated = report with { Findings = [finding with { Hypotheses = answered }] };
            var review = new VisitCheckGuide(updated, 1, _ => { }, (_, _) => { });
            view.DataContext = review;
            check(review.CountercheckControl is { } control && Visible(control.Instruction),
                "control-on-countercheck-card");
            var opened = new VisitCheckGuide(updated, 1, _ => { }, (_, _) => { }, review.Countercheck);
            check(opened.CaptureControl == review.CountercheckControl && opened.Reviewing && opened.SelectedAnswer == null,
                "control-follows-selected-countercheck");

            var ids = File.ReadAllLines(Path.Combine(root, "control.ids"));
            var store = new HistoryStore(Path.Combine(root, "control.db"));
            var head = store.LoadVisit(Guid.Parse(ids[1]), ids[0]).Index;
            var vm = new VisitRecurrencesViewModel(store, head);
            VisitRestartSmoke.WaitUntil(() => vm.HasFindings, "control profile opened");
            vm.Selected = vm.Choices.Single(c => c.Number == number);
            vm.IsGuided = true;
            view.DataContext = vm.Guide;
            var active = vm.Guide!;
            var capture = active.Capture!;
            capture.NavigateCommand.Execute("begin");
            capture.NavigateCommand.Execute("enter");
            var preview = capture.OpenRecordingAsync(() => Task.FromResult<string?>(Path.Combine(root, "current.json")));
            VisitRestartSmoke.WaitUntil(() => preview.IsCompleted, "control profile preview");
            preview.GetAwaiter().GetResult();
            capture.NavigateCommand.Execute("append");
            check(store.ReviewVisitManeuvers(head.Id, head.ProfileId).DetectedSources!.All(s => !s.FromControl),
                "control-append-without-outcome-is-still-a-draft");
            active.SelectedAnswer = active.Answers.Single(a => a.Outcome == CheckOutcome.Inconclusive);
            active.SubmitCommand.Execute(null);
            VisitRestartSmoke.WaitUntil(() => !vm.SavingCheck, "control profile saved");
            check(vm.CheckMessage.Contains("Profil aktualisiert") && vm.Guide!.ProfileDetails!.Contains("Kontrollmessung zu Stand 3") &&
                vm.Guide.Plan.CaptureFor("air-path") is { Control: null } &&
                vm.Guide.Plan.Completed.Single().Outcome == CheckOutcome.Inconclusive &&
                store.LoadVisit(head.Id, ids[0]).Index == head, "control-submit-reassesses-source-independently-of-answer");
            vm.Close();

            // Add an older gap after the control has already been saved. The guide
            // counts acquisitions following the gap, independently of insertion order.
            string HistoryAfter(TelemetryRecording data)
            {
                var other = new VisitSnapshot(Guid.NewGuid(), ids[0], data.Frames[0].CapturedAt,
                    VisitOrigin.Example, "Demo", "", "", "", "", null, "", null, null, null, null)
                    { Recording = new(Guid.NewGuid(), data) };
                store.SaveVisit(other, 0);
                var reopened = store.ReviewVisitManeuvers(head.Id, ids[0]);
                return new VisitCheckGuide(reopened, number, _ => { }, (_, _) => { }).ProfileDetails!;
            }
            var missing = Recording(0, true, now.AddDays(-2));
            missing = missing with { Frames = missing.Frames.Select(frame => frame with
            {
                Values = frame.Values.Select(m => m.Id == "rpm" ? m with { Value = null, Quality = "no-response" } : m).ToArray()
            }).ToArray() };
            check(HistoryAfter(missing).Contains("1 Aufnahme seit der letzten Lücke"),
                "profile-counts-one-control-after-gap");
            check(HistoryAfter(Recording(0, true, now.AddHours(-2))).Contains("2 getrennte Aufnahmen seit der letzten Lücke"),
                "profile-counts-two-independent-recordings-after-gap");
        }
        finally { window.Close(); }
    }

    internal static void Verify(string root, Action<bool, string> check)
    {
        ProfilePreferences(check);
        ControlMeasurement(root, check);
        var report = Create(root);
        int Number(string id) => report.Findings.Select(f => f.MetricId).ToList().IndexOf(id) + 1;
        CountercheckNavigation(report, Number("rail"), check);
        var guide = new VisitCheckGuide(report, Number("map"),
            _ => throw new Exception("Unexpected save"), (_, _) => throw new Exception("Unexpected navigation"));
        check(!guide.HasCounterchecks && guide.Effort == "" && guide.CountercheckPosition == "" && guide.Benefit == "",
            "unanswered-plan-does-not-display-countercheck-details");
        var draft = guide.Capture!;
        var plan = draft.Plan;
        var good = Path.Combine(root, "capture.json");
        var partial = Path.Combine(root, "partial.json");
        OfflineWorkflows.MeasurementPicker(report, Number("map"), good, check);
        void Navigate(string action) => draft.NavigateCommand.Execute(action);
        void Open(Func<Task<string?>> picker)
        {
            var task = draft.OpenRecordingAsync(picker);
            VisitRestartSmoke.WaitUntil(() => task.IsCompleted, "measurement file picker");
            task.GetAwaiter().GetResult();
        }
        int requests = 0;
        Task<string?> Unexpected() { requests++; return Task.FromResult<string?>(null); }

        foreach (string action in new[] { "open", "return", "next", "unknown" })
            guide.CountercheckCommand.Execute(action);
        check(guide.CountercheckPosition == "" && guide.Benefit == "" && !guide.BrowsingAlternatives,
            "no-rank-or-prediction-before-an-answer");
        check(!guide.HasCounterchecks && !guide.HasOtherCounterchecks && !guide.CanOpenCountercheck &&
            guide.Countercheck == null && !guide.Reviewing, "no-countercheck-navigation-before-answers");
        guide.SelectedAnswer = guide.Answers[0];
        check(guide.CanSubmit && draft.HasTarget && draft.HasChannels && draft.Recording &&
            draft.Source.Contains(report.Source!) && draft.RecordingHint.Contains("Beispieldaten") &&
            draft.Heading.Contains("vorgeschlagen"), "capture-closed-simulation");
        Navigate("unknown");
        draft.NavigateCommand.Execute(null);
        Navigate("append");
        Navigate("review");
        Navigate("enter");
        Navigate("back");
        Open(Unexpected);
        check(!draft.Active && requests == 0 && guide.Note == "", "capture-closed-ignores-late-input");
        Navigate("begin");
        Navigate("begin");
        check(draft.Preparing && !guide.CanSubmit && draft.Heading.StartsWith("1 von"), "capture-prepare-blocks-save");
        Navigate("enter");
        Navigate("back");
        check(draft.Preparing && !draft.HasMessage, "capture-back-to-prepare");
        Navigate("enter");
        Navigate("enter");
        Navigate("review");
        check(draft.Entering && draft.Heading.StartsWith("2 von"), "capture-recording-requires-file");

        var pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var selection = draft.OpenRecordingAsync(() => pending.Task);
        Open(Unexpected);
        Navigate("cancel");
        check(draft.Busy && requests == 0 && draft.Entering && !guide.CanSubmit, "capture-only-one-picker");
        pending.SetResult(null);
        VisitRestartSmoke.WaitUntil(() => selection.IsCompleted, "cancel pending measurement file");
        selection.GetAwaiter().GetResult();
        check(!draft.Busy && !draft.HasMessage && draft.Entering, "capture-picker-cancel-preserves-stage");
        Open(() => throw new IOException("picker unavailable"));
        check(!draft.Busy && draft.Message.Contains("picker unavailable"), "capture-picker-failure-releases-lock");
        Open(() => Task.FromResult<string?>(Path.Combine(root, "absent.json")));
        check(draft.HasMessage && draft.Preview == "" && draft.Entering, "capture-read-failure-no-preview");
        Open(() => Task.FromResult<string?>(partial));
        check(draft.Entering && draft.Message.Contains("Geringere Last") && draft.Preview == "",
            "capture-incomplete-second-section-not-accepted");
        Open(() => Task.FromResult<string?>(good));
        Open(Unexpected);
        check(requests == 0 && draft.Reviewing && draft.Heading.StartsWith("3 von") && !draft.HasMessage &&
            draft.Preview.Contains("140 kPa") && !guide.CanSubmit, "capture-review-before-append");
        Navigate("back");
        check(draft.Entering && draft.Preview == "", "capture-discard-preview");
        Open(() => Task.FromResult<string?>(good));
        Navigate("append");
        check(guide.Suggestion is { Source: "recording-capture" } && guide.CanUseSuggestion,
            "capture-after-append-uses-recording-context");
        string note = guide.Note;
        check(!draft.Active && guide.CanSubmit && note.Contains("map=140kPa") && draft.HasMessage &&
            guide.Current!.Result == null, "capture-no-implicit-result");
        Navigate("begin");
        Navigate("enter");
        Open(() => Task.FromResult<string?>(good));
        Navigate("append");
        check(guide.Note == note && !draft.Active, "capture-append-once");

        var accepted = guide.Suggestion;
        Navigate("begin");
        Navigate("enter");
        Open(() => Task.FromResult<string?>(good));
        guide.UseSuggestionCommand.Execute(null);
        check(!guide.CanUseSuggestion && guide.SuggestionLabel.Contains("Vorschau") && guide.SelectedAnswer == guide.Answers[0],
            "preview-cannot-overwrite-independent-user-choice");
        Navigate("cancel");
        check(guide.Suggestion == accepted && guide.Note == note && guide.CanSubmit,
            "cancelled-replacement-keeps-previous-accepted-evidence");
        guide.UseSuggestionCommand.Execute(null);
        guide.Note = "Independent text";
        check(guide.SelectedAnswer == null && !guide.CanSubmit && guide.Suggestion == guide.Plan.Suggestion,
            "removing-accepted-evidence-revokes-prefill");
        var pairGuide = new VisitCheckGuide(report, Number("rail"),
            _ => throw new Exception("Unexpected save"), (_, _) => throw new Exception("Unexpected navigation"));
        var pair = pairGuide.Capture!;
        pairGuide.Note = null!; // A cleared text binding can return null.
        pair.NavigateCommand.Execute("begin");
        pair.NavigateCommand.Execute("enter");
        pair.First = pair.Second = "0";
        pair.Context = "Test";
        pair.NavigateCommand.Execute("review");
        pair.NavigateCommand.Execute("append");
        check(pairGuide.Note?.Contains("0 bar") == true && !pair.Active, "capture-cleared-note-starts-fresh");
        pair.NavigateCommand.Execute("begin");
        pair.NavigateCommand.Execute("enter");
        pair.OpenRecordingAsync(Unexpected).GetAwaiter().GetResult();
        check(requests == 0 && !pair.Recording && pair.HasTarget && !pair.HasChannels &&
            pair.FirstLabel.EndsWith("(bar)") && pair.SecondLabel.EndsWith("(bar)"), "capture-independent-pair");
        pair.First = "500";
        pair.Second = "495";
        pair.Context = "Prüfstand";
        pair.NavigateCommand.Execute("review");
        var exact = new string('a', ManeuverCheckResult.MaxNoteLength - pair.Preview.Length - 3);
        pairGuide.Note = exact;
        pair.NavigateCommand.Execute("append");
        check(!pair.Active && pairGuide.Note.Length == ManeuverCheckResult.MaxNoteLength &&
            pairGuide.Note.StartsWith(exact + " · ") && !pairGuide.CanSubmit, "capture-exact-note-boundary");

        VisitMeasurementCapture Draft(string source, ManeuverCapturePlan task) =>
            new(task, report with { Source = source }, Number("map"), _ => false);
        var independent = plan with { Kind = ManeuverCaptureKind.Context, FirstLabel = "Vorher", SecondLabel = "Nachher" };
        var detached = Draft("simulation", independent);
        detached.NavigateCommand.Execute("begin");
        detached.NavigateCommand.Execute("cancel");
        check(!detached.Active && !detached.HasMessage, "capture-detached-draft-ignores-cancel-notification");
        var external = Draft(ExternalMeasurements.Source, independent);
        check(external.FirstLabel == "Vorher" && external.SecondLabel == "Nachher" &&
            external.RecordingHint.Contains("Kanalzuordnung"), "capture-external-hint-no-inferred-units");
        check(Draft("simulation", plan).RecordingHint.Contains("Beispieldaten") &&
            Draft(ElmLive.Source, plan).RecordingHint.Contains("Erweiterte Werte") &&
            Draft(ElmLive.Source, independent).RecordingHint.Contains("vorhandene") &&
            Draft("obd-mode01-experimental", plan).RecordingHint.Contains("freigegebene"), "capture-source-hints");
        foreach (var cause in new[] { "fuel-demand", "pressure-reference", "measurement" })
            check(!Draft(report.Source!, plan with { CauseId = cause }).HasTarget, $"capture-special-target-{cause}");
    }
}
