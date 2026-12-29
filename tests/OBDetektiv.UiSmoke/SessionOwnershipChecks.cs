using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;
using static VisitRestartSmoke;

internal static partial class OfflineWorkflows
{
    internal static void UnreadableHistory(string root, Action<bool, string, string> check)
    {
        var path = HistoryStore.DefaultPath;
        if (!AppPaths.IsOverridden || AppPaths.Root != root || Path.GetDirectoryName(path) != root)
            throw new InvalidOperationException("The startup check requires a fresh, private history folder.");
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            file.Write("synthetic invalid SQLite file"u8);
        try
        {
            var vm = new MainViewModel();
            Run(vm.HistoryRefreshCommand);
            check(vm.VisitStorageMessage.Contains("Fahrzeugprofile nicht verfügbar") &&
                vm.HistoryResult.StartsWith("Fehler") && vm.HistoryVehicle == null,
                "unreadable-database-cannot-yield-profiles", vm.HistoryResult);
            vm.HistoryVehicle = null;
            check(vm.VisitStorageMessage.Contains("Terminliste nicht verfügbar") && vm.SavedVisits.Count == 0 &&
                !vm.CanOpenSavedVisit, "unreadable-database-cannot-reuse-earlier-visits", vm.VisitStorageMessage);
            Run(vm.ShowVisitVersionsCommand);
            WaitUntil(() => !vm.VisitStorageBusy, "no saved visit");
            check(vm.VisitStorageMessage.Contains("Versionshistorie nicht verfügbar") && vm.VersionHistory == null &&
                File.ReadAllText(path) == "synthetic invalid SQLite file",
                "unavailable-history-is-not-replaced", vm.VisitStorageMessage);
            Run(vm.DossierLoadVehicleProfilesCommand);
            check(vm.DossierStatus.Contains("Fahrzeugprofile nicht geladen") && vm.HistoryVehicles.Count == 0,
                "corrupt-profile-list-has-no-fallback", vm.DossierStatus);
            Run(vm.DossierCruiseCommand);
            vm.ImportDossier(vm.ExportDossier() with { VehicleProfileId = Guid.NewGuid().ToString("N") });
            Run(vm.DossierLoadReferencesCommand);
            check(vm.DossierReferenceStatus.Contains("nicht geladen") && vm.DossierReferenceChoices.Count == 0 &&
                !vm.DossierCanAttachReference, "corrupt-reference-list-cannot-attach", vm.DossierReferenceStatus);

            string folder = Path.Combine(root, "visit-recovery");
            if (Directory.Exists(folder)) throw new IOException("Fresh recovery folder expected.");
            Directory.CreateDirectory(folder);
            string marker = Path.Combine(folder, $"{Guid.NewGuid():N}.run");
            File.WriteAllBytes(marker, [.. Guid.NewGuid().ToByteArray(), .. Guid.Empty.ToByteArray()]);
            try
            {
                vm.StartVisitRecovery();
                vm.StartVisitRecovery();
                check(!vm.HasInterruptedVisit && vm.ShowVisitRecovery && vm.VisitRecoveryError.Contains("nicht verfügbar") &&
                    File.Exists(marker), "recovery-read-failure-retains-marker", vm.VisitRecoveryError);
                Run(vm.DismissVisitRecoveryCommand);
                check(!vm.ShowVisitRecovery && File.Exists(marker),
                    "dismissing-read-error-does-not-discard-evidence", vm.VisitRecoveryError);
            }
            finally
            {
                vm.EndVisitRecovery();
                File.Delete(marker);
                Directory.Delete(folder);
            }
        }
        finally { File.Delete(path); }
        // A file in place of the marker folder must not undo the committed visit.
        var blocked = Path.Combine(root, "visit-recovery");
        using (File.Open(blocked, FileMode.CreateNew, FileAccess.Write)) { }
        var editor = new MainViewModel();
        try
        {
            editor.StartVisitRecovery();
            editor.VisitNotes = "Saved even without a recovery marker";
            Run(editor.SaveVisitCommand);
            WaitUntil(() => !editor.HasPendingVisitChanges && !editor.VisitStorageBusy, "save without recovery folder");
            check(editor.ActiveVisit.Persisted is { } saved && editor.VisitRecoveryError.Contains("nicht verfügbar") &&
                new HistoryStore(path).LoadVisit(saved.Id, null).Snapshot.Notes == editor.VisitNotes,
                "blocked-marker-folder-preserves-committed-visit", editor.VisitRecoveryError);
        }
        finally
        {
            editor.EndVisitRecovery();
            File.Delete(blocked);
            File.Delete(path);
        }
    }

    private static void ManualProfileResults(VisitRecurrencesViewModel view, HistoryStore store, VisitIndex index,
        Action<bool, string, string> check)
    {
        void Submit(string? action)
        {
            view.RecordCheckCommand.Execute(action);
            WaitUntil(() => !view.SavingCheck, "manual profile check " + action);
        }

        var id = view.SelectedCause!.Cause.Id;
        var measured = view.SelectedCause.Cause.MeasurementSupport;
        check(!view.CanResetCheck && view.SelectedCause.Outcome == "" && view.SelectedCause.ResultInfo.Contains("Noch kein"),
            "manual-profile-initial", view.SelectedCause.ResultInfo);
        foreach (var invalid in new string?[] { null, "clear", "confirmed" })
        {
            Submit(invalid);
            check(!view.CanResetCheck && view.CheckMessage.Contains("gültiges Ergebnis"),
                "manual-profile-invalid-" + (invalid ?? "null"), view.CheckMessage);
        }
        foreach (var note in new[] { "one\ntwo", new string('a', 401) })
        {
            view.CheckNote = note;
            Submit("supports");
            check(!view.CanResetCheck && view.CheckNote == note && view.CheckMessage.Contains("Nicht gespeichert"),
                "manual-invalid-note-" + note.Length, view.CheckMessage);
        }

        // Trigger a second action as soon as the first enters the saving state, independent of scheduler speed.
        int submissions = 0;
        void Repeat(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(view.SavingCheck) && view.SavingCheck && ++submissions == 1)
            {
                view.IsGuided = true;
                check(!view.IsGuided, "manual-save-cannot-switch-to-a-guided-session", view.CheckMessage);
                view.RecordCheckCommand.Execute("contradicts");
            }
        }
        view.PropertyChanged += Repeat;
        view.CheckNote = "  Vergleich Öl · Δ  ";
        try { Submit("supports"); }
        finally { view.PropertyChanged -= Repeat; }
        check(submissions == 1 && view.CanResetCheck && view.SelectedCause?.Outcome == "Stützt" &&
            view.SelectedCause.Cause.Id == id && view.CheckNote == "Vergleich Öl · Δ" &&
            view.SelectedCause.ResultInfo.Contains("Manuell · ungeprüft") &&
            view.SelectedCause.ResultInfo.Contains("Messwerte allein") && view.CheckMessage.Contains("vorher Rang"),
            "manual-repeated-command-cannot-replace-first", view.CheckMessage);

        var stale = new VisitRecurrencesViewModel(store, index) { AcrossProfile = true };
        WaitUntil(() => stale.HasFindings, "independent profile comparison");
        stale.SelectedCause = stale.Causes.Single(c => c.Cause.Id == id);
        check(stale.CanResetCheck && stale.CheckNote == view.CheckNote && stale.SelectedCause?.Outcome == "Stützt",
            "manual-result-reopened", stale.CheckMessage);
        view.CheckNote = "Noch unklar";
        Submit("inconclusive");
        check(view.SelectedCause?.Outcome == "Unklar" && view.SelectedCause.Cause.Support == measured &&
            view.SelectedCause.Cause.Result?.Source == "manual-unverified" && view.CanResetCheck,
            "inconclusive-still-recorded-with-original-weight", view.CheckMessage);
        stale.RecordCheckCommand.Execute("clear");
        WaitUntil(() => !stale.SavingCheck, "stale manual reset");
        var saved = store.ReviewVisitManeuvers(index.Id, index.ProfileId, true);
        check(stale.CheckMessage.Contains("Nicht gespeichert") && stale.CanResetCheck &&
            saved.Findings.Single().Hypotheses.Single(h => h.Id == id).Result?.Note == "Noch unklar",
            "manual-stale-reset-does-not-remove-newer-result", stale.CheckMessage);
        Submit("contradicts");
        check(view.SelectedCause?.Outcome == "Dagegen" && view.SelectedCause.Cause.Support == CauseSupport.Weakened &&
            view.SelectedCause.Cause.MeasurementSupport == measured, "manual-counterevidence-keeps-measurement", view.CheckMessage);
        Submit("clear");
        check(view.SelectedCause?.Cause.Support == measured && view.CheckNote == "" && !view.CanResetCheck &&
            view.CheckMessage.Contains("Zurückgesetzt") && store.LoadVisit(index.Id, index.ProfileId).Index == index,
            "manual-clear-keeps-visit", view.CheckMessage);

        // A queued scope change can be delivered while persistence completes on a background thread.
        void LeaveProfile(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (sender is VisitRecurrencesViewModel target && e.PropertyName == nameof(view.CheckMessage) &&
                target.CheckMessage.Contains("wird gespeichert"))
                target.AcrossProfile = false;
        }
        view.PropertyChanged += LeaveProfile;
        view.CheckNote = "Profilnotiz";
        try { Submit("supports"); }
        finally { view.PropertyChanged -= LeaveProfile; }
        check(view.AcrossProfile && view.SelectedCause?.Cause.Id == id && view.CheckMessage.Contains("gespeichert") &&
            view.CheckNote == "Profilnotiz" && view.CanResetCheck, "manual-save-blocks-scope-change", view.CheckMessage);
        view.AcrossProfile = false;
        check(!view.AcrossProfile && !view.HasFindings && view.SelectedCause == null &&
            view.CheckNote == "" && view.CheckMessage == "" && !view.CanResetCheck,
            "manual-leave-profile-clears-check", view.Status + " " + view.CheckMessage);
        view.AcrossProfile = true;
        WaitUntil(() => view.HasFindings, "return to profile");
        view.SelectedCause = view.Causes.Single(c => c.Cause.Id == id);
        check(view.CheckNote == "Profilnotiz" && view.CanResetCheck, "manual-save-remains-with-original-profile", view.CheckNote);
        stale.PropertyChanged += LeaveProfile;
        try
        {
            stale.RecordCheckCommand.Execute("clear");
            WaitUntil(() => !stale.SavingCheck, "scope change on stale save");
        }
        finally { stale.PropertyChanged -= LeaveProfile; }
        saved = store.ReviewVisitManeuvers(index.Id, index.ProfileId, true);
        check(stale.AcrossProfile && stale.CheckMessage.Contains("Nicht gespeichert") && stale.CanResetCheck,
            "manual-stale-conflict-keeps-current-scope", stale.CheckMessage);
        stale.AcrossProfile = false;
        check(stale.CheckMessage == "" && stale.CheckNote == "" && !stale.HasFindings &&
            saved.Findings.Single().Hypotheses.Single(h => h.Id == id).Result?.Note == "Profilnotiz",
            "manual-stale-error-stays-with-original-profile", stale.CheckMessage);
        // A guide must never accept a result on behalf of another or already replaced step.
        view.IsGuided = true;
        var guide = view.Guide!;
        guide.SubmitCommand.Execute(null);
        view.RecordCheckCommand.Execute("clear");
        check(!guide.CanSubmit && !view.SavingCheck && view.CheckNote == "Profilnotiz" &&
            view.GuideLabel == "Zur Ursachenliste", "guide-needs-an-answer-and-blocks-list-edits", view.CheckMessage);
        guide.SelectedAnswer = guide.Answers.First();
        guide.SelectedAnswer = guide.Answers.First();
        check(guide.CanSubmit, "guide-answer-enables-submit", guide.Progress);
        guide.SelectedAnswer = null;
        view.IsGuided = false;
        guide.SelectedAnswer = guide.Answers.First();
        guide.SubmitCommand.Execute(null);
        check(!view.SavingCheck && view.GuideLabel == "Prüfplan fortsetzen", "inactive-guide-cannot-submit", view.CheckMessage);

        // Leave the supported result in place and follow only open alternatives.
        int remaining = view.Causes.Count - 1;
        while (remaining > 0)
        {
            check(view.CanSelectRecommendation && view.Causes.Count(c => c.IsRecommended) == 1,
                "one-other-open-recommendation-" + remaining, view.Status);
            view.SelectRecommendationCommand.Execute(null);
            check(view.SelectedCause is { IsRecommended: true, Cause.Result: null } &&
                view.SelectedCause.Cause.Id == view.Recommendation?.CauseId && !view.CanSelectRecommendation &&
                view.CheckNote == "" && !view.CanResetCheck, "recommended-cause-has-no-borrowed-note-" + remaining, view.CheckNote);
            Submit("inconclusive");
            remaining--;
            check(view.Causes.Count(c => c.Cause.Result == null) == remaining,
                "recommendation-records-one-outcome-" + remaining, view.CheckMessage);
        }
        view.IsGuided = true;
        guide.SubmitCommand.Execute(null);
        var finished = view.Guide!;
        finished.SelectedAnswer = finished.Answers.First();
        finished.SubmitCommand.Execute(null);
        check(!view.SavingCheck && !finished.CanSubmit && !finished.HasStep && !finished.HasPreview &&
            finished.HasResults && finished.Heading.Contains("Alle Ergebnisse"), "closed-guide-ignores-late-input", view.CheckMessage);
        view.IsGuided = false;
        check(view.GuideLabel == "Prüfplan ansehen", "completed-plan-can-be-reviewed", view.GuideLabel);
        var previous = view.SelectedCause;
        view.SelectRecommendationCommand.Execute(null);
        check(view.Recommendation is { CauseId: null, Step.Length: > 0 } && !view.CanSelectRecommendation &&
            view.SelectedCause == previous && view.Causes.All(c => !c.IsRecommended),
            "no-remaining-cause-needs-independent-evidence", view.Status);
        Submit("clear");
        check(view.SelectedCause?.IsRecommended == true && view.Recommendation?.CauseId == previous?.Cause.Id &&
            !view.CanSelectRecommendation, "reset-reopens-only-that-alternative", view.Status);
        view.AcrossProfile = false;
        Submit("clear");
        check(!view.SavingCheck && view.CheckMessage == "" && view.CheckNote == "" && !view.CanResetCheck,
            "manual-empty-view-has-no-leftover-note-or-status", view.CheckMessage);
        view.SelectRecommendationCommand.Execute(null);
        view.IsGuided = true;
        check(!view.IsGuided && !view.CanSelectRecommendation && view.Recommendation == null && view.SelectedCause == null,
            "empty-comparison-has-no-recommendation", view.Status);
    }

    private static void RecurrenceScope(string dir, Action<bool, string, string> check)
    {
        var store = new HistoryStore(Path.Combine(dir, "recurrence.db"));
        string profile = store.AddVehicle("Repeated", "synthetic", "unknown", 2010, "unknown").Id;
        var start = DateTimeOffset.UnixEpoch;
        var sample = Telemetry.MakeDemo(1) with { Source = ElmLive.SimulationSource };
        VisitSnapshot Visit(int minute, double pressure, double load = 40)
        {
            double? Value(Measurement m) => m.Id switch
            {
                "speed" => 80, "rpm" => 2000, "load" => load, "coolant" => 88, "map" => pressure, _ => m.Value
            };
            var values = sample.Frames[0].Values.Select(m => m with { Value = Value(m), Quality = "ok" }).ToArray();
            var frames = Enumerable.Range(0, 9).Select(i =>
                new TelemetryFrame(start.AddMinutes(minute).AddSeconds(i), values)).ToArray();
            return new(Guid.NewGuid(), profile, start.AddMinutes(minute), VisitOrigin.Import, "Demo", "", "", "", "",
                null, "", new(Guid.NewGuid(), sample with { Frames = frames }), null, null, null);
        }
        var first = Visit(0, 150);
        var index = store.SaveVisit(first, 0);
        var view = new VisitRecurrencesViewModel(store, index);
        check(view.Available && view.CanUseProfile && !view.HasFindings && view.Status.Contains("drei Speicherstände"),
            "short-visit-can-compare-profile", view.Status);
        // Close synchronously on the loading notification, before the background read can complete.
        var closing = new VisitRecurrencesViewModel(store, index);
        bool closedWhileLoading = false;
        closing.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(closing.Status) && closing.Status.Contains("werden geprüft"))
            {
                closedWhileLoading = true;
                closing.Close();
            }
        };
        closing.AcrossProfile = true;
        view.AcrossProfile = true;
        WaitUntil(() => view.Status.Contains("Erforderlich"), "profile needs more recordings");
        check(closedWhileLoading && closing.Status.Contains("werden geprüft") && !closing.HasFindings,
            "closing-a-comparison-cancels-the-pending-read", closing.Status);
        check(view.Status.Contains("Messreihen 1") && view.Selected == null, "one-recording-no-pattern", view.Status);
        view.AcrossProfile = false;

        store.SaveVisit(Visit(1, 120, 49), 0);
        store.SaveVisit(Visit(2, 120, 49), 0);
        view.AcrossProfile = true;
        view.AcrossProfile = false;
        view.AcrossProfile = true;
        WaitUntil(() => view.HasFindings, "superseded profile refresh");
        var selected = view.Selected!;
        check(VisitRecurrencesViewModel.ActiveSelection(selected, null) == null &&
            VisitRecurrencesViewModel.ActiveSelection(null, null) == null,
            "a-choice-without-a-current-report-cannot-be-used", view.Status);
        view.Selected = null;
        view.Selected = selected;
        view.Selected = new RecurrenceChoice("unrelated", selected.Finding);
        check(view.Selected == selected && selected.Finding.MetricId == "map" && !selected.Finding.Higher &&
            view.Evidence.Contains("Termin ") && view.Evidence.Contains("abweichende Bedingungen"),
            "recurrence-foreign-selection-ignored", view.Evidence);
        var cause = view.Causes.First();
        check(view.SelectedCause == cause && view.Causes.Select(c => c.Cause).SequenceEqual(selected.Finding.Hypotheses) &&
            cause.Rank.Contains("Rang 1") && view.Counterevidence == selected.Finding.Counterevidence,
            "ranked-causes-belong-to-selected-evidence", cause.Rank);
        var alternative = view.Causes.Last();
        view.SelectedCause = alternative;
        view.SelectedCause = alternative;
        view.SelectedCause = null;
        view.SelectedCause = new HypothesisChoice(cause.Cause);
        check(view.SelectedCause == alternative && view.Evidence.Contains("Termin "),
            "unknown-selection-keeps-current-hypothesis", view.Evidence);
        foreach (var (support, label) in new[]
        {
            (CauseSupport.Corroborated, "Zusätzlich gestützt"), (CauseSupport.Compatible, "Vereinbar"),
            (CauseSupport.Open, "Offen"), (CauseSupport.Weakened, "Abgeschwächt")
        })
            check(new HypothesisChoice(cause.Cause with { Support = support, Rank = 2 }).Rank == "Rang 2 · " + label,
                "support-is-not-a-probability-" + support, label);
        try
        {
            _ = new HypothesisChoice(cause.Cause with { Support = (CauseSupport)int.MaxValue }).Rank;
            check(false, "unknown-support-must-not-be-ranked", "");
        }
        catch (ArgumentOutOfRangeException) { check(true, "unknown-support-must-not-be-ranked", ""); }
        view.AcrossProfile = true;
        check(view.HasFindings && view.SelectedCause == alternative, "same-scope-keeps-selection", view.Status);
        ManualProfileResults(view, store, index, check);

        // Three independent readings with the same result and three overlapping copies have different meanings.
        var uniform = store.AddVehicle("Uniform", "synthetic", "unknown", 2010, "unknown").Id;
        VisitIndex head = store.SaveVisit(Visit(3, 150) with { ProfileId = uniform }, 0);
        foreach (int minute in new[] { 4, 5 })
            head = store.SaveVisit(Visit(minute, 150) with { ProfileId = uniform }, 0);
        var quiet = new VisitRecurrencesViewModel(store, head) { AcrossProfile = true };
        WaitUntil(() => quiet.Status.Contains("Messreihen 3"), "three independent visits with stable measurements");
        check(quiet.Status.Contains("Keine gleichgerichtete") && quiet.Causes.Count == 0 &&
            quiet.Selected == null && !quiet.Status.Contains("Erforderlich"),
            "enough-comparisons-but-no-recurring-deviation", quiet.Status);
        check(!view.HasFindings && view.Selected == null && view.Evidence == "" && !view.Heading.Contains(" · ") &&
            view.SelectedCause == null && view.Causes.Count == 0 && view.Counterevidence == "",
            "return-to-visit-clears-profile-evidence", view.Status);

        var anonymous = first with { Id = Guid.NewGuid(), ProfileId = null, Origin = VisitOrigin.Example };
        var firstAnon = store.SaveVisit(anonymous, 0);
        var unavailable = new VisitRecurrencesViewModel(store, firstAnon) { AcrossProfile = true };
        check(!unavailable.Available && !unavailable.AcrossProfile && !unavailable.CanUseProfile,
            "no-aggregation-for-unassigned-visits", unavailable.Status);
        store.SaveVisit(anonymous with { Notes = "Only notes" }, 1);
        var third = store.SaveVisit(anonymous with { Notes = "More notes" }, 2);
        var repeated = new VisitRecurrencesViewModel(store, third);
        WaitUntil(() => repeated.Status.Contains("Ausgelassen"), "duplicate recording times");
        check(repeated.Status.Contains("Zeiten 2") && !repeated.HasFindings,
            "notes-only-revisions-are-not-repeated-evidence", repeated.Status);
        var missing = new VisitRecurrencesViewModel(store, third with { Id = Guid.NewGuid() });
        WaitUntil(() => missing.Status.Contains("nicht verfügbar"), "unavailable history");
        check(!missing.HasFindings && missing.Evidence == "", "missing-visit-has-no-evidence", missing.Status);
    }

    private static void SessionOwnership(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        RecurrenceScope(dir, check);
        var profile = new VehicleProfile(Guid.NewGuid().ToString("N"), new string('A', VisitReport.MaxVehicle),
            "synthetic", "unknown", 2010, "unknown", DateTimeOffset.UtcNow);
        var sessions = new VisitWorkspace();
        var original = sessions.Current;
        sessions.Open(profile);
        check(sessions.Current.Vehicle == profile.Label, "profile-caption-respects-report-limit", "");
        void Refuse(VehicleProfile? owner, VisitSession other, string name)
        {
            var current = sessions.Current;
            try { sessions.Open(owner, other); check(false, name, "accepted"); }
            catch (InvalidOperationException)
            {
                check(sessions.Current == current && sessions.Choices.SequenceEqual([current]), name, "");
            }
        }
        Refuse(profile, original, "cannot-move-anonymous-session-to-profile");
        Refuse(profile, new VisitSession(profile), "foreign-session-with-same-profile-rejected");
        sessions.Open(null, original);
        original.Origin = VisitOrigin.Example;
        original.Vehicle = "Offline test";
        original.Recording = Telemetry.MakeDemo(3);
        original.Battery = VisitBattery.From(ElmBatteryLab.Run("good").Result);
        original.Data = ElmDataLab.Run("diesel").Result.Data;
        original.RecordFaults(ElmFaultLab.Run("multi").Result);
        var store = new HistoryStore(Path.Combine(dir, "stored.db"));
        var first = store.SaveVisit(original.Snapshot(), 0);
        original.MarkStored(first, original.Edits);
        var firstState = store.LoadVisit(first.Id, null);
        original.Recording = null;
        original.Battery = null;
        original.Data = null;
        original.MarkEdited();
        check(original.Snapshot() is { Recording: null, Data: null, Battery: null, Faults: not null } &&
            firstState.Snapshot is { Recording: not null, Data: not null, Battery: not null },
            "clear-current-measurements-preserves-saved-evidence", "");
        var second = store.SaveVisit(original.Snapshot() with { Notes = "newer" }, first.Revision);
        var latest = store.LoadVisit(second.Id, null);
        check(sessions.Resume(latest) == original && original.IsDirty && original.Notes == "",
            "newer-version-cannot-overwrite-active-edit", "");
        var other = new VisitWorkspace();
        var prior = other.Resume(firstState);
        check(other.Resume(firstState) == prior, "same-version-reuses-session", "");
        var refreshed = other.Resume(latest);
        check(refreshed != prior && refreshed.Notes == "newer" && other.Resume(firstState) == refreshed,
            "clean-session-refreshes-forward-only", "");

        var third = store.SaveVisit(latest.Snapshot with { Notes = "newest" }, second.Revision);
        var view = new VisitVersionsViewModel(store, third, store.VisitVersions(first.Id, null)) { Selected = first };
        WaitUntil(() => view.CanRestore || view.Preview.Contains("nicht verfügbar"), "full evidence preview");
        view.Later = second;
        check(view.Later == second && view.Notes == "Keine Notizen" &&
            new[] { "Offline test", "Fehlerspeicher", "3 Messrahmen", "Fahrzeugdaten", "Starttest" }.All(view.Preview.Contains),
            "selecting-later-version-leaves-earlier-preview", view.Preview);
    }

    private static void RecoveryReadFailure(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        var markers = Directory.CreateDirectory(Path.Combine(dir, "markers"));
        var history = new HistoryStore(Path.Combine(dir, "recovery.db"));
        var visit = history.SaveVisit(new VisitSession(profile: null) { Notes = "test" }.Snapshot(), 0);
        var path = Path.Combine(markers.FullName, Guid.NewGuid().ToString("N") + ".run");
        File.WriteAllBytes(path, [.. visit.Id.ToByteArray(), .. Guid.Empty.ToByteArray()]);
        var interrupted = new HistoryStore(Path.Combine(dir, "unreadable.db"));
        File.WriteAllText(interrupted.DatabasePath, "not a database");
        using var recovery = new VisitRecovery(markers.FullName);
        try { recovery.FindInterrupted(interrupted); check(false, "corrupt-storage-offer", ""); }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            check(File.Exists(path) && recovery.FindInterrupted(history)?.Id == visit.Id,
                "failed-lookup-retains-and-unlocks-recovery-marker", "");
        }
        recovery.Dismiss();
        check(!File.Exists(path), "dismiss-recovered-offer", "");
        recovery.Track(visit);
        var original = markers.GetFiles("*.run").Single().Name;
        try { recovery.Track(visit with { Id = Guid.NewGuid(), ProfileId = "broken" }); check(false, "bad-profile", ""); }
        catch (FormatException)
        {
            check(markers.GetFiles("*.run").Single().Name == original,
                "incomplete-marker-does-not-displace-open-visit", "");
        }
        recovery.Dispose();
        check(!markers.GetFiles().Any(), "closed-session-removes-marker", "");
    }

    private static void PendingCapture(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        vm.ReferenceConditionsText = "dry";
        vm.ReferenceReasonText = "test";
        vm.ReferenceConditionsText = null!;
        vm.ReferenceReasonText = null!;
        check(vm.ReferenceConditionsText == "" && vm.ReferenceReasonText == "", "cleared-reference-fields", "");
        vm.LiveStartCommand.Execute(null);
        try
        {
            // Freeze the sampling timer without ending the recording. A real tick during
            // a slow SQLite read would invalidate the version list before the restore.
            Dispatch(async () => await vm.FlushVisitsForCloseAsync());
            var firstRevision = vm.ActiveVisit.Persisted?.Revision;
            check(firstRevision != null && !vm.ActiveVisit.IsDirty, "pending-capture-saved", vm.VisitStorageMessage);
            vm.VisitNotes = "second";
            Run(vm.SaveVisitCommand);
            WaitUntil(() => !vm.VisitStorageBusy, "save pending capture");
            Run(vm.ShowVisitVersionsCommand);
            WaitUntil(() => !vm.VisitStorageBusy && vm.VersionHistory?.CanRestore == true, "versions during demo");
            var revision = vm.ActiveVisit.Persisted?.Revision;
            check(vm.VersionHistory?.CanRestore == true && revision > firstRevision,
                "pending-capture-has-earlier-version", vm.VisitStorageMessage);
            Run(vm.RestoreVisitVersionCommand);
            WaitUntil(() => !vm.VisitStorageBusy, "refused restore while recording");
            check(vm.VisitStorageMessage.Contains("Demo-Aufzeichnung anhalten") &&
                vm.ActiveVisit.Persisted?.Revision == revision && vm.VisitNotes == "second",
                "cannot-restore-while-demo-running", vm.VisitStorageMessage);
        }
        finally { Run(vm.LiveStopCommand); }
    }

    private static void CompletedDossier(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        try { vm.DossierHtml(); check(false, "no-dossier-export", "accepted"); }
        catch (InvalidOperationException ex) { check(ex.Message.Contains("Akte"), "no-dossier-export", ex.Message); }
        Run(vm.GuidedStartCommand);
        Run(vm.GuidedMergeCommand);
        check(!vm.DigitalEditable && !vm.DossierReady, "no-guided-merge-before-case", vm.DigitalStatus);
        Run(vm.DossierCruiseCommand);
        var unbound = vm.ExportDossier();
        var linked = unbound with { VehicleProfileId = Guid.NewGuid().ToString("N") };
        vm.ImportDossier(linked);
        check(vm.DossierVehicleProfileText.Contains("Lokales Fahrzeugprofil") && !vm.HasNextReview,
            "foreign-case-without-local-profile", vm.DossierVehicleProfileText);
        vm.ImportDossier(unbound);
        Run(vm.GuidedStartCommand);
        Run(vm.DossierDigitalCommand);
        check(vm.DossierStatus.Contains("zuerst beenden") && vm.ExportDossier() == unbound,
            "cannot-merge-running-acquisition", vm.DossierStatus);
        Run(vm.DigitalStopCommand);
        vm.ImportDossier(DiagnosticDossier.Demo());
        Run(vm.GuidedMergeCommand);
        check(!vm.GuidedCanMerge && vm.ExportDossier().Source == "simulation",
            "guided-run-cannot-cross-case", vm.DossierStatus);
        var steps = vm.DossierSteps.Select(s => s.Id).ToArray();
        foreach (var id in steps)
        {
            vm.DossierSelected = vm.DossierSteps.Single(s => s.Id == id);
            vm.DossierDisposition = "deferred";
            vm.DossierNoteText = "Awaiting independent evidence";
            Run(vm.DossierAnnotateCommand);
        }
        check(steps.Length > 0 && vm.DossierNext == "–" && vm.InvestigationPending.Count == 0 &&
            vm.DossierDisposition == "deferred" && vm.DossierNoteText == "Awaiting independent evidence" &&
            vm.NextReviewText.Contains("Kein offener Schritt"), "deferred-steps-are-not-repair-evidence", vm.DossierStatus);
        var input = DiagnosticDossier.NewTelemetry("coolant", Telemetry.MakeDemo(5), "unknown");
        vm.ImportDossier(input);
        vm.CompareDossier(input);
        check(!vm.DossierRecheckAvailable && vm.GuidedChoices.Count == 0 && !vm.GuidedCanStart,
            "telemetry-case-cannot-reuse-cruise-recheck", vm.DossierStatus);
    }
}
