using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;

internal static partial class OfflineWorkflows
{
    internal static void Run(string root, Action<bool, string, string> check)
    {
        if (AppPaths.Root != root || !AppPaths.IsOverridden)
            throw new InvalidOperationException("The private UI fixture must be isolated.");
        LabFailureDisplays(check);
        DesktopBoundaries(root, check);
        foreach (var test in new Action<MainViewModel, string, Action<bool, string, string>>[] {
            Archive, Measurements, Diagnosis, Identity, Modules, StationaryLog, AdapterRecordings, Presets, Events, ManualSignals, ReferenceFiles,
            Labs, LocalRecords, Guided, CaseReferences, SelectionChanges, VisitBoundaries, ComparisonLimits, EditorBounds, SignalPhaseEdges, ShellOptions, ArchiveReferences, SignalPresentation, DisplayBoundaries, GarageFiles, ModulePresentations,
            SimulationSelections, InventoryAndGra, IdleCommands, DiagnosticInputs, TriggerWindows, VisitOverview, MonitorProfiles,
            SessionOwnership, CompletedDossier, RecoveryReadFailure, PendingCapture, IncompleteEvidence, OfflinePresentationEdges, OfflineVisitEdges,
            MissingReports, OfflineGuardCases, CruiseGuideFlows
        })
        {
            var directory = Directory.CreateDirectory(Path.Combine(root, test.Method.Name)).FullName;
            try { test(new MainViewModel(), directory, check); }
            catch (Exception ex) { check(false, test.Method.Name, ex.ToString()); }
        }
    }

    private static void Run(ICommand command, object? parameter = null) => command.Execute(parameter);

    private static void Archive(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        void Success(string label) => check(!vm.HistoryResult.StartsWith("Fehler"), label, vm.HistoryResult);
        void Refused(string label) => check(vm.HistoryResult.StartsWith("Fehler"), label, vm.HistoryResult);
        vm.VehicleLabel = "UI synthetic history";
        vm.VehicleYear = "invalid";
        Run(vm.HistoryAddVehicleCommand);
        Refused("history-invalid-year");
        vm.VehicleYear = "2010";
        Run(vm.HistoryAddVehicleCommand);
        Success("history-profile");
        var profile = vm.HistoryVehicle!;
        vm.MaintenanceText = "synthetic-private-note";
        vm.HistoryMileage = "-7";
        Run(vm.HistoryMaintenanceCommand);
        Refused("negative-mileage-refused");
        vm.HistoryMileage = "477";
        Run(vm.HistoryMaintenanceCommand);
        Success("history-maintenance");
        var note = vm.HistoryEntry!;
        Run(vm.HistoryShowCommand);
        check(vm.HistoryResult.Contains(vm.MaintenanceText), "private-note-stored", vm.HistoryResult);
        vm.HistoryOutputPath = Path.Combine(dir, "note.json");
        Run(vm.HistoryShareCommand);
        Refused("history-no-public-notes");
        check(!File.Exists(vm.HistoryOutputPath), "private-note-not-exported", "");
        Run(vm.AllCommand);
        Run(vm.HistorySaveCruiseCommand);
        Success("history-save-synthetic-cruise");
        var cruise = vm.HistoryEntry!;
        Run(vm.HistoryShareCommand);
        Success("history-share-cruise");
        var safe = File.ReadAllText(vm.HistoryOutputPath);
        check(safe.Contains("autodiag.support-summary.v1") && !safe.Contains(profile.Id)
            && !safe.Contains(profile.Label) && !safe.Contains(vm.MaintenanceText), "summary-allowlist", "");
        Run(vm.HistoryExportCommand);
        Refused("history-cannot-replace-summary");
        check(File.ReadAllText(vm.HistoryOutputPath) == safe, "summary-byte-preserved", "");
        vm.HistoryOutputPath = Path.Combine(dir, "private-cruise.json");
        Run(vm.HistoryExportCommand);
        Success("history-private-export");
        vm.HistoryKind = "cruise";
        vm.HistoryInputPath = vm.HistoryOutputPath;
        Run(vm.HistoryImportCommand);
        Success("history-private-reimport");
        vm.HistoryAfter = cruise;
        Run(vm.FaultCaseHistoryCommand);
        check(!vm.FaultCaseReady && vm.FaultCaseStatus.StartsWith("Historienübernahme fehlgeschlagen") &&
            !vm.FaultCaseStatus.Contains("Spätere Fehlersitzung auswählen"), "cruise-history-is-no-fault-case", vm.FaultCaseStatus);
        Run(vm.HistoryCompareCommand);
        Refused("history-identical-time-refused");
        vm.HistoryKind = HistoryStore.ReferenceKind;
        vm.ConfirmHistoryReference = true;
        vm.HistoryReferenceContext = "offline";
        check(!vm.ConfirmHistoryReference && vm.HistoryReferenceImport, "reference-context-revokes", "");
        Run(vm.HistoryImportCommand);
        Refused("reference-import-needs-confirmation");
        vm.HistoryKind = "faults";
        vm.HistoryCaptured = "no date";
        Run(vm.HistoryImportCommand);
        Refused("fault-import-needs-time");
        Run(vm.HistorySaveFaultCommand);
        Refused("fault-archive-no-response");
        Run(vm.HistoryRefreshCommand);
        Success("history-refresh");
        vm.HistoryEntry = cruise;
        vm.ConfirmHistoryDelete = true;
        vm.HistoryEntry = note;
        check(!vm.ConfirmHistoryDelete, "changing-selection-cancels-deletion", "");
        Run(vm.HistoryDeleteCommand);
        Refused("cannot-delete-new-selection");
        vm.BackupPath = Path.Combine(dir, "snapshot.db");
        vm.RestorePath = Path.Combine(dir, "restored.db");
        Run(vm.HistoryBackupCommand);
        Success("ui-backup");
        var bytes = File.ReadAllBytes(vm.BackupPath);
        Run(vm.HistoryBackupCommand);
        Refused("backup-no-overwrite");
        Run(vm.HistoryVerifyBackupCommand);
        check(vm.HistoryResult.Contains("integrity") && vm.HistoryResult.Contains("ok"), "backup-integrity", vm.HistoryResult);
        vm.HistoryEntry = note;
        vm.ConfirmHistoryDelete = true;
        Run(vm.HistoryDeleteCommand);
        Success("explicit-delete-once");
        check(!vm.ConfirmHistoryDelete && !vm.HistoryEntries.Any(i => i.Id == note.Id)
            && vm.HistoryEntries.Any(i => i.Id == cruise.Id), "correct-record-deleted", "");
        Run(vm.HistoryRestoreCommand);
        Success("ui-restore");
        var copy = new HistoryStore(vm.RestorePath);
        check(copy.Get(note.Id).Payload.Contains(vm.MaintenanceText), "restore-recovers-note", "");
        Run(vm.HistoryRestoreCommand);
        Refused("restore-no-overwrite");
        check(bytes.SequenceEqual(File.ReadAllBytes(vm.BackupPath)), "restore-preserves-backup", "");
        vm.BackupPath = Path.Combine(dir, "damaged.db");
        File.WriteAllText(vm.BackupPath, "synthetic");
        Run(vm.HistoryVerifyBackupCommand);
        Refused("invalid-backup-refused");
    }

    private static void Measurements(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        Run(vm.MeasurementUseRecordingCommand);
        check(vm.MeasurementRows.Count == 0, "no-invented-recording", vm.MeasurementStatus);
        Run(vm.MeasurementAddMarkerCommand);
        check(vm.MeasurementMarkerRows.Count == 0, "no-marker-without-data", "");
        Run(vm.MeasurementDemoCommand);
        vm.MeasurementZoom = 2;
        vm.MeasurementPan = 30;
        vm.MeasurementA = 18;
        vm.MeasurementB = 65;
        vm.MeasurementReference = "17";
        vm.MeasurementNote = "bad\nlabel";
        Run(vm.MeasurementAddMarkerCommand);
        check(vm.MeasurementMarkerRows.Count == 0, "reject-control-char-marker", "");
        vm.MeasurementNote = "Chase synthetic dip";
        Run(vm.MeasurementAddMarkerCommand);
        var snapshot = vm.ExportWorkspace();
        check(snapshot.Zoom == 5 && snapshot.CursorA == 18 && snapshot.CursorB == 65
            && snapshot.Markers?.Count == 1 && snapshot.ManualReference == 17, "measurement-snapshot", vm.MeasurementStatus);
        Run(vm.MeasurementClearMarkersCommand);
        check(vm.MeasurementMarkerRows.Count == 0 && snapshot.Markers?.Count == 1, "marker-snapshot-independent", "");
        vm.MeasurementReference = "garbage";
        check(vm.MeasurementRows.Count == 0, "invalid-reference-no-stale-chart", vm.MeasurementStatus);
        vm.ImportWorkspace(snapshot);
        check(vm.MeasurementRows.Count > 0 && vm.MeasurementMarkerRows.Count == 1, "workspace-restored", vm.MeasurementStatus);
        var before = ReportJson.Serialize(vm.ExportWorkspace());
        try { vm.ImportWorkspace(snapshot with { Zoom = 39 }); check(false, "bad-zoom-accepted", ""); }
        catch (InvalidDataException) { check(ReportJson.Serialize(vm.ExportWorkspace()) == before, "invalid-import-is-atomic", ""); }
        vm.AgentTopic = "coolant";
        vm.AgentContext = "cold-start";
        Run(vm.DossierWorkspaceCommand);
        check(vm.DossierReady && vm.ExportDossier().Topic == "coolant", "workspace-to-case", vm.DossierStatus);
    }

    private static void Diagnosis(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        foreach (var i in Enumerable.Range(0, vm.Scenarios.Length))
        {
            vm.ScenarioIndex = i;
            Run(vm.ResetCommand);
            Run(vm.NextCommand);
            check(vm.Progress == 1, $"demo-{i}-first-step", vm.ProgressText);
            Run(vm.AllCommand);
            Run(vm.NextCommand);
            check(vm.Progress == CruiseSession.Steps.Count, $"demo-{i}-completed", vm.ProgressText);
            Run(vm.AgentDemoCommand);
            check(!vm.AgentResult.StartsWith("Fehler"), $"demo-{i}-assessment", vm.AgentResult);
        }
        vm.ReportPath = Path.Combine(dir, "demo.json");
        Run(vm.SaveCommand);
        var old = File.ReadAllText(vm.ReportPath);
        Run(vm.ResetCommand);
        Run(vm.SaveCommand);
        check(File.ReadAllText(vm.ReportPath) == old && vm.ReportStatus.StartsWith("Fehler"), "report-overwrite-refused", "");
        Run(vm.LoadCommand);
        check(vm.Progress == 0 && vm.ReportStatus.StartsWith("Replay"), "replay-preserves-current-session", vm.ReportStatus);
        Run(vm.RefreshReportCommand);
        Run(vm.DossierDemoCommand);
        var input = vm.ExportDossier();
        Run(vm.InvestigationSelectCommand);
        vm.DossierNoteText = "Offline <mark>test</mark>";
        vm.DossierDisposition = "blocked";
        Run(vm.DossierAnnotateCommand);
        var html = vm.DossierHtml();
        check(html.Contains("&lt;mark&gt;") && !html.Contains("<mark>test"), "dossier-escape", vm.DossierStatus);
        vm.CompareDossier(input);
        check(vm.DossierDiff.Length > 0 && vm.DossierSteps.Count > 0, "dossier-diff", vm.DossierStatus);
        vm.ShowOpenHypotheses = true;
        check(vm.DossierHypotheses.Length > 0 && vm.SessionSummary.Length > 0
            && vm.ElectricalSummary.Length > 0 && vm.AcquisitionSummary.Length > 0, "case-summaries", "");
        vm.ArchiveLabel = "Test A";
        Run(vm.ArchiveCurrentCommand);
        check(vm.SignalArchiveSummary.Contains("Test A"), "archive-label", vm.SignalArchiveSummary);
        Run(vm.DossierCruiseCommand);
        check(vm.DossierSignalEditorAvailable, "manual-signal-editor", vm.DossierStatus);
        vm.DossierDraftGearbox = "automatic";
        Run(vm.DossierPreviewSignalEditCommand);
        check(vm.DossierCanApplySignalEdit, "manual-gear-preview", vm.DossierSignalEditText);
        vm.DossierSignalDraft += "invalid";
        Run(vm.DossierApplySignalEditCommand);
        check(!vm.DossierCanApplySignalEdit && vm.ExportDossier().Context != "automatic", "invalidated-draft-cannot-apply", "");
        Run(vm.DossierPreviewSignalEditCommand);
        check(!vm.DossierCanApplySignalEdit, "reject-invalid-draft", "");
        vm.DossierSignalDraft = vm.ExportDossier().Signals!;
        Run(vm.DossierPreviewSignalEditCommand);
        Run(vm.DossierApplySignalEditCommand);
        check(vm.ExportDossier().Context == "automatic" && !vm.DossierCanApplySignalEdit &&
            vm.DossierSignalEditText.StartsWith("In die Akte"), "apply-reviewed-gearbox-only-once", vm.DossierSignalEditText);
    }
}
