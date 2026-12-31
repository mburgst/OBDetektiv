using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;
using OBDetektiv.J2534;

// Run each stage in its own process. All stages share one private test folder.
internal static class VisitRestartSmoke
{
    internal static int Run(string stage, string folder)
    {
        string root = Path.GetFullPath(folder);
        string marker = Path.Combine(root, "visit-smoke.id");
        if (stage is "create" or "settings" or "cruise")
        {
            if (Directory.Exists(root)) throw new IOException("Fresh test directory required.");
            Directory.CreateDirectory(root);
        }
        else if (stage is not ("resume" or "verify" or "interrupt" or "recover" or "cruise-restart" or
            "interrupt-profile" or "restore-profile" or "interrupt-skip" or "skip" or "versions" or "version-restart" or "settings-restart") || !File.Exists(marker))
            throw new InvalidDataException("Missing offline visit fixture.");

        Environment.SetEnvironmentVariable(AppPaths.DataRootVariable, root);
        using var session = HeadlessUnitTestSession.StartNew(typeof(SmokeApp));
        return session.Dispatch(() =>
        {
            var sink = new BindingErrorSink();
            Logger.Sink = sink;
            Check(AppPaths.Root == root, "private data root");
            var window = new MainWindow { Width = 1366, Height = 900 };
            window.Show();
            var vm = (MainViewModel)window.DataContext!;
            Dispatcher.UIThread.RunJobs();
            bool offer = stage is "recover" or "restore-profile" or "skip";
            Check(vm.ShowVisitRecovery == offer && vm.HasInterruptedVisit == offer, "unexpected recovery state on " + stage);
            Check(vm.HistoryVehicle == null && vm.VisitNotes == "" && vm.ActiveVisit.Persisted == null, "startup never loads evidence");
            if (offer)
            {
                var buttons = window.GetLogicalDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToArray();
                Check(buttons.Any(b => b.Command == vm.RestoreVisitCommand && b.IsEffectivelyEnabled) &&
                    buttons.Any(b => b.Command == vm.DismissVisitRecoveryCommand && b.IsEffectivelyEnabled), "start page offers both choices");
            }
            else vm.Page = 5;
            switch (stage)
            {
                case "create": Create(vm, marker); break;
                case "cruise" or "cruise-restart": Cruise(window, vm, marker, stage == "cruise-restart"); break;
                case "settings" or "settings-restart": ProfileSettings(window, vm, marker, stage == "settings-restart"); break;
                case "versions": Versions(window, vm); break;
                case "version-restart":
                    VerifyVersions(vm);
                    CheckSeriesPages(window, vm);
                    MeasurementCaptureChecks.Create(root);
                    MeasurementCaptureChecks.ControlVisit(root);
                    break;
                case "interrupt": Interrupt(vm); break;
                case "recover": Recover(window, vm); break;
                case "interrupt-profile":
                case "interrupt-skip": InterruptProfile(vm, Guid.Parse(File.ReadAllText(marker))); break;
                case "restore-profile":
                case "skip": RecoverProfile(vm, Guid.Parse(File.ReadAllText(marker)), stage == "skip"); break;
                default: Resume(vm, Guid.Parse(File.ReadAllText(marker)), stage == "verify"); break;
            }
            CloseAndWait(window);
            Check(!vm.HasPendingVisitChanges, "close waits for all profiles");
            Check(sink.Errors.Count == 0, "bindings " + string.Join(", ", sink.Errors));
            Console.WriteLine("PASS visit restart " + stage);
            return 0;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static void Cruise(MainWindow window, MainViewModel vm, string marker, bool restart)
    {
        var db = new HistoryStore(HistoryStore.DefaultPath);
        var history = vm.StandHistory;
        if (!restart)
        {
            var one = db.AddVehicle("Q5", "Test", "unknown", 2010, "unknown");
            var two = db.AddVehicle("Q5", "Test", "unknown", 2010, "unknown");
            File.WriteAllText(marker, one.Id);
            vm.HistoryRefreshCommand.Execute(null);
            void Begin(string profile, string name, string failure = "Ausfall", int? daysAgo = null)
            {
                vm.HistoryVehicle = vm.HistoryVehicles.Single(p => p.Id == profile);
                var start = daysAgo == null ? (DateTimeOffset?)null : DateTimeOffset.UtcNow.AddDays(-daysAgo.Value);
                string? Stamp(int minutes) => start?.AddMinutes(minutes)
                    .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
                var a = StandSessions.Create(profile, name, Stamp(0), "on", "working", "none", "", null, null);
                var b = a with { CycleId = failure, IgnitionUtc = Stamp(5), ReportedCruise = "failed" };
                var opening = history.ShowForProfile(StandSeries.Review([b, a]), profile);
                WaitUntil(() => opening.IsCompleted && history.HasGuide, "profile comparison loaded");
            }
            Begin(one.Id, "Alt");
            history.Answer("no");
            Begin(one.Id, "Neu");
            history.Answer("yes");
            history.Answer("unknown");
            history.Undo();
            Check(history.SavedGuides.Count == 2 && history.Result?.Guide?.Next?.Id == "repeat-inhibit",
                "second comparison and undo committed");
            history.Example();
            history.Answer("yes");
            Check(db.CruiseGuides(one.Id).Count == 2, "simulation never changes saved guides");
            Begin(two.Id, "Neu");
            foreach (var _ in Enumerable.Range(0, 4)) history.Answer("unknown");
            Check(history.HasGuide && !history.CanAnswer && history.SavedGuides.Count == 1, "other profile completed");
            var repeated = db.AddVehicle("Verlauf", "Q5", "unknown", 2010, "unknown");
            vm.HistoryRefreshCommand.Execute(null);
            foreach (int i in new[] { 1, 2 })
            {
                Begin(repeated.Id, $"An {i}", $"Ausfall {i}", daysAgo: 3 - i);
                history.Answer("unknown");
                history.Answer("yes");
                history.Answer("yes");
            }
            Begin(repeated.Id, "An 3", "Ausfall 3");
            Check(history.Result?.Guide?.Next?.Id == "brake" && history.HistorySummary.Contains("Wiederkehrender Hinweis") &&
                history.Ranking.Contains("An 1 / Ausfall 1"), "previous pairs reprioritize a new comparison");
            Check(history.HistorySummary.Contains("unter 30 Tage") && history.Ranking.Contains("mit Gegenprobe"),
                "recency and corroboration explained on the desktop");
            history.Answer("yes");
            return;
        }

        Check(!history.HasResult && !history.HasSavedGuides, "do not load any vehicle evidence on startup");
        string id = File.ReadAllText(marker);
        var owner = vm.HistoryVehicles.Single(p => p.Id == id);
        var other = vm.HistoryVehicles.Single(p => p.Id != id && p.Label == "Q5");
        vm.HistoryVehicle = owner;
        Check(!history.HasResult && history.SavedGuides.Count == 2, "profile loads metadata before opening cruise");
        vm.Page = 2;
        WaitUntil(() => history.HasGuide, "latest guide resumed");
        Check(history.Selection.Contains("Neu") && history.Result?.Guide?.Next?.Id == "repeat-inhibit" &&
            history.Result.Guide.Answers.Length == 1 && history.Journal.Contains("Ja"), "restore autosaved undo, question and journal");
        var older = history.SavedGuides.Single(g => g.Title.StartsWith("Alt"));
        var pending = history.ResumeAsync(older);
        vm.HistoryVehicle = other;
        WaitUntil(() => pending.IsCompleted && history.HasGuide, "profile change wins over pending restore");
        Check(history.Result?.VehicleProfileId == other.Id && !history.CanAnswer && history.CanUndo &&
            history.Result.Guide?.Answers.Length == 4, "completed profile stays completed");
        history.Undo();
        Check(history.Result?.Guide?.Next?.Id == "transfer" && db.LoadCruiseGuide(other.Id, history.SavedGuides[0].Basis).Info.Revision == 5,
            "undo after restart immediately persisted");
        vm.HistoryVehicle = owner;
        WaitUntil(() => history.HasGuide, "return to first profile");
        var list = window.GetVisualDescendants().OfType<Expander>()
            .Single(e => e.Header as string == "Gespeicherte Tempomatprüfungen");
        list.IsExpanded = true;
        Button? OlderButton() => list.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => Equals(b.Tag, older));
        WaitUntil(() =>
        {
            window.UpdateLayout();
            return OlderButton() != null;
        }, "saved comparison button bound");
        OlderButton()!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitUntil(() => history.HasGuide && history.Selection.Contains("Alt"), "older comparison opened from the saved list");
        Check(history.Selection.Contains("Alt") && history.Result?.Guide?.Next?.Id == "brake", "independent older comparison");
        db.SaveCruiseGuide(id, older.Basis, older.Title, "", older.Revision, null);
        history.Answer("yes");
        Check(history.Status.Contains("nicht gespeichert") && history.Result?.Guide?.Next?.Id == "brake",
            "stale window reports conflict without advancing");
        vm.HistoryVehicle = null;
        Check(!history.HasResult && !history.HasSavedGuides && !history.CanUndo, "unassigning clears guide and list");
        vm.HistoryVehicle = vm.HistoryVehicles.Single(p => p.Label == "Verlauf");
        WaitUntil(() => history.HasGuide, "recurring comparison resumed");
        Check(history.Result is { History.Compared: 2, Guide.Next.Id: "repeat-brake" } &&
            history.HistorySummary.Contains("Wiederkehrender Hinweis") && history.HistorySummary.Contains("mit Gegenprobe"),
            "recurrence, quality and next step after restart");
        history.Undo();
        Check(history.Result?.Guide?.Next?.Id == "brake", "undo again prioritizes the recurring open question");
    }

    private static void ProfileSettings(MainWindow window, MainViewModel vm, string marker, bool restart)
    {
        var store = new HistoryStore(HistoryStore.DefaultPath);
        if (!restart)
        {
            var visit = CreateProfileSeries(store, out var profile);
            var report = store.ReviewVisitManeuvers(visit.Id, profile.Id);
            int number = report.Findings.Select(f => f.MetricId).ToList().IndexOf("map") + 1;
            foreach (var cause in new[] { "air-path", "measurement" })
                report = store.SetManeuverCheck(visit.Id, profile.Id, false, report.ReviewId!, number, cause, CheckOutcome.Inconclusive);
            store.SaveCountercheckResources(profile.Id, new(12), new());
            File.WriteAllText(marker, visit.Id.ToString());
            vm.HistoryRefreshCommand.Execute(null);
        }
        vm.HistoryVehicle = vm.HistoryVehicles.Single();
        vm.SelectedSavedVisit = vm.SavedVisits.Single();
        Execute(vm, vm.OpenSavedVisitCommand);
        Execute(vm, vm.ShowVisitVersionsCommand);
        var review = vm.VersionHistory!.Recurrences;
        WaitUntil(() => review.HasFindings, "profile recurrence loaded");
        review.Selected = review.Choices.Single(c => c.Finding.MetricId == "map");
        var summary = window.GetVisualDescendants().OfType<Expander>().Single(e => e.DataContext == review);
        summary.IsExpanded = true;
        review.IsGuided = true;
        Dispatcher.UIThread.RunJobs();
        var guide = review.Guide!;
        var detected = summary.GetVisualDescendants().OfType<Expander>().Single(e => Equals(e.Header, guide.ProfileSummary));
        detected.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Check(guide.HasProfile && guide.ProfileSummary!.Contains("2 von 3") &&
            guide.ProfileDetails!.Contains("SIMULATION") && guide.ProfileDetails.Contains("Stand 3 · Rahmen 12") &&
            guide.ProfileDetails.Contains("3 getrennte Aufnahmen") && guide.ProfileDetails.Contains("Tage alt") &&
            detected.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == guide.ProfileDetails) &&
            guide.Plan.Counterchecks.Single(c => c.CauseId == "air-path").Observation?.Source == CountercheckSource.Extended,
            "the profile shows actual historical sources and provenance independently of manual settings");
        var panel = summary.GetVisualDescendants().OfType<Expander>().Single(e => Equals(e.Header, guide.SettingsSummary));
        panel.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        var time = panel.GetVisualDescendants().OfType<ComboBox>().Single();
        var sources = panel.GetVisualDescendants().OfType<CheckBox>().ToArray();
        Check(sources.Length == 6 && time.SelectedItem is VisitCountercheckSettings.TimeLimit limit &&
            limit.Minutes == (restart ? 5 : 12) && vm.ActiveVisit.Persisted?.Revision == 3 && !vm.HasPendingVisitChanges,
            "custom or saved budget loads without writing to the visit");
        if (restart)
        {
            Check(sources.All(b => b.IsChecked == (b.DataContext is CountercheckSourceChoice { Source: CountercheckSource.Pressure })) &&
                guide.Plan.RecommendedCountercheckId == "measurement" && guide.Countercheck?.Priority == 1,
                "the saved subset and recommendation are active on first display after restart");
            CheckResourceConflicts(Path.ChangeExtension(marker, "conflict.db"));
            // A second editor commits a different budget after the guide was opened.
            // Closing a stale view must report the conflict and preserve the newer values.
            var original = guide.Settings.Resources;
            var competing = new CountercheckResources(12);
            var vehicleId = vm.HistoryVehicle!.Id;
            store.SaveCountercheckResources(vehicleId, competing, original);
            guide.Settings.ResetCommand.Execute(null);
            WaitUntil(() => review.SettingsSaved.IsCompleted, "close after a conflicting settings reset");
            var error = review.SettingsError;
            vm.CloseVisitVersionsCommand.Execute(null);
            Check(!vm.ShowingVisitVersions && error.Length > 0 && vm.VisitStorageMessage == error,
                "closing a review retains the settings conflict");
            store.SaveCountercheckResources(vehicleId, original, competing);
            return;
        }

        guide.Settings.ResetCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Check(guide.Plan.RecommendedCountercheckId == "air-path" && guide.Effort.Contains("gemeinsam aufgezeichnet"), "reset immediately restores the unrestricted recommendation");
        sources = panel.GetVisualDescendants().OfType<CheckBox>().ToArray();
        time.SelectedItem = guide.Settings.Limits.Single(l => l.Minutes == 5);
        foreach (var box in sources)
            box.IsChecked = box.DataContext is CountercheckSourceChoice { Source: CountercheckSource.Pressure };
        Check(vm.HasPendingVisitChanges && guide.Plan.RecommendedCountercheckId == "measurement",
            "the new preferences update the recommendation before the immediate window close");
    }

    private static VisitSnapshot CreateProfileSeries(HistoryStore store, out VehicleProfile profile)
    {
        profile = store.AddVehicle("Demo", "Test", "Unknown", 2010, "Unknown");
        var visit = new VisitSnapshot(Guid.NewGuid(), profile.Id, DateTimeOffset.UnixEpoch, VisitOrigin.Example,
            "Demo", "", "", "", "", null, "", null, null, null, null);
        var start = DateTimeOffset.UtcNow.AddDays(-5);
        for (int i = 0; i < 3; i++)
        {
            var recording = MeasurementCaptureChecks.Recording(i, true, start);
            store.SaveVisit(visit with { Recording = new(Guid.NewGuid(), recording) }, i);
        }
        return visit;
    }

    private static void CheckResourceConflicts(string database)
    {
        // The CLI subsequently verifies the original GUI selection. Conflicts use a separate database.
        var store = new HistoryStore(database);
        var visit = CreateProfileSeries(store, out var vehicle);
        string profile = vehicle.Id;
        var review = new VisitRecurrencesViewModel(store, store.LoadVisit(visit.Id, profile).Index);
        WaitUntil(() => review.HasFindings, "isolated recurrence loaded");
        var original = review.Guide!.Settings;
        // Another window changed the budget. Reload the current visit without waiting for the
        // intermediate profile query, which must not overwrite the latest view.
        store.SaveCountercheckResources(profile, new(12), original.Resources);
        review.AcrossProfile = true;
        review.AcrossProfile = false;
        WaitUntil(() => review.HasFindings, "refresh after budget change");
        var settings = review.Guide!.Settings;
        Check(settings != original && settings.Resources == new CountercheckResources(12),
            "reload replaces clean settings with the latest profile budget");

        // A conflicting edit while the guide is loading must remain visible after refresh.
        store.SaveCountercheckResources(profile, new(5), settings.Resources);
        review.AcrossProfile = true;
        settings.ResetCommand.Execute(null);
        WaitUntil(() => review.SettingsSaved.IsCompleted, "conflicting settings saved or rejected");
        Check(settings.HasError, "concurrent update rejected");
        review.AcrossProfile = false;
        WaitUntil(() => review.HasFindings, "reload after settings conflict");
        Check(review.Guide!.Settings == settings && review.SettingsError.Length > 0,
            "refresh retains the pending edit and its error");
        store.SaveCountercheckResources(profile, new(12), new(5));
        settings.RetryCommand.Execute(null);
        WaitUntil(() => review.SettingsSaved.IsCompleted, "retry after restoring expected settings");
        Check(!settings.HasError && settings.Resources == new CountercheckResources(),
            "a resolved conflict saves the pending reset");
        var active = review.Guide!;
        review.IsGuided = true;
        active.SubmitCommand.Execute(null);
        Check(!review.SavingCheck && review.Guide==active, "a queued submit without a decision is ignored");
        active.SelectedAnswer = active.Answers.Single(a => a.Outcome == CheckOutcome.Inconclusive);
        bool closedDuringSave = false;
        review.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(review.SavingCheck) || !review.SavingCheck) return;
            review.Close();
            closedDuringSave = true;
        };
        active.SubmitCommand.Execute(null);
        WaitUntil(() => !review.SavingCheck, "pending result after closing the review");
        Check(closedDuringSave && review.Guide==active && active.Current!.Result==null &&
            store.ReviewVisitManeuvers(visit.Id,profile).Findings.SelectMany(f=>f.Hypotheses)
                .Any(h=>h.Result?.Outcome==CheckOutcome.Inconclusive),
            "an accepted save completes without replacing a closed guide");
    }

    private static void Create(MainViewModel vm, string marker)
    {
        Check(!File.Exists(HistoryStore.DefaultPath), "startup without edits leaves no database");
        vm.VisitNotes = "Ohne Profil";
        vm.SaveVisitCommand.Execute(null);
        vm.VisitNotes = "Während des Speicherns geändert";
        Check(vm.ActiveVisit.IsDirty, "ongoing edit remains dirty before commit");
        WaitForStorage(vm);
        Check(!vm.ActiveVisit.IsDirty && vm.VisitNotes == "Während des Speicherns geändert", "ongoing edit included");
        Check(vm.SavedVisits.Count == 1, "unassigned visit saved");
        vm.VehicleLabel = "Testprofil";
        vm.HistoryAddVehicleCommand.Execute(null);
        Check(vm.HistoryVehicle != null && vm.SavedVisits.Count == 0, "separate profile");
        vm.ElmFaultsSimulateCommand.Execute(null);
        vm.RecordVisitFaults(null);
        vm.ElmLiveSimulateCommand.Execute("drive-boost-low");
        vm.VehicleDataSimulateCommand.Execute(null);
        vm.BatterySimulateCommand.Execute(null);
        vm.VisitVehicle = "Beispiel";
        vm.VisitNotes = "Erste Notiz";
        vm.ThermostatAmbient = "4,5";
        vm.ReferenceConditionsText = "Ebene Strecke";
        vm.ReferenceReasonText = "Referenz";
        Execute(vm, vm.SaveVisitCommand);
        Check(vm.SavedVisits.Single().Revision == 1 && !vm.ActiveVisit.IsDirty, "initial save");
        Execute(vm, vm.ShowVisitVersionsCommand);
        Check(vm.VersionHistory is { HasEarlier: false, CanRestore: false }, "first save has no earlier version");
        vm.CloseVisitVersionsCommand.Execute(null);
        File.WriteAllText(marker, vm.ActiveVisit.Id.ToString());
        vm.ClearProfileCommand.Execute(null);
        vm.VisitNotes = "Letzte Eingabe vor dem Schließen";
        vm.HistoryVehicle = vm.HistoryVehicles.Single();
        Check(vm.HasPendingVisitChanges, "pending edit from another profile");
    }

    private static void Resume(MainViewModel vm, Guid id, bool verify)
    {
        Check(vm.HistoryVehicle == null && vm.SavedVisits.Single().ProfileId == null, "unassigned index on startup");
        Check(vm.HistoryVehicles.Count == 1 && vm.HistoryEntries.Count == 0 &&
            vm.SelectedSavedVisit == vm.SavedVisits.Single() && vm.CanOpenSavedVisit,
            "startup has profiles and the unassigned visit without selecting a vehicle");
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.VisitNotes == "Letzte Eingabe vor dem Schließen", "unassigned notes flushed on close");
        vm.HistoryVehicle = vm.HistoryVehicles.Single();
        Check(vm.SavedVisits.Count == (verify ? 2 : 1) && vm.VisitNotes == "", "profile index without automatic restore");
        vm.SelectedSavedVisit = vm.SavedVisits.Single(v => v.Id == id);
        var draft = vm.ActiveVisit;
        if (!verify) vm.VisitNotes = "Anderer Entwurf";
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.ActiveVisit.Id == id && vm.VisitVehicle == "Beispiel" && vm.VisitHeading.Contains("früher erfasst") &&
            vm.ThermostatAmbient == "4,5" && vm.ReferenceConditionsText == "Ebene Strecke" && vm.ReferenceReasonText == "Referenz",
            "identity, annotations and historical label");
        Check(vm.Report.HasFaultResult && vm.Report.FaultHeadline.Contains("abgebrochen") &&
            vm.VisibleFrames.Count > 0 && vm.HasVehicleData && vm.BatteryCurve.Count > 0, "restored measurements");
        Check(!vm.ConfirmHardware && !vm.ElmFaultConsent && !vm.ElmLiveConsent && !vm.BatteryConsent &&
            !vm.CanSaveElmFaults && vm.SelectedElmPort == null && vm.ActiveVisit.ReportSavedAt == null, "no connection, consent or export restored");
        Check(vm.VisitNotes == (verify ? "Fortgesetzt" : "Erste Notiz") &&
            vm.SavedVisits.Single(v => v.Id == id).Revision == (verify ? 2 : 1) && !vm.ActiveVisit.IsDirty, "latest revision");
        Check(vm.ActiveVisit.FaultsMatchRecording && vm.ActiveVisit.DataMatchRecording, "original acquisition retained");
        if (!verify)
        {
            // Resume a session with a local edit before it has entered the save queue.
            vm.ActiveVisit.Notes = "Unqueued note";
            vm.ActiveVisit.MarkEdited();
            Execute(vm, vm.OpenSavedVisitCommand);
            Check(vm.ActiveVisit.IsDirty && vm.VisitNotes == "Unqueued note" &&
                vm.VisitStorageMessage.StartsWith("Bereits geöffnet"), "reopening the current dirty visit preserves edits");
            vm.VisitNotes = "Fortgesetzt";
            Check(vm.ActiveVisit.IsDirty, "edits detected");
            vm.ActiveVisit = draft;
            Check(vm.VisitNotes == "Anderer Entwurf", "draft preserved");
            Execute(vm, vm.OpenSavedVisitCommand);
            Check(vm.VisitNotes == "Fortgesetzt", "reopening preserves unsaved changes");
            Execute(vm, vm.SaveVisitCommand);
            Check(vm.SavedVisits.Count == 2 && vm.SavedVisits.Single(v => v.Id == id).Revision == 2 &&
                vm.SavedVisits.Single(v => v.Id == draft.Id).Revision == 1, "update without duplicate and separate autosaved draft");
        }
        else
        {
            vm.ElmLiveSimulateCommand.Execute("drive-boost-ok");
            Check(!vm.VisitInput().FaultsMatchRecording && !vm.VisitInput().DataMatchRecording,
                "new measurements do not absorb older evidence");
            vm.ActiveVisit.Data = ElmDataLab.Run("mil-on").Result.Data;
            Check(vm.ActiveVisit.Data?.FreezeFrameDtc != null && !vm.ActiveVisit.FaultsMatchData &&
                vm.WorkshopText() is { Length: >0 } note && !note.Contains("Freeze Frame:"),
                "workshop note never attributes a later freeze frame to the earlier fault reading");
        }
    }

    private static void Versions(MainWindow window, MainViewModel vm)
    {
        Execute(vm, vm.OpenSavedVisitCommand);
        var store = new HistoryStore(HistoryStore.DefaultPath);
        var original = vm.ActiveVisit;
        var index = original.Persisted!;
        Check(vm.VisitNotes == "Noch zu retten" && vm.Report.HasFaultResult, "start with corrected notes and evidence");
        Execute(vm, vm.ShowVisitVersionsCommand);
        var history = vm.VersionHistory!;
        Check(history.Current == index && history.HasEarlier, "version list belongs to the active visit");
        history.Selected = history.Earlier.Single(v => v.Revision == 2);
        WaitUntil(() => history.CanRestore, "selected preview");
        Check(history.Notes == "Letzte Eingabe vor dem Schließen" && vm.VisitNotes == "Noch zu retten" &&
            vm.Report.HasFaultResult && store.LoadVisit(original.Id, null).Index == index, "preview has no effect on the visit");
        var restore = window.GetVisualDescendants().OfType<Button>().Single(b => b.Command == vm.RestoreVisitVersionCommand);
        Check(restore.IsEffectivelyEnabled && restore.IsEffectivelyVisible && (string?)restore.Content == "Stand 2 wiederherstellen",
            "visible restore action identifies the previewed version");

        history.Comparing = true;
        WaitUntil(() => history.HasChanges, "compare with latest version");
        Check(!history.CanRestore && !restore.IsEffectivelyVisible && history.Later == index &&
            history.Changes.Any(c => c.Field == "Notizen" && c.After == "Noch zu retten") &&
            history.Changes.Any(c => c.Field == "Fehlerspeicher" && c.Before == "Nicht erfasst"),
            "compare mode shows changes and hides the restore action");
        history.Later = history.LaterChoices.Single(v => v.Revision == 3);
        WaitUntil(() => history.Changes.Any(c => c.After == "Vor Prozessabbruch"), "two archived revisions");
        vm.RestoreVisitVersionCommand.Execute(null);
        Check(vm.ActiveVisit == original && vm.VisitNotes == "Noch zu retten" && !vm.HasPendingVisitChanges &&
            store.LoadVisit(original.Id, null).Index == index, "comparison does not restore or schedule an autosave");
        history.Selected = history.Earlier.Single(v => v.Revision == 3);
        history.Selected = history.Earlier.Single(v => v.Revision == 2);
        history.Comparing = false;
        WaitUntil(() => history.CanRestore, "return to selected preview");
        Check(history.Later == index && !history.HasChanges && history.Notes == "Letzte Eingabe vor dem Schließen",
            "quick selection changes cannot leave a stale comparison or invalid version pair");

        // A second process writes after the preview. It must win without discarding local input.
        store.SaveVisit(original.Snapshot() with { Notes = "Anderes Fenster" }, index.Revision);
        vm.RestoreVisitVersionCommand.Execute(null);
        WaitUntil(() => !vm.VisitStorageBusy, "restore conflict");
        Check(vm.VisitStorageMessage.Contains("geändert") && vm.ActiveVisit == original && vm.VisitNotes == "Noch zu retten" &&
            store.LoadVisit(original.Id, null).Snapshot.Notes == "Anderes Fenster", "concurrent change blocks a stale restore");
        vm.HistoryRefreshCommand.Execute(null);
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.VisitNotes == "Anderes Fenster" && !vm.ShowingVisitVersions, "opening a visit clears an outdated preview");

        Execute(vm, vm.ShowVisitVersionsCommand);
        history = vm.VersionHistory!;
        history.Selected = history.Earlier.Single(v => v.Revision == 2);
        WaitUntil(() => history.CanRestore, "reloaded preview");
        vm.RestoreVisitVersionCommand.Execute(null);
        WaitUntil(() => !vm.VisitStorageBusy, "restore commit");
        Check(vm.ActiveVisit.Id == original.Id && vm.VisitNotes == "Letzte Eingabe vor dem Schließen" &&
            !vm.Report.HasFaultResult && vm.ActiveVisit.Persisted?.RestoredFrom == 2 && !vm.ShowingVisitVersions &&
            vm.SelectedSavedVisit == vm.ActiveVisit.Persisted && !vm.HasPendingVisitChanges &&
            vm.VisitChoices.Count(v => v.Id == original.Id) == 1, "restored notes without merging newer evidence or duplicating a visit");
        Check(store.LoadVisit(original.Id, null, index.Revision + 1).Snapshot.Notes == "Anderes Fenster",
            "previous head is accessible after restore");
        Execute(vm, vm.ShowVisitVersionsCommand);
        vm.VisitNotes = "Nach der Wiederherstellung";
        Check(!vm.ShowingVisitVersions, "an edit invalidates the preview");
        WaitUntil(() => !vm.HasPendingVisitChanges, "continued autosave after restore");
    }

    private static void VerifyVersions(MainViewModel vm)
    {
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.VisitNotes == "Nach der Wiederherstellung" && vm.ActiveVisit.Persisted?.RestoredFrom == null,
            "edited version reopened after restart");
        Execute(vm, vm.ShowVisitVersionsCommand);
        var history = vm.VersionHistory!;
        Check(history.Earlier[0].RestoredFrom == 2, "restore source retained after restart");
        history.Selected = history.Earlier.Single(v => v.Revision == 2);
        history.Comparing = true;
        history.Later = history.Earlier[0];
        WaitUntil(() => history.Preview.Contains("denselben Inhalt"), "equal content after restoration");
        Check(!history.HasChanges && !history.CanRestore, "same content produces an empty comparison");
        history.Comparing = false;
        history.Selected = history.Earlier[1];
        WaitUntil(() => history.CanRestore, "previous head preview");
        Check(history.Notes == "Anderes Fenster", "previous head preview still readable");
        vm.RestoreVisitVersionCommand.Execute(null);
        WaitUntil(() => !vm.VisitStorageBusy, "undo restore");
        Check(vm.VisitNotes == "Anderes Fenster" && vm.Report.HasFaultResult && !vm.ConfirmHardware && !vm.ElmFaultConsent &&
            vm.VisitHeading.Contains("früher erfasst") && vm.SelectedElmPort == null && !vm.HasPendingVisitChanges,
            "returning to previous evidence never restores a connection or approvals");
    }

    private static void CheckSeriesPages(MainWindow window, MainViewModel vm)
    {
        vm.NewVisitCommand.Execute(null);
        vm.VisitNotes = "Vor der Messung";
        Execute(vm, vm.SaveVisitCommand);
        vm.ElmLiveSimulateCommand.Execute("drive-boost-low");
        Execute(vm, vm.SaveVisitCommand);
        var saved = vm.ActiveVisit.Persisted!;
        Execute(vm, vm.ShowVisitVersionsCommand);
        var history = vm.VersionHistory!;
        history.Comparing = true;
        WaitUntil(() => history.Table.HasDetails, "recording comparison");
        var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.ItemsSource is IEnumerable<VisitSession>);
        Check(picker.SelectedItem == vm.ActiveVisit && vm.ActiveVisit.Id == saved.Id,
            "the displayed visit matches the recording comparison after switching visits");
        var table = history.Table;
        table.ShowDetails = true;
        Dispatcher.UIThread.RunJobs();
        var page = window.GetVisualDescendants().OfType<NumericUpDown>().Single(n => n.IsEffectivelyVisible);
        Check(table.Rows.Count == VisitSeriesDetails.PageSize && !table.HasPrevious && table.HasNext &&
            page.Maximum == table.PageCount && page.Value == 1, "first page has bounded rows and a page selector");
        var first = table.Rows[0];
        table.NextCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Check(page.Value == 2 && !table.Rows.Contains(first), "next page displays new measurements");
        page.Value = page.Maximum;
        Dispatcher.UIThread.RunJobs();
        Check(!table.HasNext && table.HasPrevious, "direct jump to the last page");
        table.Group = "Drehzahl";
        Dispatcher.UIThread.RunJobs();
        Check(page.Value == 1 && table.Rows.Count > 0 && table.Rows.All(r => r.Field.Contains("(rpm)")),
            "filter returns to page one and selects a single channel");
        table.Group = table.Groups[0];
        table.ShowDetails = false;
        Check(table.Rows == history.Changes && !history.CanRestore && !vm.HasPendingVisitChanges &&
            new HistoryStore(HistoryStore.DefaultPath).LoadVisit(saved.Id, null).Index == saved,
            "returning to the summary leaves the active visit and its history unchanged");
        CheckTimeAlignment(window, vm, saved);
    }

    private static void CheckTimeAlignment(MainWindow window, MainViewModel vm, VisitIndex saved)
    {
        vm.CloseVisitVersionsCommand.Execute(null);
        var store = new HistoryStore(HistoryStore.DefaultPath);
        var original = store.LoadVisit(saved.Id, null).Snapshot;
        var recording = original.Recording!.Value;
        var slower = recording.Frames.Where((_, i) => i % 2 == 0)
            .Select(f => f with { CapturedAt = f.CapturedAt.AddHours(1) }).ToArray();
        var index = store.SaveVisit(original with
        {
            Recording = new(Guid.NewGuid(), recording with { Frames = slower })
        }, saved.Revision);
        vm.HistoryRefreshCommand.Execute(null);
        vm.SelectedSavedVisit = vm.SavedVisits.Single(v => v.Id == saved.Id);
        Execute(vm, vm.OpenSavedVisitCommand);
        Execute(vm, vm.ShowVisitVersionsCommand);
        var history = vm.VersionHistory!;
        history.Comparing = true;
        WaitUntil(() => history.Table.HasAlignment, "automatic time alignment");
        var selector = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.ItemsSource == history.TimeBases);
        Check(selector.SelectedIndex == 0 && history.Table.Alignment.Contains("5 Zeitpaare"),
            "elapsed mode matches every second frame after a one-hour start shift");
        var maneuvers = history.Maneuvers!;
        var panel = window.GetVisualDescendants().OfType<Expander>().Single(e => e.DataContext == maneuvers);
        panel.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Check(maneuvers.Choices.Single().Contains("Gleichmäßige Fahrt") && maneuvers.Choices[0].Contains("hohe Last") &&
            maneuvers.Rows.Any(r => r.Field == "Drehzahl" && r.Difference == "0 1/min") &&
            panel.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == history.RightHeading && t.IsEffectivelyVisible),
            "the maneuver panel compares the same high-load cruise at different start times and cadences");
        panel.IsExpanded = false;
        history.Table.ShowDetails = true;
        history.Table.Group = "Drehzahl";
        Check(history.Table.Rows.Count == 5, "unpaired readings keep their original numbers");
        var pairs = window.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Content as string == "Nur Zeitpaare");
        pairs.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Check(history.Table.Rows.Count == 0 && history.Table.Range == "0 Abweichungen",
            "the paired readings in the common interval agree");
        pairs.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Check(history.Table.Rows.Count == 5, "all unmatched readings can be displayed again");
        selector.SelectedIndex = 1;
        WaitUntil(() => history.Table.Alignment.Contains("keine Zeitpaare"), "UTC has no overlapping frames");
        Check(history.Maneuvers?.Choices.SequenceEqual(maneuvers.Choices) == true,
            "maneuver pairs are independent of clock alignment");
        Check(history.Table.Group == "Drehzahl" && history.Table.Rows.Count == 15 && !history.CanRestore,
            "the time basis can change without losing the detail filter or allowing restore");
        selector.SelectedIndex = 2;
        WaitUntil(() => history.Table.Alignment.Contains("Reihenfolge"), "positional comparison remains available");
        selector.SelectedIndex = 0;
        WaitUntil(() => history.Table.Alignment.Contains("5 Zeitpaare"), "return to elapsed comparison");
        Check(store.LoadVisit(saved.Id, null).Index == index && !vm.HasPendingVisitChanges,
            "time alignment never writes a new visit version");
        vm.CloseVisitVersionsCommand.Execute(null);
        var changed = ElmLiveLab.Run("drive-boost-ok").Result.Recording!;
        foreach (int hour in new[] { 2, 3 })
        {
            var frames = changed.Frames.Select(f => f with { CapturedAt = f.CapturedAt.AddHours(hour) }).ToArray();
            index = store.SaveVisit(original with { Recording = new(Guid.NewGuid(), changed with { Frames = frames }) }, index.Revision);
        }
        vm.HistoryRefreshCommand.Execute(null);
        vm.SelectedSavedVisit = vm.SavedVisits.Single(v => v.Id == saved.Id);
        Execute(vm, vm.OpenSavedVisitCommand);
        Execute(vm, vm.ShowVisitVersionsCommand);
        var review = vm.VersionHistory!.Recurrences;
        WaitUntil(() => review.HasFindings, "automatic recurrence review");
        var summary = window.GetVisualDescendants().OfType<Expander>().Single(e => e.DataContext == review);
        summary.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        review.Selected = review.Choices.Single(c => c.Finding.MetricId == "map");
        Dispatcher.UIThread.RunJobs();
        Check(review.Choices.Count == 2 && review.Evidence.Contains("+120 kPa") &&
            review.Evidence.Contains("Schwelle 20 kPa") && !review.CanUseProfile &&
            summary.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == review.Selected.Finding.PossibleCause && t.IsEffectivelyVisible) &&
            store.LoadVisit(saved.Id, null).Index == index, "recurring pressure and airflow findings show their evidence read-only");
        var list = summary.GetVisualDescendants().OfType<ListBox>().Single(b => b.ItemsSource == review.Causes);
        var alternative = review.Causes.Single(c => c.Cause.Id == "reference");
        list.SelectedItem = alternative;
        Dispatcher.UIThread.RunJobs();
        Check(review.SelectedCause == alternative &&
            summary.GetVisualDescendants().OfType<TextBlock>().Any(t =>
                t.IsEffectivelyVisible && t.Text == alternative.Cause.Interpretation),
            "selecting a different explanation updates the interpretation of the proposed check");
        review.Selected = review.Choices.Single(c => c.Finding.MetricId == "maf");
        Dispatcher.UIThread.RunJobs();
        Check(list.SelectedIndex == 0 && list.SelectedItem == review.SelectedCause &&
            review.SelectedCause == review.Causes[0] && review.SelectedCause?.Cause.Rank == 1 &&
            store.LoadVisit(saved.Id, null).Index == index && !vm.HasPendingVisitChanges,
            "changing the channel selects its first check without altering the visit");
        var originalCause = review.SelectedCause!.Cause;
        var note = summary.GetVisualDescendants().OfType<TextBox>()
            .Single(t => t.PlaceholderText == "Optionale Notiz zum Prüfschritt");
        note.Text = "Prüfung im Stand";
        Dispatcher.UIThread.RunJobs();
        void Submit(string action)
        {
            var button = summary.GetVisualDescendants().OfType<Button>().Single(b =>
                b.Command == review.RecordCheckCommand && b.CommandParameter as string == action);
            Check(button.IsEffectivelyEnabled, "available review action " + action);
            button.Command!.Execute(button.CommandParameter);
            WaitUntil(() => !review.SavingCheck, "persist manual result");
            Dispatcher.UIThread.RunJobs();
        }
        var selectNext = summary.GetVisualDescendants().OfType<Button>().Single(b => b.Command == review.SelectRecommendationCommand);
        bool Visible(string text) => summary.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.IsEffectivelyVisible && t.Text == text);
        Check(review.Recommendation?.CauseId == originalCause.Id && !selectNext.IsVisible &&
            Visible(originalCause.NextCheck), "the first check is already selected");
        Submit("supports");
        var recommended = review.Recommendation!;
        Check(review.SelectedCause?.Cause.Id == originalCause.Id && review.SelectedCause.Cause.Rank == 1 &&
            recommended.CauseId != originalCause.Id && selectNext.IsEffectivelyVisible &&
            Visible(recommended.Step) && Visible(recommended.Reason),
            "support keeps the cause selected while a different check and its rationale are visible");
        selectNext.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Check(review.SelectedCause?.Cause.Id == recommended.CauseId && !selectNext.IsVisible &&
            note.Text == "" && !review.CanResetCheck && Visible(review.SelectedCause!.Cause.Interpretation),
            "following the suggestion selects its interpretation without transferring a note");
        list.SelectedItem = review.Causes.Single(c => c.Cause.Id == originalCause.Id);
        Dispatcher.UIThread.RunJobs();
        Submit("contradicts");
        Check(review.SelectedCause?.Cause is { Rank: > 1, Result.Note: "Prüfung im Stand" } updated &&
            updated.Id == originalCause.Id && list.SelectedItem == review.SelectedCause &&
            review.CheckMessage.Contains("gespeichert") && !vm.HasPendingVisitChanges,
            "manual counterevidence reorders the list while keeping the selected cause");
        Submit("clear");
        Check(review.SelectedCause?.Cause == originalCause && !review.CanResetCheck && note.Text == "" &&
            review.Recommendation?.CauseId == originalCause.Id && !selectNext.IsVisible &&
            store.LoadVisit(saved.Id, null).Index == index, "reset removes the result without a visit write");
        CheckGuide(summary, review);
        Check(store.LoadVisit(saved.Id, null).Index == index && !vm.HasPendingVisitChanges,
            "the guide changes checks only, never the active visit");
        File.WriteAllText(AppPaths.Combine("recurrence.id"), saved.Id.ToString());
    }

    private static void CheckGuide(Expander summary, VisitRecurrencesViewModel review)
    {
        var toggle = summary.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>()
            .Single(b => b.Content as string == "Prüfplan starten");
        void GuideMode(bool active)
        {
            toggle.IsChecked = active;
            Dispatcher.UIThread.RunJobs();
            Check(review.IsGuided == active, "the plan can be entered and paused");
        }

        GuideMode(true);
        var first = review.Guide!;
        var visited = new HashSet<string>();
        for (int step = 1; step <= first.Plan.Total; step++)
        {
            var guide = review.Guide!;
            var view = summary.GetVisualDescendants().OfType<VisitCheckGuideView>().Single();
            var answers = view.GetVisualDescendants().OfType<ComboBox>().Single();
            var save = view.GetVisualDescendants().OfType<Button>().Single(b => b.Command == guide.SubmitCommand);
            Check(view.IsEffectivelyVisible && !save.IsEffectivelyEnabled && answers.SelectedItem == null &&
                guide.Plan.CurrentStep == step && guide.Current != null && visited.Add(guide.Current.Id) &&
                guide.Current.Id == review.Recommendation!.CauseId && guide.Note == "",
                "a fresh decision is required for each distinct recommended cause");
            var note = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == "Optionale Notiz zu diesem Schritt");
            note.Text = "Prüfung " + step;
            Dispatcher.UIThread.RunJobs();
            if (guide.Current!.Id == "measurement")
                CheckMeasurementCapture(view, guide, guide.Capture!, note);
            var expectedNote = guide.Note;
            var use = view.GetVisualDescendants().OfType<Button>().Single(b => b.Command == guide.UseSuggestionCommand);
            Check(use.IsEffectivelyVisible && guide.Suggestion?.CauseId == guide.Current!.Id &&
                view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == guide.SuggestionEvidence && t.IsEffectivelyVisible),
                "the suggestion and measured evidence belong to the displayed step");
            guide.UseSuggestionCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Check(Equals(answers.SelectedItem, guide.SelectedAnswer) && guide.SelectedAnswer?.Outcome == guide.Suggestion!.Outcome &&
                guide.Note == expectedNote && !review.SavingCheck && review.Guide == guide && guide.Current!.Result == null,
                "accepting a suggestion just fills the answer and preserves the note");
            answers.SelectedIndex = (answers.SelectedIndex + 1) % guide.Answers.Count;
            Dispatcher.UIThread.RunJobs();
            Check(save.IsEffectivelyEnabled && guide.CanSubmit && guide.SelectedAnswer!.Outcome != guide.Suggestion!.Outcome,
                "the user can override the proposal before submitting");
            if (guide.Suggestion!.Outcome != CheckOutcome.Inconclusive)
                Check(guide.HasFurtherCheck, "an unclear or opposing decision suggests a countercheck before saving");
            var selected = guide.SelectedAnswer!.Outcome;
            guide.SubmitCommand.Execute(null);
            WaitUntil(() => !review.SavingCheck, "advance guide");
            Dispatcher.UIThread.RunJobs();
            Check(review.IsGuided && review.Guide!.Plan.Completed.Count == step &&
                review.Causes.Single(c => c.Cause.Id == guide.Current!.Id).Cause.Result is { } result &&
                result.Note == expectedNote && result.Outcome == selected,
                "a saved result advances one step, retaining the note on the correct cause");
            if (step == 1)
            {
                GuideMode(false);
                Check(review.GuideLabel == "Prüfplan fortsetzen", "the paused plan offers to continue");
                GuideMode(true);
                first.SubmitCommand.Execute(null);
                Check(!review.SavingCheck && review.Guide!.Plan.CurrentStep == 2, "stale step cannot submit twice");
            }
        }
        Check(review.Guide is { HasStep: false, CanSubmit: false, HasPreview: false, Plan.CurrentStep: null, Plan.Suggestion: null, Capture: null, SuggestionLabel: "" } &&
            review.Recommendation?.CauseId == null, "completion requires new evidence and prevents further submissions");
        GuideMode(false);
        Check(review.GuideLabel == "Prüfplan ansehen", "completed plan is available for review");
        // Leave two causes unresolved after finishing the regular steps.
        review.SelectedCause = review.Causes.Single(c => c.Cause.Id == "reference");
        review.RecordCheckCommand.Execute("inconclusive");
        WaitUntil(() => !review.SavingCheck, "save unresolved reference");
        review.SelectedCause = review.Causes.Single(c => c.Cause.Id == "measurement");
        review.CheckNote = "Gegenprobe offen";
        review.RecordCheckCommand.Execute("inconclusive");
        WaitUntil(() => !review.SavingCheck, "save unresolved check");
        GuideMode(true);
        var completed = review.Guide!;
        Check(!completed.HasStep && completed.HasCounterchecks, "counterchecks are offered after completion");

        void Navigate(VisitCheckGuide guide, string action)
        {
            var button = summary.GetVisualDescendants().OfType<Button>().Single(b =>
                b.Command == guide.CountercheckCommand && b.CommandParameter as string == action);
            Check(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, "countercheck navigation " + action);
            button.Command!.Execute(action);
            Dispatcher.UIThread.RunJobs();
        }

        var recommended = completed.Countercheck!;
        Check(completed.HasOtherCounterchecks && recommended.Priority == 1 &&
            completed.Plan.RecommendedCountercheckId == recommended.CauseId && !completed.BrowsingAlternatives &&
            summary.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == completed.Benefit),
            "the recommended countercheck and its diagnostic benefit are visible after completion");
        Navigate(completed, "next");
        Check(completed.BrowsingAlternatives && completed.Countercheck != recommended &&
            completed.Plan.RecommendedCountercheckId == recommended.CauseId, "browsing alternatives does not change the recommendation");
        Navigate(completed, "recommended");
        Check(completed.Countercheck == recommended && !completed.BrowsingAlternatives && !completed.CanSubmit,
            "returning to the recommended countercheck never submits or prefills a decision");

        var settings = completed.Settings;
        var options = summary.GetVisualDescendants().OfType<Expander>().Single(e => Equals(e.Header, completed.SettingsSummary));
        options.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        var limit = options.GetVisualDescendants().OfType<ComboBox>().Single();
        limit.SelectedItem = settings.Limits.Single(l => l.Minutes == 5);
        Dispatcher.UIThread.RunJobs();
        var sources = options.GetVisualDescendants().OfType<CheckBox>().ToArray();
        foreach (var source in sources) source.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Check(sources.Length == 6 && settings.Limit.Minutes == 5 && completed.Plan.RecommendedCountercheckId == null &&
            completed.Countercheck?.DeferredReason != null && !completed.BrowsingAlternatives,
            "changing time and disabling every source removes the recommendation without losing any decisions");
        foreach (var source in sources) source.IsChecked = true;
        limit.SelectedItem = settings.Limits.Single(l => l.Minutes == 15);
        options.IsExpanded = false;
        Dispatcher.UIThread.RunJobs();
        Check(completed.Countercheck?.CauseId == recommended.CauseId && completed.Plan.Completed.Count == visited.Count,
            "restoring resources returns to the original recommendation");

        void OpenMeasurement()
        {
            var plan = review.Guide!;
            for (int i = 0; i < plan.Plan.Counterchecks.Count && plan.Countercheck?.CauseId != "measurement"; i++)
                Navigate(plan, "next");
            Check(plan.Countercheck?.CauseId == "measurement" && summary.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => t.IsEffectivelyVisible && t.Text == plan.Countercheck!.Step), "a targeted comparison is visible");
            Navigate(plan, "open");
        }
        OpenMeasurement();
        var draft = review.Guide!;
        Check(draft.Reviewing && draft.Current?.Id == "measurement" && draft.Note == "Gegenprobe offen" &&
            draft.SelectedAnswer == null && !draft.CanSubmit && draft.Capture?.Plan.Kind == ManeuverCaptureKind.Pair,
            "a countercheck opens the matching capture and preserves the previous note without prefilling an answer");
        draft.Note = "Entwurf";
        Navigate(draft, "return");
        Check(!review.Guide!.Reviewing && review.Guide.Plan.Completed.Count == visited.Count,
            "cancelling the draft keeps all completed steps");
        OpenMeasurement();
        var retry = review.Guide!;
        Check(retry.Settings.Limit.Minutes == 15 && retry.Note == "Gegenprobe offen", "a cancelled note does not leak into a later countercheck");
        // Events queued by the cancelled page must not navigate or submit the replacement.
        draft.SelectedAnswer = draft.Answers.Single(a => a.Outcome == CheckOutcome.Supports);
        Check(draft.CanSubmit, "the stale draft would be eligible on its own page");
        draft.CountercheckCommand.Execute("return");
        draft.SubmitCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Check(review.Guide == retry && !review.SavingCheck && retry.SelectedAnswer == null &&
            retry.Current?.Result?.Outcome == CheckOutcome.Inconclusive,
            "late navigation and submit from the cancelled countercheck cannot replace the active draft");
        review.IsGuided = false;
        retry.CountercheckCommand.Execute("return");
        Check(review.Guide==retry, "a queued return cannot navigate after pausing the guide");
        review.IsGuided = true;
        bool stayedDuringSave = false;
        review.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(review.SavingCheck) || !review.SavingCheck || review.Guide!=retry) return;
            retry.CountercheckCommand.Execute("return");
            stayedDuringSave = review.Guide==retry;
        };
        retry.SelectedAnswer = retry.Answers.Single(a => a.Outcome == CheckOutcome.Contradicts);
        retry.SubmitCommand.Execute(null);
        WaitUntil(() => !review.SavingCheck, "replace one result");
        Check(stayedDuringSave, "a queued return cannot replace a countercheck during save");
        Dispatcher.UIThread.RunJobs();
        Check(!review.Guide!.Reviewing && review.Guide.Plan.Completed.Count == visited.Count &&
            review.Guide.Plan.Completed.Single(c => c.CauseId == "measurement").Outcome == CheckOutcome.Contradicts &&
            review.Guide.Plan.Counterchecks.All(c => c.CauseId != "measurement") &&
            review.Guide.Settings.Limit.Minutes == 15 && review.Guide.Countercheck?.CauseId == review.Guide.Plan.RecommendedCountercheckId,
            "a resolved countercheck replaces the decision and does not add another step");
        GuideMode(false);
        foreach (var id in visited)
        {
            review.SelectedCause = review.Causes.Single(c => c.Cause.Id == id);
            review.RecordCheckCommand.Execute("clear");
            WaitUntil(() => !review.SavingCheck, "reopen manual check");
        }
        Check(review.Guide!.Plan.CurrentStep == 1 && review.Guide.Current?.Id == first.Current?.Id &&
            review.Guide.Plan.Suggestion == first.Plan.Suggestion && review.Guide.SelectedAnswer == null,
            "clearing results in the list rebuilds the plan");
    }

    private static void CheckMeasurementCapture(VisitCheckGuideView view, VisitCheckGuide guide,
        VisitMeasurementCapture capture, TextBox note)
    {
        void Navigate(string action)
        {
            var button = view.GetVisualDescendants().OfType<Button>().Single(b =>
                b.Command == capture.NavigateCommand && b.CommandParameter as string == action);
            Check(button.IsEffectivelyVisible, $"measurement action {action} available");
            button.Command!.Execute(action);
            Dispatcher.UIThread.RunJobs();
        }

        Check(capture.Plan.Kind == ManeuverCaptureKind.Pair && capture.Plan.Unit == "g/s",
            "the independent air measurement carries its expected unit");
        Navigate("begin");
        Navigate("enter");
        Navigate("review");
        Check(capture.Entering && capture.Message.Length > 0 && !guide.CanSubmit,
            "incomplete measurements never advance the capture");
        var form = view.GetVisualDescendants().OfType<VisitMeasurementCaptureView>().Single();
        var fields = form.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).ToArray();
        fields[0].Text = "60,5";
        fields[1].Text = "62";
        fields[2].Text = "Prüfstand · Zeit unbekannt";
        Dispatcher.UIThread.RunJobs();
        Navigate("review");
        var use = view.GetVisualDescendants().OfType<Button>().Single(b => b.Command == guide.UseSuggestionCommand);
        guide.UseSuggestionCommand.Execute(null);
        Check(capture.Reviewing && capture.Preview.Contains("62 g/s") && guide.SelectedAnswer == null &&
            !use.IsEffectivelyEnabled && guide.Suggestion is { Outcome: CheckOutcome.Contradicts, Source: "manual-unverified" } &&
            guide.SuggestionEvidence.Contains("g/s") && view.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => t.Text == guide.SuggestionLabel && t.IsEffectivelyVisible),
            "the preview updates the visible suggestion but cannot prefill a provisional result");
        Navigate("back");
        Check(capture.Entering && capture.First == "60,5" && capture.Preview == "" && guide.Suggestion == guide.Plan.Suggestion,
            "back retains editable readings and restores the original proposal");
        fields[0].Text = "85";
        Dispatcher.UIThread.RunJobs();
        Navigate("review");
        Check(guide.Suggestion?.Outcome == CheckOutcome.Supports, "the revised pair changes the proposed outcome");
        string previous = note.Text!;
        note.Text = new string('x', 390);
        Dispatcher.UIThread.RunJobs();
        Navigate("append");
        Check(capture.Reviewing && note.Text!.Length == 390, "appending never truncates an existing note");
        note.Text = previous;
        Dispatcher.UIThread.RunJobs();
        Navigate("append");
        Check(!capture.Active && note.Text!.StartsWith(previous, StringComparison.Ordinal) &&
            note.Text!.Contains("Prüfstand") && !guide.CanSubmit && guide.Current!.Result == null &&
            use.IsEffectivelyEnabled && guide.Suggestion?.Outcome == CheckOutcome.Supports,
            "applying keeps the revised proposal and note, requires a decision and saves nothing");
        Navigate("begin");
        Navigate("enter");
        fields[0].Text = fields[1].Text = "60";
        fields[2].Text = "Zweite Messung";
        Dispatcher.UIThread.RunJobs();
        Navigate("review");
        Check(guide.Suggestion?.Outcome == CheckOutcome.Contradicts, "a second draft replaces only the preview");
        Navigate("cancel");
        Check(!capture.Active && capture.First == "" && note.Text!.Contains("Prüfstand") &&
            guide.Suggestion?.Outcome == CheckOutcome.Supports, "cancel restores the most recently reviewed proposal");
        guide.UseSuggestionCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Check(guide.SelectedAnswer?.Outcome == CheckOutcome.Supports && guide.CanSubmit, "using the revised proposal prefills it");
        note.Text = previous;
        Dispatcher.UIThread.RunJobs();
        Check(guide.Suggestion == guide.Plan.Suggestion && guide.SelectedAnswer == null && !guide.CanSubmit,
            "removing the reviewed measurements also discards their prefill");
        Navigate("begin");
        Navigate("enter");
        fields[0].Text = "60";
        fields[1].Text = "62";
        fields[2].Text = "Prüfstand";
        Dispatcher.UIThread.RunJobs();
        Navigate("review");
        Navigate("append");
        Check(guide.Suggestion?.Outcome == CheckOutcome.Contradicts, "a new pair can be applied after removal");
    }

    private static void Interrupt(MainViewModel vm)
    {
        Execute(vm, vm.OpenSavedVisitCommand);
        vm.ElmFaultsSimulateCommand.Execute(null);
        vm.VisitNotes = "Vor Prozessabbruch";
        WaitUntil(() => !vm.HasPendingVisitChanges, "automatic commit");
        Check(vm.ActiveVisit.Persisted != null && !vm.ActiveVisit.IsDirty, "confirmed without save command");
        Console.WriteLine("PASS automatic commit before process exit");
        // Bypass window closing, application shutdown and disposal of the headless session.
        Environment.Exit(0);
    }

    private static void InterruptProfile(MainViewModel vm, Guid id)
    {
        // A recently opened appointment can be older than the latest write to another profile.
        var newer = vm.SavedVisits.Single();
        vm.HistoryVehicle = vm.HistoryVehicles.Single();
        vm.SelectedSavedVisit = vm.SavedVisits.Single(v => v.Id == id);
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.ActiveVisit.Id == id && newer.SavedUtc > vm.ActiveVisit.Persisted!.SavedUtc, "last active visit differs from newest save");
        using var other = new VisitRecovery(AppPaths.Combine("visit-recovery"));
        Check(other.FindInterrupted(new HistoryStore(HistoryStore.DefaultPath)) == null, "running window excluded");
        Console.WriteLine("PASS last active visit before abrupt exit");
        Environment.Exit(0);
    }

    private static void RecoverProfile(MainViewModel vm, Guid id, bool skip)
    {
        var profile = vm.HistoryVehicles.Single();
        var store = new HistoryStore(HistoryStore.DefaultPath);
        var before = store.LoadVisit(id, profile.Id);
        Check(vm.VisitRecoveryDetails.Contains(id.ToString("N")[..8]) && !vm.VisitRecoveryDetails.Contains("Fortgesetzt"),
            "prompt identifies last active visit without notes");
        if (skip)
        {
            vm.LanguageIndex = 1;
            Check(vm.RestoreVisitLabel == "Restore" && vm.DismissVisitLabel == "Skip", "English recovery actions");
            Execute(vm, vm.DismissVisitRecoveryCommand);
            Check(!vm.ShowVisitRecovery && vm.HistoryVehicle == null && vm.ActiveVisit.Persisted == null, "skip keeps empty workspace");
            using var other = new VisitRecovery(AppPaths.Combine("visit-recovery"));
            Check(other.FindInterrupted(store) == null, "dismissal consumes only the hint");
            vm.HistoryVehicle = profile;
            vm.SelectedSavedVisit = vm.SavedVisits.Single(v => v.Id == id);
            Execute(vm, vm.OpenSavedVisitCommand);
        }
        else
        {
            // Simulate an out-of-date profile picker without changing the saved vehicle or its visit.
            var cached = (IList<VehicleProfile>)vm.HistoryVehicles;
            cached.Remove(profile);
            Check(vm.VisitRecoveryDetails.Contains("Profil nicht verfügbar"),
                "stale picker does not invent a vehicle name for the interrupted session");
            bool dismissIgnored=false;
            void DuringRestore(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName!=nameof(vm.VisitStorageBusy) || !vm.VisitStorageBusy) return;
                vm.DismissVisitRecoveryCommand.Execute(null);
                dismissIgnored=vm.ShowVisitRecovery;
            }
            vm.PropertyChanged += DuringRestore;
            vm.RestoreVisitCommand.Execute(null);
            vm.PropertyChanged -= DuringRestore;
            WaitUntil(() => !vm.VisitStorageBusy, "stale recovery profile");
            Check(dismissIgnored,"late dismissal during restore keeps the interrupted visit available");
            Check(vm.VisitRecoveryError.Contains("Fahrzeugprofil fehlt") && vm.HistoryVehicle == null &&
                vm.ActiveVisit.Persisted == null && vm.ShowVisitRecovery, "missing profile cannot attach a visit");
            vm.HistoryRefreshCommand.Execute(null);
            Execute(vm, vm.RestoreVisitCommand);
            Check(vm.Page == 5 && !vm.ShowVisitRecovery && vm.SelectedSavedVisit?.Id == id, "restore opens reports with matching selection");
        }
        Check(vm.HistoryVehicle?.Id == profile.Id && vm.ActiveVisit.Id == id && vm.VisitNotes == "Fortgesetzt" &&
            vm.Report.HasFaultResult && vm.BatteryCurve.Count > 0 && vm.VisibleFrames.Count > 0 &&
            vm.SelectedElmPort == null && !vm.ConfirmHardware && !vm.ElmFaultConsent && !vm.ElmLiveConsent &&
            !vm.BatteryConsent && !vm.HasPendingVisitChanges && store.LoadVisit(id, profile.Id).Index == before.Index,
            "profile, evidence and revision survive either choice without approvals");
    }

    private static void Recover(MainWindow window, MainViewModel vm)
    {
        vm.HistoryVehicle = vm.HistoryVehicles.Single();
        Execute(vm, vm.RestoreVisitCommand);
        Check(!vm.ShowVisitRecovery && vm.HistoryVehicle == null && vm.Page == 5, "unassigned visit restored on confirmation");
        Check(vm.VisitNotes == "Vor Prozessabbruch" && vm.Report.HasFaultResult && !vm.ElmFaultConsent,
            "automatic commit survives abrupt exit without restoring permissions");
        var store = new HistoryStore(HistoryStore.DefaultPath);
        var id = vm.ActiveVisit.Id;
        var revision = vm.ActiveVisit.Persisted!.Revision;
        vm.VisitNotes = "Vor Prozessabbruch";
        Check(!vm.HasPendingVisitChanges, "unchanged note schedules no write");

        // Inject a rejected snapshot, then correct it after cancelling the close.
        vm.ActiveVisit.Reason = new string('x', 241);
        vm.VisitNotes = "Noch zu retten";
        window.Close();
        window.Close();
        WaitUntil(() => window.OwnedWindows.Count > 0, "failed close warning");
        Check(window.OwnedWindows.Count == 1, "repeated close shows only one discard prompt");
        Check(window.IsVisible && vm.VisitSaveWarning.Length > 0 && vm.ActiveVisit.IsDirty &&
            store.LoadVisit(id, null).Snapshot.Notes == "Vor Prozessabbruch", "failed write preserves last commit");
        window.OwnedWindows.Single().Close(false);
        WaitUntil(() => ((Avalonia.Controls.Control)window.Content!).IsEnabled, "return to editor");
        vm.ReferenceReasonText = "Korrigiert";
        WaitUntil(() => !vm.HasPendingVisitChanges, "corrected write");
        var result = store.LoadVisit(id, null);
        Check(vm.VisitSaveWarning == "" && result.Index.Revision == revision + 1 &&
            result.Snapshot.Notes == "Noch zu retten", "correction preserves edits and advances a single revision");
    }

    internal static void CheckRecoveryMarkers(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "marker-checks")).FullName;
        var store = new HistoryStore(Path.Combine(folder, "history.db"));
        var actual = store.SaveVisit(new VisitSession(profile: null) { Notes = "Offline" }.Snapshot(), 0);
        void Marker(byte[] bytes) => File.WriteAllBytes(Path.Combine(folder, $"{Guid.NewGuid():N}.run"), bytes);
        Marker([1, 2, 3]);
        Marker([.. actual.Id.ToByteArray(), .. Guid.NewGuid().ToByteArray()]);
        Marker([.. Guid.NewGuid().ToByteArray(), .. Guid.Empty.ToByteArray()]);
        using var recovery = new VisitRecovery(folder);
        Check(recovery.FindInterrupted(store) == null, "truncated, mismatched and stale markers rejected");
        Check(store.LoadVisit(actual.Id, null).Snapshot.Notes == "Offline", "rejection leaves the stored visit intact");
    }

    internal static void CheckConcurrentEdit(string root)
    {
        var store = new HistoryStore(Path.Combine(root, "overlapping-edits.db"));
        var visit = new VisitSession(profile: null) { Notes = "Erste Fassung" };
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        VisitIndex Save(VisitSnapshot snapshot, long revision)
        {
            if (revision == 0)
            {
                started.Set();
                if (!release.Wait(TimeSpan.FromSeconds(30))) throw new TimeoutException();
            }
            return store.SaveVisit(snapshot, revision);
        }

        bool dirtyAfterFirstWrite = false;
        var queue = new VisitSaveQueue(Save, saved =>
        {
            if (saved.Persisted?.Revision == 1) dirtyAfterFirstWrite = saved.IsDirty;
        });
        visit.MarkEdited();
        queue.Request(visit);
        try
        {
            WaitUntil(() => started.IsSet, "first snapshot in progress");
            foreach (string notes in new[] { "Zweite Fassung", "Letzte Fassung" })
            {
                visit.Notes = notes;
                visit.MarkEdited();
                queue.Request(visit);
            }
        }
        finally { release.Set(); }
        WaitUntil(() => queue.Completion.IsCompleted, "queued edits committed");
        queue.Completion.GetAwaiter().GetResult();
        var result = store.LoadVisit(visit.Id, null);
        Check(dirtyAfterFirstWrite && !visit.IsDirty && result.Index.Revision == 2 &&
            result.Snapshot.Notes == "Letzte Fassung", "ongoing edits coalesced without a stale clean state");
    }

    internal static void CloseAndWait(MainWindow window)
    {
        window.Close();
        WaitUntil(() => !window.IsVisible, "window close");
    }

    private static void Execute(MainViewModel vm, ICommand command)
    {
        command.Execute(null);
        WaitForStorage(vm);
    }

    private static void WaitForStorage(MainViewModel vm)
    {
        WaitUntil(() => !vm.VisitStorageBusy, "manual save or open");
        Check(vm.VisitStorageMessage.Length == 0 || vm.VisitStorageMessage.StartsWith("Bereits geöffnet"), vm.VisitStorageMessage);
    }

    internal static void WaitUntil(Func<bool> done, string detail)
    {
        var watch = Stopwatch.StartNew();
        while (!done() && watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        Dispatcher.UIThread.RunJobs();
        Check(done(), detail);
    }

    private static void Check(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException(detail);
    }
}
