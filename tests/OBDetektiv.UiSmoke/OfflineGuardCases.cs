using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.J2534;

internal static partial class OfflineWorkflows
{
    private static void OfflineGuardCases(MainViewModel vm, string directory, Action<bool, string, string> check)
    {
        static bool Refused(Action action)
        {
            try { action(); return false; }
            catch (InvalidOperationException) { return true; }
        }

        check(MainWindow.ElmFileName("simulation") == "OBDetektiv-ELM-Simulation.json" &&
            MainWindow.ElmFileName(ElmReading.Live) == "OBDetektiv-ELM-Einzelbefund.json",
            "elm-file-name-keeps-simulation-distinct", "");
        check(Refused(() => vm.ExportWorkspace()) && Refused(() => vm.ExportMeasurement()),
            "workspace-needs-recording-and-review", vm.MeasurementSource);
        vm.HistoryVehicle = null;
        check(Refused(() => vm.ConfirmedLog()), "empty-profile-does-not-confirm-log", vm.LogStatus);

        string series = MainViewModel.FormatSeries(new("rpm", "1/min", 3, 1, null, 0, 0, null, null));
        check(series.Contains("Min —") && series.Contains("Max 0") && series.Contains("zuletzt —"),
            "partial-series-never-implies-zero", series);

        var input = DiagnosticDossier.Demo();
        var report = DiagnosticDossier.Review(input);
        var plan = MeasurementAcquisitionPlan.Review(input);
        var scan = ReferenceScans.Demo(false);
        var linked = report with { ReferenceEvidence = new(new("entry", "profile", scan),
            ReferenceScanPlan.Build(scan, "cruise", "unknown"), null) };
        check(MainViewModel.DefinitionInput(linked, null, "definitions.json") == null &&
            MainViewModel.DefinitionInput(linked, plan, " ") == null &&
            MainViewModel.DefinitionInput(linked, plan, "definitions.json") is { } ready &&
            ReferenceEquals(ready.Dossier, linked) && ReferenceEquals(ready.Plan, plan),
            "definitions-require-reference-plan-and-path", "");
        check(Refused(() => MainViewModel.RenderDossier(null, plan, null)) &&
            Refused(() => MainViewModel.RenderDossier(report, null, null)), "incomplete-dossier-export", vm.DossierStatus);
        vm.ResetDossierSignalEditor(input with { Signals = null });
        check(vm.DossierSignalDraft == "", "missing-switch-draft-does-not-reuse-input", vm.DossierSignalDraft);
        vm.DossierDefinitionPath = Path.Combine(directory, "unused.json");
        check(!vm.DossierCanCheckDefinitions, "no-definition-check-without-case", vm.DossierDefinitionStatus);
        vm.RefreshGuidedRecovery();
        check(vm.GuidedChoices.Count == 0 && vm.GuidedSelection == null && !vm.GuidedCanMerge,
            "no-guided-choice-without-current-case", vm.GuidedPlanText);
        var revision = report.EvidenceRevision;
        check(MainViewModel.MatchesCase(input, revision, input, report) &&
            !MainViewModel.MatchesCase(input, revision, input, null) &&
            !MainViewModel.MatchesCase(input, revision, input with { }, report) &&
            !MainViewModel.MatchesCase(input, "stale", input, report),
            "guided-run-requires-same-case-object-and-revision", revision);

        var draft = StandSessions.Example("A");
        check(Refused(() => MainViewModel.RequireConfirmedLog(true, null, null)) &&
            Refused(() => MainViewModel.RequireConfirmedLog(true, draft, "other")) &&
            Refused(() => MainViewModel.RequireConfirmedLog(false, draft, null)) &&
            ReferenceEquals(MainViewModel.RequireConfirmedLog(true, draft, null), draft),
            "confirmed-log-requires-draft-and-same-profile", draft.CycleId);
        var binding = new ProbeDriverBinding("fixture", "offline", new string('0', 64));
        check(!MainViewModel.MatchesProbe(null, null) && !MainViewModel.MatchesProbe(null, "fixture") &&
            MainViewModel.MatchesProbe(binding, "fixture") && !MainViewModel.MatchesProbe(binding, "other"),
            "missing-probe-never-matches-unbound-route", vm.StandHint);
        check(MainViewModel.StopHint(null, null).StartsWith("Fehlerspeicherabfrage angehalten.") &&
            MainViewModel.StopHint("Timeout", null).StartsWith("Timeout ") &&
            MainViewModel.StopHint(null, 2).StartsWith("Stopp bei Probe 2. Ursache") &&
            MainViewModel.StopHint("Timeout", 2).StartsWith("Stopp bei Probe 2. Timeout "),
            "stop-hint-keeps-probe-and-optional-detail", vm.StandHint);
        check(!MainViewModel.HasAdapterContext(false, false, null, "") &&
            MainViewModel.HasAdapterContext(true, false, null, "") &&
            MainViewModel.HasAdapterContext(false, true, null, "") &&
            MainViewModel.HasAdapterContext(false, false, "Stop", "") &&
            MainViewModel.HasAdapterContext(false, false, null, "Status"),
            "adapter-shortcut-preserves-each-existing-state", vm.StandHint);

        var incomplete = new ManeuverCaptureReview(false, "Offen", "Entwurf");
        var complete = new ManeuverCaptureReview(true, "OK", "Befund");
        check(!VisitMeasurementCapture.CanAppend(true, null) && !VisitMeasurementCapture.CanAppend(true, incomplete) &&
            !VisitMeasurementCapture.CanAppend(true, new(true, "Leer")) &&
            !VisitMeasurementCapture.CanAppend(false, complete) && VisitMeasurementCapture.CanAppend(true, complete),
            "only-complete-observation-with-note-can-append", incomplete.Summary);
        check(VisitCheckGuide.AppendNote("Alt", null) == null && VisitCheckGuide.AppendNote("Alt", "Alt") == "Alt" &&
            VisitCheckGuide.AppendNote("Alt", "Neu") == "Alt · Neu" &&
            VisitCheckGuide.AppendNote("", new string('a', 400))?.Length == 400 &&
            VisitCheckGuide.AppendNote("a", new string('b', 400)) == null,
            "observation-note-limits-and-deduplication", "");

        var fault = ElmFaultLab.Run("multi").Result;
        bool autoSave = vm.VehicleHistoryAutoSave;
        try
        {
            vm.VehicleHistoryAutoSave = true;
            var previous = vm.FaultHistoryStatus;
            vm.RememberFaults(fault, true);
            vm.RememberFaults(fault with { Report = null, CapturedUtc = null }, false);
            vm.VehicleHistoryRoot = () => Path.Combine(directory, "history");
            vm.RememberInHistory(null);
            var sample = VehicleHistoryLab.Series("stable").First();
            vm.RememberInHistory(sample);
            vm.VehicleHistoryAutoSave = false;
            vm.RememberInHistory(sample with { Source = ElmVehicleData.Source });
            check(vm.VehicleHistoryStoreFactory().Count == 0,
                "simulation-and-disabled-auto-save-keep-history-empty", vm.VehicleHistoryStatus);
            check(vm.FaultHistoryStatus == previous && !string.IsNullOrWhiteSpace(vm.VehicleHistoryStatus),
                "simulated-or-incomplete-readings-are-not-saved", vm.FaultHistoryStatus);
        }
        finally { vm.VehicleHistoryAutoSave = autoSave; }
    }
}
