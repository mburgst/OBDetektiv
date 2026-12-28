using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void InventoryAndGra(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        vm.InventoryInput=null!;
        vm.InventoryInput=vm.InventoryInput;
        vm.InventoryFileStatus("aborted");
        check(vm.InventoryInput=="" && vm.InventoryStatus.Contains("Keine ausgewertete"),
            "inventory-without-observations",vm.InventoryStatus);
        Run(vm.InventoryDemoCommand);
        var all=vm.InventoryRows.Count;
        vm.ModuleSearch="no-such-module-xyz";
        vm.ModuleSearch=vm.ModuleSearch;
        check(vm.InventoryRows.Count==0 && vm.InventoryCountText.Contains("Keine passenden"),
            "empty-inventory-filter",vm.InventoryCountText);
        vm.ModuleSearch=" 01 ";
        check(vm.InventoryRows.Count<all && vm.InventoryRows.Any(r=>r.Address=="01"),
            "module-search-trims-query",vm.InventoryCountText);
        vm.ModuleSearch=null!;
        check(vm.ModuleSearch=="" && vm.InventoryRows.Count==all,
            "clear-inventory-filter",vm.InventoryCountText);
        string previous=vm.HistoryReferenceTopic;
        vm.HistoryReferenceTopic=vm.HistoryReferenceTopics.First(t=>t!=previous);
        vm.HistoryReferenceTopic=vm.HistoryReferenceTopic;
        check(vm.HistoryResult.Contains("Diagnosefokus geändert"),"topic-invalidates-plan",vm.HistoryResult);
        foreach (int invalid in new[]{-1,vm.GraScenarios.Length,vm.GraIndex}) vm.GraIndex=invalid;
        check(vm.GraIndex==0,"ignore-invalid-gra-choice",vm.GraStatus);
        for(int i=0;i<vm.GraScenarios.Length;i++)
        {
            vm.GraIndex=i;
            Run(vm.GraSimulateCommand);
            check(vm.HasGra && vm.GraDetails.Length>0 && vm.GraEcus.Length>0 && vm.HasGraTracks==(vm.GraRows.Length>0) &&
                !vm.CanConfirmStationary, "gra-presentation-"+i,vm.GraStatus);
        }
        if (vm.HasGraTracks)
        {
            Run(vm.ShowGraCommand);
            check(vm.Page==8 && vm.MonitorRows.Length>0, "show-selected-simulation",vm.MonitorStatus);
        }
    }

    private static void IdleCommands(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        Run(vm.InspectDriverFileCommand);
        check(!vm.CanInspectDriverFile && vm.DriverFileStatus.StartsWith("Noch keine"),"no-binary-no-inspection",vm.DriverFileStatus);
        // Only a missing file and a few synthetic bytes, no driver, registry or native load.
        var fixture=Path.Combine(dir,"truncated.bin");
        vm.DriverFilePath=fixture;
        vm.DriverFilePath=fixture;
        Dispatch(()=>Run(vm.InspectDriverFileCommand));
        check(vm.DriverFileStatus.Contains("fehlt") && !vm.CanConfirmProbe,"missing-binary",vm.DriverFileStatus);
        File.WriteAllBytes(fixture,[0x4D,0x5A,0,0]);
        Dispatch(()=>Run(vm.InspectDriverFileCommand));
        check(vm.DriverFileStatus.Contains("fehlgeschlagen") && !vm.CanConfirmProbe,"truncated-binary",vm.DriverFileStatus);
        vm.DriverFilePath="bad\0path";
        Dispatch(()=>Run(vm.InspectDriverFileCommand));
        check(vm.DriverFileStatus.StartsWith("Dateiprüfung fehlgeschlagen") && vm.SelectedDriver==null,
            "invalid-static-path",vm.DriverFileStatus);
        vm.NavigationQuery = "GD101";
        var connection = vm.NavigationChoices.Single(c=>c.Index==4);
        vm.NavigationQuery = "no-such-page-xyz";
        vm.LauncherOpen=true;
        var page=vm.Page;
        Run(vm.GoNavigationCommand);
        vm.NavigationSelected=connection;
        Run(vm.GoNavigationCommand);
        check(vm.Page==page && vm.LauncherOpen, "stale-navigation-choice",vm.NavigationCount);
        vm.NavigationQuery=null!;
        foreach(var (query,elm) in new[]{("ATRV",true), ("J2534",false), ("ELM327",true), ("Spannungsverlauf",true)})
        {
            vm.LauncherOpen=true;
            vm.NavigationQuery=query;
            vm.NavigationQuery=query;
            vm.NavigationSelected=vm.NavigationChoices.First(c=>c.Index==4);
            Run(vm.GoNavigationCommand);
            check(!vm.LauncherOpen && vm.Page==4 && vm.ElmMode==elm && !vm.HardwareBusy && !vm.CanConfirmStationary,
                "connection-navigation-only-"+query,vm.NavigationCount);
        }

        vm.NavigationQuery = "GD101";
        vm.NavigationSelected = vm.NavigationChoices.Single(c => c.Index == 4);
        vm.ConnectionIndex = 0;
        Run(vm.GoNavigationCommand);
        check(vm.Page == 4 && vm.ElmMode && vm.CanFindElm, "open-adapter-by-device-name", vm.StartupText);
        Run(vm.LifecycleSuiteCommand);
        check(vm.AdapterLabText.Contains("SIMULATION") && !vm.AdapterLabText.Contains("Abweichung"),
            "lifecycle-simulation-aggregate", vm.AdapterLabText);
        vm.RequestHardwareCancellation();
        check(!vm.HardwareBusy && !vm.CanCancelHardware, "idle-cancellation", "");
        Run(vm.OpenStandLogCommand);
        Run(vm.CopySeriesCommand);
        Run(vm.LogMonitorCommand);
        Run(vm.ShowGraCommand);
        check(vm.Page==5 && vm.LogExpanded && !vm.HasLogSnapshot && vm.LogSnapshotSummary=="" && !vm.MonitorPair,
            "no-stand-data-no-copy-or-monitor",vm.LogStatus);
        vm.LogLever=vm.LogFunction=vm.LogStop=1;
        foreach(int invalid in new[]{-1,99}) vm.LogLever=vm.LogFunction=vm.LogStop=invalid;
        vm.LogConfirmed=true;
        vm.LogExpanded=false;
        check(vm.LogLever==1 && vm.LogFunction==1 && vm.LogStop==1 && !vm.LogConfirmed,
            "stand-invalid-selection-preserves-values",vm.LogStatus);
        Run(vm.ReviewLastJournalCommand);
        vm.ProbeResultPath=vm.ProbeJournalPath="";
        Run(vm.ReviewProbeEvidenceCommand);
        check(!vm.ProbeCanReviewEvidence && !vm.HasProbeJournal, "no-file-no-journal",vm.ProbeEvidenceText);
        var invalidFile=Path.Combine(dir,"empty.json");
        File.WriteAllText(invalidFile,"{}");
        vm.ProbeResultPath=invalidFile;
        vm.ProbeResultPath=invalidFile;
        Dispatch(()=>Run(vm.ReviewProbeEvidenceCommand));
        check(vm.ProbeEvidenceText.Contains("fehlgeschlagen"),"malformed-probe",vm.ProbeEvidenceText);
        vm.ProbeResultPath="";
        vm.ProbeJournalPath=invalidFile;
        vm.ProbeJournalPath=invalidFile;
        Dispatch(()=>Run(vm.ReviewProbeEvidenceCommand));
        check(vm.ProbeEvidenceText.Length>0 && !vm.CanConfirmStationary,"malformed-journal-no-permissions",vm.ProbeEvidenceText);

        vm.PlotWindowIndex=1;
        vm.SecondaryMetricIndex=2;
        foreach(int invalid in new[]{-1,999})
        {
            vm.PlotWindowIndex=invalid;
            vm.SecondaryMetricIndex=invalid;
            vm.InstrumentProfile=invalid;
        }
        check(vm.PlotWindowIndex==1 && vm.SecondaryMetricIndex==2 && vm.SecondaryMetricKey==vm.Metrics[2].Key &&
            vm.InstrumentProfile==0, "plot-settings-reject-unknown-selection",vm.SecondaryMetricKey);
        Run(vm.AnalyzeSeriesCommand);
        check(vm.SeriesStatus.Contains("Keine Aufzeichnung"),"empty-series",vm.SeriesStatus);
        Run(vm.MeasurementDemoCommand);
        vm.SeriesSpan=vm.SeriesSpan;
        vm.SeriesGap=vm.SeriesGap;
        vm.SeriesSpan=null!;
        vm.SeriesGap=null!;
        Run(vm.AnalyzeSeriesCommand);
        check(vm.SeriesSpan=="" && vm.SeriesGap=="" && vm.SeriesStatus.Contains("keine Zahl"),
            "invalid-series-parameters",vm.SeriesStatus);
        vm.SeriesGap="5";
        vm.SeriesSpan="10";
        Run(vm.AnalyzeSeriesCommand);
        check(vm.SeriesRows.Count>0 && vm.SeriesStatus.Contains("601 Rahmen"),"series-analysis-after-reentry",vm.SeriesStatus);
    }

    private static void SimulationSelections(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        Run(vm.TelemetryLabMeasurementCommand);
        check(vm.TelemetryLabStatus.Contains("bestätigen") && vm.MeasurementSource=="Keine Daten",
            "telemetry-needs-explicit-replacement",vm.TelemetryLabStatus);
        vm.TelemetryLabSelected=null;
        vm.TelemetryLabConfirmed=true;
        Run(vm.TelemetryLabDossierCommand);
        check(!vm.DossierReady && vm.TelemetryLabStatus.Contains("Szenario wählen"),
            "telemetry-needs-selection",vm.TelemetryLabStatus);
        foreach (var sample in vm.TelemetryLabScenarios.DistinctBy(x=>x.Topic))
        {
            vm.TelemetryLabSelected=sample;
            vm.TelemetryLabSelected=sample;
            check(!vm.TelemetryLabConfirmed && vm.TelemetryLabStatus==sample.Description,
                "telemetry-selection-revokes-approval-"+sample.Id,vm.TelemetryLabStatus);
            vm.TelemetryLabConfirmed=true;
            Run(vm.TelemetryLabMeasurementCommand);
            var expected=VirtualTelemetryLab.Create(sample.Id);
            check(!vm.TelemetryLabConfirmed && vm.InstrumentProfile==(sample.Topic=="coolant" ? 0 : 1) &&
                vm.Page==15 && vm.ExportWorkspace().Recording.Frames.Count==expected.Frames.Count &&
                vm.MeasurementSource.Contains(expected.Source), "telemetry-measurement-"+sample.Id,vm.TelemetryLabStatus);
            vm.TelemetryLabConfirmed=true;
            Run(vm.TelemetryLabDossierCommand);
            check(vm.Page==17 && !vm.TelemetryLabConfirmed && vm.ExportDossier().Topic==sample.Topic &&
                vm.ExportDossier().Source=="simulation","telemetry-dossier-"+sample.Id,vm.TelemetryLabStatus);
        }
        var previous=vm.ExportDossier();
        vm.TelemetryLabSelected=vm.TelemetryLabScenarios[0] with {Id="absent"};
        vm.TelemetryLabConfirmed=true;
        Run(vm.TelemetryLabDossierCommand);
        check(!vm.TelemetryLabConfirmed && ReferenceEquals(previous,vm.ExportDossier()),
            "invalid-telemetry-keeps-case",vm.TelemetryLabStatus);

        vm.VehicleLabSelectedScenario=null;
        Run(vm.VehicleLabRunCommand);
        check(vm.VehicleLabChoices.Count==0 && vm.VehicleLabSummary.Contains("Szenario"),
            "vehicle-lab-no-scenario",vm.VehicleLabSummary);
        Run(vm.VehicleLabDossierCommand);
        check(ReferenceEquals(previous,vm.ExportDossier()),"vehicle-lab-invalid-keeps-case",vm.VehicleLabSummary);
        vm.VehicleLabSelectedScenario=vm.VehicleLabScenarios.First();
        var original=vm.VehicleLabChoices;
        var choice=original.First();
        vm.VehicleLabSelectedCheck=null;
        Run(vm.VehicleLabRunCommand);
        vm.VehicleLabSelectedCheck=choice with { CheckId="other" };
        Run(vm.VehicleLabRunCommand);
        check(ReferenceEquals(original,vm.VehicleLabChoices), "vehicle-lab-refuses-stale-choice",vm.VehicleLabSummary);
        vm.VehicleLabSelectedCheck=choice;
        vm.VehicleLabReplaceConfirmed=true;
        Run(vm.VehicleLabRunCommand);
        check(!vm.VehicleLabReplaceConfirmed && vm.VehicleLabChoices.All(c=>c.CheckId!=choice.CheckId),
            "vehicle-lab-consumes-check",vm.VehicleLabSummary);
        Run(vm.VehicleLabDossierCommand);
        check(vm.VehicleLabSummary.Contains("Bestätigung") && ReferenceEquals(previous,vm.ExportDossier()),
            "vehicle-lab-requires-fresh-confirmation",vm.VehicleLabSummary);
        vm.VehicleLabReplaceConfirmed=true;
        Run(vm.VehicleLabDossierCommand);
        check(!vm.VehicleLabReplaceConfirmed && !ReferenceEquals(previous,vm.ExportDossier()) &&
            vm.ExportDossier().Source=="simulation" && vm.VehicleLabSummary.Contains("Simulierte Akte"),
            "vehicle-lab-synthetic-case",vm.VehicleLabSummary);
        Run(vm.VehicleLabResetCommand);
        check(vm.VehicleLabChoices.SequenceEqual(original) && !vm.CanConfirmStationary,
            "vehicle-lab-repeatable-reset",vm.VehicleLabSummary);
    }

    private static void DiagnosticInputs(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        vm.PlanIndex=0;
        foreach (var invalid in new[]{-1,vm.Plans.Count}) vm.PlanIndex=invalid;
        check(vm.PlanIndex==0 && vm.PlanDescription.Length>0, "plan-index-bounds",vm.PlanDescription);
        for(int op=0;op<vm.UdsOperations.Length;op++)
        {
            vm.UdsOperationIndex=op;
            foreach (var invalid in new[]{-1,vm.UdsOperations.Length}) vm.UdsOperationIndex=invalid;
            var expected = new[]{UdsReplyKind.Positive,UdsReplyKind.Negative,UdsReplyKind.Pending,UdsReplyKind.Invalid};
            for(int i=0;i<expected.Length;i++)
            {
                vm.UdsScenarioIndex=i;
                foreach (var invalid in new[]{-1,vm.UdsScenarios.Length}) vm.UdsScenarioIndex=invalid;
                Run(vm.UdsDemoCommand);
                var result=System.Text.Json.JsonSerializer.Deserialize<UdsReadResult>(vm.UdsResult,ReportJson.Options)!;
                check(result.Source=="simulation" && result.Request==vm.UdsRequestHex && vm.UdsOperationIndex==op &&
                    result.Reply.Kind==expected[i] && vm.UdsScenarioIndex==i, $"uds-lab-{op}-{i}",vm.UdsResult);
            }
        }
        vm.UdsOperationIndex=0;
        vm.UdsHex="62 F1 87 41 42 43";
        Run(vm.UdsOfflineCommand);
        check(vm.UdsResult.Contains("offline-unverified") && !vm.CanConfirmStationary,
            "offline-identity-remains-unverified",vm.UdsResult);
        vm.UdsHex="invalid";
        check(vm.UdsResult.Contains("geändert"), "edited-response-invalidates-uds",vm.UdsResult);
        Run(vm.UdsOfflineCommand);
        check(vm.UdsResult.StartsWith("Keine gültige"),"invalid-offline-response",vm.UdsResult);
        foreach (var (payload,expected) in new[]{("4300","Positive Antwort ohne DTCs"),("43010128","P0128"),("ZZ","Keine gültige")})
        {
            vm.DtcHex=payload;
            Run(vm.DecodeDtcCommand);
            check(vm.DtcResult.Contains(expected) && !vm.FaultCaseReady, "manual-dtc-"+payload,vm.DtcResult);
        }
        Run(vm.FaultCaseCurrentCommand);
        check(vm.FaultCaseStatus.Contains("Keine aktuelle") && !vm.FaultCaseReady, "manual-code-is-not-current",vm.FaultCaseStatus);
        Run(vm.SignalResetCommand);
        Run(vm.SignalAnalyzeCommand);
        check(vm.SignalResult.Length>0 && !vm.SignalResult.StartsWith("Fehler"),"manual-signal-template",vm.SignalResult);
        vm.HtmlPath=Path.Combine(dir,"signals.html");
        Run(vm.SignalHtmlCommand);
        check(File.ReadAllText(vm.HtmlPath).Contains("Tempomat") && vm.SignalResult.Contains("HTML gespeichert"),
            "manual-signal-export",vm.SignalResult);
        vm.SignalText="unbekannte Eingabe";
        Run(vm.SignalAnalyzeCommand);
        check(vm.SignalResult.StartsWith("Fehler"),"reject-malformed-signal",vm.SignalResult);

        int metric=vm.MetricIndex, interval=vm.DemoInterval;
        vm.MetricIndex=-1;
        vm.MetricIndex=vm.Metrics.Count;
        vm.DemoInterval=-1;
        vm.DemoInterval=interval;
        check(vm.MetricIndex==metric && vm.DemoInterval==interval,"invalid-plot-choices-ignored",vm.MetricKey);
        vm.TelemetryPath=Path.Combine(dir,"absent.json");
        Run(vm.LiveReplayCommand);
        foreach (var export in new[]{vm.LiveSaveCommand,vm.LiveCsvCommand})
        {
            Run(export);
            check(vm.TelemetryStatus.Contains("Keine Daten") && !File.Exists(vm.TelemetryPath) &&
                !File.Exists(Path.ChangeExtension(vm.TelemetryPath,".csv")), "no-empty-telemetry-export",vm.TelemetryStatus);
        }
        var gearbox=vm.DossierDraftGearbox;
        vm.DossierDraftGearbox=gearbox;
        vm.DossierDraftGearbox="unknown-transmission";
        vm.DossierSignalDraft=null!;
        vm.DossierSignalDraft="";
        Run(vm.DossierPreviewSignalEditCommand);
        Run(vm.DossierApplySignalEditCommand);
        check(!vm.DossierCanApplySignalEdit && !vm.DossierReady && vm.DossierDraftGearbox==gearbox &&
            vm.DossierSignalDraft=="","unavailable-editor-never-applies",vm.DossierSignalEditText);
        Run(vm.ReviewCommand);
        Run(vm.AgentTelemetryCommand);
        check(vm.ReviewText.Contains("Keine Aufzeichnung") && vm.AgentResult.Contains("Keine Aufzeichnung"),
            "no-telemetry-no-review",vm.ReviewText+vm.AgentResult);
        Run(vm.InvestigationSelectCommand);
        Run(vm.DossierAttachReferenceCommand);
        Run(vm.DossierRemoveReferenceCommand);
        Run(vm.DossierWorkspaceCommand);
        check(!vm.DossierReady && vm.DossierStatus.Contains("Keine Messwert"),"dossier-needs-workspace",vm.DossierStatus);
        Run(vm.DossierTelemetryCommand);
        check(!vm.DossierReady && vm.DossierStatus.Contains("Keine Messwerte"),"dossier-needs-recording",vm.DossierStatus);
        try { vm.ExportFaultCase(); check(false,"absent-fault-case",""); }
        catch (InvalidOperationException ex) {check(ex.Message.Contains("Auswertung"),"absent-fault-case",ex.Message);}
        vm.HistoryEntry=null;
        Run(vm.FaultCaseHistoryCommand);
        check(!vm.FaultCaseReady && vm.FaultCaseStatus.Contains("Sitzung"),"fault-case-needs-entry",vm.FaultCaseStatus);
        Run(vm.AgentHistoryCommand);
        check(vm.AgentSource.Contains("Keine gültige") && vm.AgentNext=="–","history-needs-entry",vm.AgentResult);
        vm.TelemetryPath=Save(dir,"warmup.json", VirtualTelemetryLab.Create("warmup"));
        Run(vm.LiveLoadCommand);
        vm.AgentTopic="coolant";
        vm.AgentContext="cold-start";
        Run(vm.ReviewCommand);
        Run(vm.AgentTelemetryCommand);
        check(!vm.AgentResult.StartsWith("Fehler") && vm.AgentResult.Length>0 && vm.ReviewText.Contains("simulation"),
            "offline-telemetry-review",vm.ReviewText+vm.AgentResult);
        Run(vm.DossierTelemetryCommand);
        vm.ResetWorkflow();
        check(vm.DossierReady && vm.ExportDossier() is {Topic:"coolant",Workflow:null},
            "coolant-keeps-own-workflow",vm.DossierStatus);
        vm.DossierSelected=null;
        vm.ShowOpenHypotheses=vm.ShowOpenHypotheses;
        Run(vm.DossierAnnotateCommand);
        check(vm.DossierStatus.Contains("Prüfschritt auswählen") && vm.DossierNoteText=="" &&
            vm.DossierDisposition=="reviewed","annotate-needs-step",vm.DossierStatus);
        vm.TelemetryPath=Path.Combine(dir,"synthetic-copy.json");
        Run(vm.LiveSaveCommand);
        check(Telemetry.Load(vm.TelemetryPath).Frames.Count==181 && vm.TelemetryStatus.Contains("JSON gespeichert"),
            "save-visible-recording",vm.TelemetryStatus);
        Run(vm.LiveCsvCommand);
        var csv=File.ReadAllLines(Path.ChangeExtension(vm.TelemetryPath,".csv"));
        var recording=vm.CurrentRecording!;
        check(vm.TelemetryStatus.Contains("CSV gespeichert") && csv[0]=="source;timestamp;id;unit;value;quality;receivedUtc" &&
            csv.Length==1+recording.Frames.Sum(frame=>frame.Values.Count) &&
            csv.Skip(1).All(line=>line.StartsWith("simulation;") && line.Split(';').Length==7),
            "export-csv-one-line-per-value",vm.TelemetryStatus);
        vm.TimelineModule=null!;
        vm.TimelineSource=null!;
        vm.TimelineVisit=vm.ActiveVisit.Id.ToString("N");
        check(vm.TimelineRows.Count==1, "timeline-current-import",vm.TimelineVisit);
        vm.TimelineVisit=null!;
        var current=vm.ActiveVisit;
        vm.SelectedVisit=null;
        vm.ActiveVisit=null!;
        vm.ActiveVisit=current;
        vm.SelectedVisit=new VisitSession(profile:null);
        vm.ActiveVisit=new VisitSession(new OBDetektiv.History.VehicleProfile(Guid.NewGuid().ToString("N"),
            "other", "Demo", "TDI", 2010, "unknown", DateTimeOffset.UtcNow));
        check(ReferenceEquals(vm.ActiveVisit,current), "stale-or-unrelated-visit-is-not-opened",vm.VisitHeading);
        vm.ThermostatAmbient="8";
        vm.ThermostatAmbient=vm.ThermostatAmbient;
        vm.ThermostatAmbient=null!;
        vm.ApplyDtcCheck(null);
        check(vm.ThermostatAmbient=="" && vm.ThermostatInputInfo.Length>0, "clear-manual-temperature",vm.ThermostatInputInfo);
        Run(vm.NewVisitCommand);
        vm.SelectedVisit=current;
        check(vm.CurrentRecording!=null && vm.ActiveVisit.Id==current.Id,"return-to-original-import",vm.VisitHeading);
        Run(vm.NewVisitCommand);
        Run(vm.ElmLiveSimulateCommand,"unknown-example");
        check(vm.ElmLiveStatus.Contains("SIMULATION") && vm.ElmLiveSupport.Contains("Unterstützt") &&
            vm.TelemetrySource.StartsWith("SIMULATION"),"unknown-demo-falls-back-to-simulation",vm.ElmLiveStatus);
        vm.VehicleLabel="UI synthetic lab";
        vm.VehicleYear="2010";
        Run(vm.HistoryAddVehicleCommand);
        Run(vm.HistorySaveTelemetryCommand);
        check(!vm.HistoryTelemetrySelected && vm.HistoryResult.Contains("Keine Messwerte"),
            "do-not-archive-empty-visit",vm.HistoryResult);
        vm.TelemetryPath=Path.Combine(dir,"synthetic-copy.json");
        Run(vm.LiveLoadCommand);
        Run(vm.HistorySaveTelemetryCommand);
        check(vm.HistoryTelemetrySelected,"save-manual-history-snapshot",vm.HistoryResult);
        Run(vm.AgentHistoryCommand);
        check(vm.AgentSource.StartsWith("Historisch") && vm.AgentNext.Length>0,
            "history-advice-keeps-acquisition-time",vm.AgentResult);
        vm.HistoryAfter=null;
        Run(vm.FaultCaseHistoryCommand);
        check(!vm.FaultCaseReady && vm.FaultCaseStatus.Contains("Spätere Fehlersitzung"),
            "comparison-needs-second-archived-reading",vm.FaultCaseStatus);
        Dispatch(async()=>await vm.FlushVisitsForCloseAsync());
    }

    private static void TriggerWindows(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        Run(vm.AnalyzeTriggersCommand);
        Run(vm.AnalyzeCorrelationCommand);
        check(vm.TriggerStatus.Contains("Keine Aufzeichnung") && vm.CorrelationStatus.Contains("Keine Aufzeichnung"),
            "no-trigger-or-correlation-without-data",vm.TriggerStatus);
        Run(vm.MarkTriggersCommand);
        check(vm.TriggerStatus.Contains("Zuerst") && vm.TriggerRows.Count==0, "no-markers-without-review",vm.TriggerStatus);
        foreach(int profile in new[]{0,1})
        {
            vm.RecorderProfile=profile;
            foreach(int invalid in new[]{-1,2,profile}) vm.RecorderProfile=invalid;
            Run(vm.RecorderDemoCommand);
            check(vm.RecorderProfile==profile && vm.RecorderSummary.Contains("virtuelle Auswahlen"),
                "synthetic-recorder-profile-"+profile,vm.RecorderSummary);
        }
        vm.ImportMeasurement(VirtualTelemetryLab.Create("voltage-dips"));
        vm.SeriesGap="invalid";
        Run(vm.AnalyzeCorrelationCommand);
        check(vm.CorrelationRows.Count==0 && vm.CorrelationStatus.Contains("keine Zahl"),"invalid-correlation-gap",vm.CorrelationStatus);
        vm.SeriesGap="6";
        Run(vm.AnalyzeCorrelationCommand);
        check(vm.CorrelationRows.Count>0 && vm.CorrelationStatus.Contains("181 Rahmen"),"correlate-entire-series", vm.CorrelationStatus);
        int voltage=vm.Metrics.ToList().FindIndex(p=>p.Key=="voltage");
        vm.TriggerMetric=voltage;
        foreach(var invalid in new[]{-1,vm.TriggerMetrics.Length,voltage}) vm.TriggerMetric=invalid;
        vm.TriggerThreshold="invalid";
        Run(vm.AnalyzeTriggersCommand);
        check(vm.TriggerMetric==voltage && vm.TriggerStatus.Contains("keine Zahl"),"reject-nonnumeric-trigger",vm.TriggerStatus);
        vm.TriggerThreshold="13";
        vm.TriggerHysteresis="0";
        foreach (int direction in new[]{0,1})
        {
            vm.TriggerDirection=direction;
            foreach(var invalid in new[]{-1,2,direction}) vm.TriggerDirection=invalid;
            vm.TriggerBefore="10";
            vm.TriggerAfter="10";
            Run(vm.AnalyzeTriggersCommand);
            check(vm.TriggerDirection==direction && vm.TriggerRows.Count>=4 &&
                vm.TriggerRows.Any(t=>t.Contains("Spannen erreicht")),"complete-trigger-windows-"+direction,vm.TriggerStatus);
            Run(vm.MarkTriggersCommand);
            int count=vm.MeasurementMarkerRows.Count;
            Run(vm.MarkTriggersCommand);
            check(count>=4 && vm.MeasurementMarkerRows.Count==count && vm.TriggerStatus.Contains("0 neue"),
                "deduplicate-markers-"+direction,vm.TriggerStatus);
            vm.TriggerBefore="3600";
            check(vm.TriggerRows.Count==0,"trigger-change-invalidates-"+direction, vm.TriggerStatus);
            Run(vm.AnalyzeTriggersCommand);
            check(vm.TriggerRows.Count>0 && vm.TriggerRows.All(t=>t.Contains("nicht vollständig")),
                "partial-trigger-windows-"+direction,vm.TriggerStatus);
        }
    }
}
