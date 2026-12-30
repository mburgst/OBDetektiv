// UI smoke test: opens the real main window headless (no screen, no adapter, no hardware),
// walks every tab in the simple and the expert view, in German and English, in the light and
// dark theme, and runs the offline example actions. It fails on any exception, on a binding
// error and on an empty page. Data goes to a fresh temporary folder, never to the user's data.
// Usage: dotnet run --project tests/OBDetektiv.UiSmoke -c Release [-- --shots DIR]
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

if (args is ["--visit-roundtrip", var stage, var folder])
    return VisitRestartSmoke.Run(stage, folder);

string dataRoot = Path.Combine(Path.GetTempPath(), "obdetektiv-ui-smoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dataRoot);
Environment.SetEnvironmentVariable(AppPaths.DataRootVariable, dataRoot);
string? shots = args.Length > 1 && args[0] == "--shots" ? args[1] : null;
if (shots != null) Directory.CreateDirectory(shots);

var failures = new List<string>();
int passed = 0;
void Check(bool ok, string name, string detail = "")
{
    if (ok) { passed++; Console.WriteLine($"PASS {name}"); }
    else { failures.Add($"{name} {detail}".Trim()); Console.WriteLine($"FAIL {name} {detail}".TrimEnd()); }
}

var sink = new BindingErrorSink();
try
{
    // Exercise the alternate .NET host setting in this process only. The C# suite
    // and restart processes use the default. No application runtime setting changes.
    AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(10));
    const string example = "TEST123456789ABCD";
    string mixed = new string('A', 128) + " " + new string('7', 128);
    Check(VinMask.Apply($"{mixed} [{example}] {example}") ==
        $"{mixed} [{VinMask.Placeholder}] {VinMask.Placeholder}", "bounded-vin-pattern-mixed-input");
    Check(!VinMask.Contains("X"+example) && !VinMask.Contains(example+"Y") &&
        !VinMask.Contains("A1234567890") && !VinMask.Contains(new string('A',17)),
        "bounded-vin-pattern-rejects-non-identifiers");
    Check(ElmLab.Run("echo").Passed && ElmLab.Run("invalid").Passed,"bounded-elm-response-patterns");
    var truncatedVoltage = ElmLab.Run("normal").Result with { VoltageHex = Convert.ToHexString("12.V\r>"u8) };
    try
    {
        ElmEvidence.Parse(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(truncatedVoltage, ReportJson.Options));
        Check(false, "bounded-elm-truncated-voltage");
    }
    catch (InvalidDataException ex)
    {
        Check(ex.Message.Contains("Spannungswert"), "bounded-elm-truncated-voltage", ex.Message);
    }

    // Headless startup can construct the model before Avalonia has a theme provider.
    var early = new MainViewModel { ThemeIndex = 1 };
    early.ThemeCommand.Execute(null);
    Check(Application.Current == null && early.ThemeIndex == 0, "theme-fallback-before-app-start");
    var initialChoices = early.VehicleLabChoices;
    Check(initialChoices.Count > 0 && early.VehicleLabSelectedCheck == initialChoices[0] &&
        ReferenceEquals(initialChoices, early.VehicleLabChoices), "vehicle-lab-first-use-selects-and-keeps-first-check");
    early.ReferenceScanInput = "edited before the tab opened";
    early.CandidateScanInput = "";
    early.InventoryInput = "local input";
    Check(early.ReferenceScanInput == "edited before the tab opened" && early.CandidateScanInput == "" &&
        early.InventoryInput == "local input", "initial-templates-never-overwrite-existing-input");
    early.InventoryInput = null!;
    early.ReferenceScanInput = null!;
    early.CandidateScanInput = null!;
    Check(early.InventoryInput == "" && early.ReferenceScanInput == "" && early.CandidateScanInput == "",
        "cleared-inputs-never-repopulate-from-templates");
    var scenario = early.VehicleLabSelectedScenario;
    early.VehicleLabReplaceConfirmed = true;
    early.VehicleLabSelectedScenario = null;
    early.VehicleLabRunCommand.Execute(null);
    Check(early.VehicleLabChoices.Count == 0 && early.VehicleLabSelectedCheck == null &&
        !early.VehicleLabReplaceConfirmed && early.VehicleLabSummary.Contains("Szenario auswählen"),
        "missing-scenario-clears-selection-and-consent");
    early.VehicleLabSelectedScenario = new("unknown-fixture", "unknown");
    Check(early.VehicleLabChoices.Count == 0 && early.VehicleLabSummary.Contains("Keine gültige Simulation"),
        "unknown-scenario-stays-empty");
    early.VehicleLabSelectedScenario = scenario;
    early.VehicleLabSelectedCheck = initialChoices[0] with { CheckId = "unknown-check" };
    var unchanged = early.VehicleLabChoices;
    early.VehicleLabRunCommand.Execute(null);
    Check(ReferenceEquals(unchanged, early.VehicleLabChoices) && unchanged.Count > 0,
        "stale-lab-selection-cannot-add-observation");
    early.VehicleLabResetCommand.Execute(null);
    Check(early.VehicleLabSelectedCheck == early.VehicleLabChoices[0], "reset-restores-lab-selection");
    var initialReport = early.ReportText;
    Check(ReferenceEquals(initialReport, early.ReportText), "initial-demo-report-is-stable");
    early.NextCommand.Execute(null);
    Check(early.ReportText != initialReport && early.Progress == 1, "demo-report-reflects-new-observations");
    OfflineWorkflows.StartupCleanup((ok, name) => Check(ok, name));
    OfflineWorkflows.LogUnavailable(dataRoot, (ok, name) => Check(ok, name));
    using var session = HeadlessUnitTestSession.StartNew(typeof(SmokeApp));
    session.Dispatch(() =>
    {
        Logger.Sink = sink;
        Check(AppPaths.Root == dataRoot, "data-root-isolated", AppPaths.Root);
        Check(Application.Current is App app && app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().Any(),
            "application-xaml-loads-fluent-styles");
        // Self-test: a deliberately broken binding must reach the error sink, otherwise
        // "no binding errors" at the end would prove nothing.
        var probe = new Window { DataContext = new object(), Content = new TextBlock { [!TextBlock.TextProperty] = new Avalonia.Data.Binding("DoesNotExist") } };
        probe.Show(); Pump();
        Check(sink.Errors.Count > 0, "binding-error-sink-works");
        probe.Close(); sink.Errors.Clear();
        OfflineWorkflows.StartupInput((ok, name) => Check(ok, name));
        OfflineWorkflows.EarlyNavigation((ok, name) => Check(ok, name));
        OfflineWorkflows.UnreadableHistory(dataRoot, Check);
        var desktop = new Avalonia.Controls.ApplicationLifetimes.ClassicDesktopStyleApplicationLifetime();
        App.AttachMainWindow(desktop);
        Check(desktop.MainWindow is MainWindow, "desktop-lifetime-gets-main-window");
        var window = (MainWindow)desktop.MainWindow!;
        window.Width = 1366;
        window.Height = 900;
        window.Show();
        Pump();
        var vm = (MainViewModel)window.DataContext!;
        var tabs = window.GetLogicalDescendants().OfType<TabControl>().First();
        CheckViewScopes(window, tabs, Check);
        var details = window.FindControl<DeferredPage>("OverviewDetails")!;
        Check(details.Child is { IsEffectivelyVisible: true }, "startup-overview-details-loaded");
        Check(tabs.ItemCount == MainViewModel.PageCount, "tab-count", $"{tabs.ItemCount} != {MainViewModel.PageCount}");

        var pages = tabs.Items.OfType<TabItem>().Select(t => t.Content).OfType<DeferredPage>().ToArray();
        Check(pages.Length == MainViewModel.PageCount - 1 && pages.All(p => p.Child is null), "startup-only-overview");
        Check(pages.All(p => p.Section("JumpLive")==null && p.Child==null), "section-lookup-keeps-unbuilt-pages-lazy");
        window.RevealGraModules();
        Pump();
        Check(pages.All(p => p.Child is null), "deferred-module-reveal-before-page-load-is-harmless");
        var brand = window.FindControl<DeferredPage>("BrandMark")!;
        var panels = window.GetLogicalDescendants().OfType<DeferredPage>().Except(pages.Append(details).Append(brand)).ToArray();
        Check(panels.Length == 2 && panels.All(p => p.Child is null), "startup-skips-hidden-search-and-recovery");
        vm.ToggleLauncherCommand.Execute(null); Pump();
        var search = panels.Single(p => p.Child != null);
        var input = search.GetLogicalDescendants().OfType<TextBox>().Single();
        Check(vm.NavigationChoices.Count > 0 && vm.NavigationSelected == vm.NavigationChoices[0],
            "first-search-selects-first-function");
        vm.NavigationQuery = "GD101"; Pump();
        Check(input.IsEffectivelyVisible && input.Text == "GD101" && vm.NavigationChoices.Count > 0,
            "first-search-opens-with-working-bindings");
        Check(vm.NavigationSelected == vm.NavigationChoices.FirstOrDefault() && vm.NavigationSelected?.Index == 4,
            "first-search-selects-matching-adapter");
        vm.ToggleLauncherCommand.Execute(null); Pump();
        vm.ToggleLauncherCommand.Execute(null); Pump();
        Check(input.IsEffectivelyVisible && input.Text == "GD101" && panels.Count(p => p.Child != null) == 1,
            "reopening-search-preserves-input-without-building-recovery");
        vm.NavigationQuery = "";
        vm.ToggleLauncherCommand.Execute(null); Pump();
        vm.ExpertMode = false; Pump();
        int simpleVisible = VisibleTabs(tabs);
        Check(simpleVisible == MainViewModel.PageCount - MainViewModel.ExpertPages.Count, "simple-view-tabs", simpleVisible.ToString());
        WalkTabs("simple-de", window, tabs, vm, expert: false);
        Check(pages.Count(p => p.Child != null) == simpleVisible - 1, "hidden-tabs-not-built");

        vm.NavigateCommand.Execute(MainViewModel.ExpertPages.First().ToString()); Pump();
        Check(vm.ExpertMode, "expert-page-switches-view-on");
        Check(VisibleTabs(tabs) == MainViewModel.PageCount, "expert-view-tabs", VisibleTabs(tabs).ToString());
        WalkTabs("expert-de", window, tabs, vm, expert: true);
        var originalViews = pages.Select(p => p.Child).ToArray();
        Check(originalViews.All(v => v is ScrollViewer), "expert-all-pages-built");
        foreach (var section in new[] { "JumpLive", "JumpBattery", "JumpCharts", "JumpAnalysis", "JumpThermostat",
                     "JumpFaultHistory", "JumpVehicleData", "GraModulePanel", "JumpService", "JumpTimeline", "JumpProfiles" })
            Check(pages.Count(p => p.Section(section) != null) == 1, "named-section-" + section);

        vm.ToggleExpertCommand.Execute(null); Pump();
        Check(!vm.ExpertMode && vm.Page == 0, "expert-off-returns-to-overview", $"page {vm.Page}");

        // Offline example actions: they must run without exception and leave text behind.
        foreach (var (name, command) in new (string, ICommand)[]
        {
            ("elm-live-example", vm.ElmLiveSimulateCommand), ("thermostat-ok-example", vm.ThermostatSimulateOkCommand),
            ("thermostat-open-example", vm.ThermostatSimulateOpenCommand), ("vehicle-data-example", vm.VehicleDataSimulateCommand),
            ("battery-example", vm.BatterySimulateCommand), ("history-example", vm.VehicleHistorySimulateCommand),
            ("elm-faults-example", vm.ElmSimulateCommand),
        })
        {
            try { command.Execute(null); Pump(); Check(true, name); }
            catch (Exception ex) { Check(false, name, ex.GetType().Name + ": " + ex.Message); }
        }
        try
        {
            vm.ElmLiveSimulateCommand.Execute("drive-boost-low"); Pump();
            Check(vm.Analysis.LiveFindings.Any(f => f.Area == "Ladedruck unter Last" && f.Level == OBDetektiv.Core.FindingLevel.Abnormal), "drive-example-boost-finding");
        }
        catch (Exception ex) { Check(false, "drive-example-boost-finding", ex.GetType().Name + ": " + ex.Message); }
        Check(vm.Report.PictureHasItems && vm.Report.PictureItems[0].LevelText == "auffällig" && vm.Report.PictureHeadline.StartsWith("SIMULATION"), "overview-overall-picture", vm.Report.PictureHeadline);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var liveResults = vm.Analysis.LiveFindings;
        var thermostat = vm.Analysis.ThermostatFindings;
        int liveChanges = 0, thermoChanges = 0;
        for (int i = 0; i < 50; i++)
        {
            if (!ReferenceEquals(liveResults, vm.Analysis.LiveFindings)) liveChanges++;
            if (!ReferenceEquals(thermostat, vm.Analysis.ThermostatFindings)) thermoChanges++;
            _ = vm.Analysis.LiveAnalysisLimits;
            _ = vm.Analysis.ThermostatHeadline;
            _ = vm.Report.PictureHeadline;
        }
        Console.WriteLine($"TIMING 50 binding reads {clock.Elapsed.TotalMilliseconds:F3} ms · new results {liveChanges}/{thermoChanges}");
        Check(liveChanges == 0 && thermoChanges == 0, "analysis-reused-for-same-input");
        var snapshot = vm.Analysis;
        vm.ThermostatAmbient = "3,5";
        Check(snapshot != vm.Analysis && vm.VisitInput().AmbientC == 3.5, "analysis-ambient-invalidates");
        snapshot = vm.Analysis;
        vm.VisitNotes = "Nur Notizen";
        Check(snapshot == vm.Analysis, "analysis-text-edits-reuse-results");
        vm.VisitNotes = "";
        vm.ElmFaultsSimulateCommand.Execute(null); Pump();
        Check(snapshot != vm.Analysis, "analysis-fault-revision-invalidates");
        Check(vm.Report.HasDtcChecks && vm.Report.DtcChecks.Any(c => c.Id == "drive-full-load") && vm.Report.PictureItems.Any(i => i.Title.Contains("P0100")), "fault-example-dtc-checks");
        Check(vm.Report.HasFaultResult && vm.Report.FaultCards.Count == 4 && vm.Report.FaultCards[0].Urgency == "Bald in die Werkstatt" && vm.Report.FaultHeadline.StartsWith("SIMULATION") &&
              vm.WorkshopText() is { } note && note.Contains("P0300") && note.StartsWith("SIMULATION"), "fault-cards-and-workshop-note");
        Check(vm.Analysis.LiveFindings.Any(f => f.Area.StartsWith("Verbrauch") && f.Observation.Contains("PID 5E")), "drive-example-consumption");
        vm.Page = 6; Pump();
        var jump = window.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Tag as string == "JumpThermostat");
        var liveScroll = jump is null ? null : Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(jump);
        double before = liveScroll?.Offset.Y ?? -1;
        jump?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Pump();
        Check(jump != null && liveScroll != null && liveScroll.Offset.Y > before + 100, "jump-bar-scrolls", $"{before} -> {liveScroll?.Offset.Y}");
        var offset = liveScroll!.Offset;
jump!.Tag = "UnknownSection";
jump.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
jump.Tag = "JumpThermostat";
Check(liveScroll.Offset==offset, "unknown-section-does-not-scroll");
        vm.Page = 0; Pump(); vm.Page = 6; Pump();
        Check(pages.Select(p => p.Child).SequenceEqual(originalViews) && liveScroll.Offset == offset, "keep-tab-instance-and-scroll");
        Check(vm.HasLiveTiles == (vm.VisibleFrames.Count > 0) && vm.LiveTileRows.Count == vm.LatestValues.Count, "live-tiles", vm.LiveTileRows.Count.ToString());
        vm.DtcLookup = "Thermostat"; Check(vm.DtcLookupResult.Contains("P0128"), "dtc-word-search", vm.DtcLookupResult); vm.DtcLookup = "";
        Check(vm.ServiceRows.Count == 5 && vm.GarageLines.Count >= 2 && vm.GarageServiceLines.Count >= 1, "garage-and-service-plan", vm.GarageTitle);
        vm.ServiceKm = "120000"; vm.ServiceDoneCommand.Execute(vm.ServiceRows[0]); Pump();
        Check(vm.ServiceRows[0].State == "in Ordnung" && vm.ServiceStatus.StartsWith("Wartungsplan gespeichert") && File.Exists(vm.ServicePlanPathForSmoke()), "service-done-saves", vm.ServiceStatus);
        vm.TimelineRefreshCommand.Execute(null); Pump();
        Check(vm.ServiceRows[0].LastKm == "120000", "service-plan-reload", vm.ServiceRows[0].LastKm);
        vm.ServiceRows[1].LastDate = "01.03.2026"; vm.TimelineRefreshCommand.Execute(null); Pump();
        Check(vm.ServiceRows[1].LastDate == "01.03.2026" && vm.ServiceStatus.StartsWith("Nicht gespeicherte"), "service-unsaved-edits-survive-refresh", vm.ServiceStatus);
        Check(vm.StepFaultsState.StartsWith("✓") && vm.StepReportState.StartsWith("○"), "overview-step-states", vm.StepAdapterState + " | " + vm.StepFaultsState + " | " + vm.StepLiveState);
        vm.MarkVisitReportSaved();
        Check(vm.StepReportState.StartsWith("✓ gespeichert"), "overview-report-step-done", vm.StepReportState);
        var dossier = vm.VehicleFileHtml(DateTimeOffset.Now);
        Check(dossier.Contains("<h1>Fahrzeugakte</h1>") && dossier.Contains("Wartung") && dossier.Contains("Chronik"), "vehicle-file-html", dossier.Length.ToString());
        string oldLabel = vm.VehicleLabel, oldNotes = vm.VisitNotes;
        vm.VehicleLabel = "Q5 WVWZZZ1KZ6W000001"; vm.VisitNotes = "Kaufvertrag WVWZZZ1KZ6W000001";
        Check(vm.ProfileVinHint.Length > 0 && vm.VisitVinHint.Length > 0, "vin-hint-shown", vm.ProfileVinHint);
        vm.VehicleLabel = oldLabel; vm.VisitNotes = oldNotes;
        Check(vm.ProfileVinHint.Length == 0 && vm.VisitVinHint.Length == 0, "vin-hint-cleared", vm.VisitVinHint);
        vm.ServiceSaveCommand.Execute(null); Pump();
        vm.ApplyDtcCheckCommand.Execute("drive-full-load"); Pump();
        Check(vm.Page == 6 && vm.ElmLiveDrive && vm.ElmLiveExtended && vm.ElmLiveSamples == 60, "dtc-check-sets-up-drive", $"page {vm.Page}");
        vm.ElmLiveDrive = false;
        vm.ThermostatCompareExampleCommand.Execute(null); Pump();
        Check(vm.ThermostatCompareVisible && vm.ThermostatCompareRows.Count == 6 && vm.ThermostatCompareHeadline.StartsWith("Besser"), "thermostat-compare-example", vm.ThermostatCompareHeadline);
        vm.FaultHistorySimulateCommand.Execute(null); Pump();
        Check(vm.HasFaultHistory && vm.FaultHistoryRows.Count == 3 && vm.FaultHistoryHeadline.StartsWith("SIMULATION") && vm.Report.PictureItems.Any(i => i.Title.Contains("Verlauf P0128")), "fault-history-example", vm.FaultHistoryHeadline);
        vm.DtcLookup = "P0128"; Pump();
        WalkTabs("examples-de", window, tabs, vm, expert: false);

        vm.LanguageIndex = 1; vm.ThemeIndex = 1; Pump();
        Check(vm.ShellProgress == "Demo test progress" && vm.ShellAdapter.Contains("over USB") &&
            vm.ShellAdapterHint.Contains("requires confirmation"), "english-shell-confirms-reads");
        Check(vm.NavOverview == "Overview", "language-english", vm.NavOverview);
        var shownButtons = window.GetLogicalDescendants().OfType<Button>().Select(b => b.Content?.ToString()).ToList();
        Check(shownButtons.Contains("Expert view: off"), "language-english-header-button");
        Check(window.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light, "theme-light");
        WalkTabs("simple-en-light", window, tabs, vm, expert: false);
        vm.ExpertMode = true; Pump();
        WalkTabs("expert-en-light", window, tabs, vm, expert: true);
        vm.ExpertMode = false;
        vm.LanguageIndex = 0; vm.ThemeIndex = 0; Pump();
        Check(vm.ShellProgress == "Demo-Prüffortschritt" && vm.ShellAdapter.Contains("über USB") &&
            vm.ShellAdapterHint.Contains("Bestätigung"), "german-shell-confirms-reads");
        Check(window.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark, "theme-dark");

        if (shots != null) SaveShot(window, Path.Combine(shots, "final.png"));
        vm.CycleDemo = 0;
        vm.SimulateCyclesCommand.Execute(null); Pump();
        Check(vm.NextReview is { Alternatives.Count: 2 } && vm.NextReview.Next.Contains("Definition"), "overview-set-alternatives");
        vm.CycleDemo = 2;
        vm.SimulateCyclesCommand.Execute(null); Pump();
        Check(vm.NextReview is { Alternatives.Count: 0 } && vm.NextReview.Summary.Contains("während"), "overview-set-gap");
        vm.VisitNotes = "Nur ohne Profil";
        var unassigned = vm.ActiveVisit;
        vm.DossierLoadVehicleProfilesCommand.Execute(null);
        Check(vm.HistoryVehicles.Count == 0 && vm.DossierStatus.Contains("noch kein Profil"),
            "empty-dossier-profile-picker", vm.DossierStatus);
        vm.VehicleLabel = "Profil A";
        vm.HistoryAddVehicleCommand.Execute(null); Pump();
        var profileA = vm.HistoryVehicle;
        Check(profileA != null && !vm.Report.HasFaultResult && !vm.HasVehicleData && vm.VisibleFrames.Count == 0 &&
            vm.BatteryFindings.Count == 0 && vm.VisitNotes == "", "visit-profile-isolation", vm.HistoryResult);
        vm.ElmFaultsSimulateCommand.Execute(null);
        vm.VisitNotes = "Nur A";
        var visitA = vm.ActiveVisit;
        var pathA = vm.BatteryHistoryPath();
        vm.ConnectionIndex = vm.ConnectionIndex == 0 ? 1 : 0;
        vm.Page = 4;
        vm.ElmLiveSimulateCommand.Execute("drive-boost-low");
        vm.VehicleDataSimulateCommand.Execute(null);
        Pump();
        Check(vm.Report.HasFaultResult && vm.HasVehicleData && vm.VisibleFrames.Count > 0 && !vm.ElmFaultConsent, "visit-survives-adapter-reset");
        var fullRead = ElmFaultLab.Run("multi").Result;
        var full = fullRead with { Additional = [new("07", "pending", "ok", "", null, fullRead.Report),
            new("0A", "permanent", "ok", "", null, fullRead.Report)] };
        vm.RecordVisitFaults(full);
        var old = visitA.Faults;
        vm.RecordVisitFaults(fullRead with { Additional = null });
        Check(old is { Complete: true } && ReferenceEquals(old, visitA.Faults) && vm.Report.FaultHeadline.Contains("früheren"), "visit-incomplete-retains-complete");
        vm.RecordVisitFaults(null);
        Check(old != null && ReferenceEquals(old, visitA.Faults) && vm.Report.FaultHeadline.Contains("abgebrochen"), "visit-abort-retains-faults");
        vm.VehicleLabel = "Profil B";
        vm.HistoryAddVehicleCommand.Execute(null); Pump();
        Check(vm.HistoryVehicle?.Id != profileA?.Id && !vm.Report.HasFaultResult && vm.VisitNotes == "" &&
            vm.BatteryHistoryPath() != pathA && !vm.VisitContents.Contains("✓") &&
            !OBDetektiv.Core.VisitReport.Render(vm.VisitInput()).Contains("Nur A"), "visit-b-does-not-inherit-a");
        vm.HistoryVehicle = profileA; Pump();
        Check(vm.ActiveVisit == visitA && vm.Report.HasFaultResult && vm.VisitNotes == "Nur A" && !vm.CanSaveElmFaults &&
            OBDetektiv.Core.VisitSummary.Text(vm.VisitInput()).Contains("abgebrochen"), "visit-reopen-a-without-binding");
        vm.NewVisitCommand.Execute(null); Pump();
        Check(!vm.Report.HasFaultResult && vm.VisitNotes == "" && vm.VisibleFrames.Count == 0, "visit-new-is-empty");
        vm.ActiveVisit = visitA; Pump();
        Check(vm.HasVehicleData && vm.VisitNotes == "Nur A" && vm.VisibleFrames.Count > 0, "visit-reopen-same-profile", $"{vm.ActiveVisit == visitA} · {vm.VisitNotes} · {vm.HasVehicleData} · {vm.VisibleFrames.Count} · {vm.VisitChoices.Count}");
        vm.TimelineVisit = visitA.Id.ToString("N")[..8];
        vm.TimelineModule = "Motor";
        Check(vm.TimelineRows.Count >= 2, "visit-timeline-bound-to-session");
        vm.TimelineSource = "no-such-source";
        Check(vm.TimelineRows.Count == 0, "visit-source-filter");
        vm.ClearProfileCommand.Execute(null); Pump();
        Check(vm.ActiveVisit == unassigned && vm.VisitNotes == "Nur ohne Profil", "visit-reopen-unassigned");

        // Exercise the exact route documented in both READMEs with fresh, synthetic data.
        vm.ExpertMode = false;
        vm.AttentionOnly = false;
        vm.ThemeIndex = 1;
        vm.NavigateCommand.Execute("2"); Pump();
        Check(vm.Page == 2 && !vm.ExpertMode, "readme-open-cruise");
        if (shots != null) SaveShot(window, Path.Combine(shots, "demo-1.png"));
        vm.StandHistory.Example(); Pump();
        Check(vm.StandHistory.Result?.Pair?.Signals?.Changed == 1 && !vm.ExpertMode,
            "stand-series-in-simple-view");
        if (shots != null) SaveShot(window, Path.Combine(shots, "tempomat-starts.png"));
        vm.StandHistory.Clear(); Pump();
        vm.NavigateCommand.Execute("8"); Pump();
        vm.CycleDemo = 0; Pump();
        Check(vm.Page == 8 && vm.ExpertMode, "readme-open-monitor");
        if (shots != null)
        {
            // Keep the machine-specific export path below the captured viewport.
            window.Height = 730; Pump();
            SaveShot(window, Path.Combine(shots, "demo-2.png"));
            window.Height = 900; Pump();
        }
        vm.SimulateCyclesCommand.Execute(null); Pump();
        Check(vm.MonitorPair && vm.MonitorRows.Length == 12 && vm.MonitorNext.Length > 0, "readme-set-comparison");
        if (shots != null) SaveShot(window, Path.Combine(shots, "demo-3.png"));
        vm.AttentionOnly = true; Pump();
        Check(vm.MonitorRows.Length == 1, "readme-set-only-difference");
        if (shots != null) SaveShot(window, Path.Combine(shots, "demo-4.png"));
        Check(window.StorageProvider is PickerProxy, "isolated-file-dialogs");
        OfflineWorkflows.Run(dataRoot, (ok, name, detail) => Check(ok, name, detail));
        OfflineWorkflows.FileDialogs(window, dataRoot, Check);
        VisitRestartSmoke.CloseAndWait(window);
        VisitRestartSmoke.CheckConcurrentEdit(dataRoot);
        Check(true, "visit-autosave-during-write");
        VisitRestartSmoke.CheckRecoveryMarkers(dataRoot);
        Check(true, "visit-recovery-marker-validation");
        MeasurementCaptureChecks.Verify(dataRoot, (ok, name) => Check(ok, name));
        OfflineWorkflows.WorkerResponses(dataRoot,Check);
        OfflineWorkflows.LateEvents(window,dataRoot,Check);
        OfflineWorkflows.ServiceInput(Check);
        return 0;
    }, CancellationToken.None).GetAwaiter().GetResult();
}
catch (Exception ex)
{
    failures.Add("unhandled " + ex);
    Console.WriteLine("FAIL unhandled " + ex);
}

foreach (var error in sink.Errors.Distinct().Take(20)) Console.WriteLine("FAIL binding " + error);
if (sink.Errors.Count > 0) failures.Add($"{sink.Errors.Count} binding errors");
else { passed++; Console.WriteLine("PASS no-binding-errors"); }

string[] leftovers = Directory.EnumerateFileSystemEntries(dataRoot, "*", SearchOption.AllDirectories).ToArray();
Console.WriteLine($"Temporary data folder held {leftovers.Length} entries and is removed now.");
try { Directory.Delete(dataRoot, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }

Console.WriteLine(failures.Count == 0 ? $"UI smoke: {passed} PASS" : $"UI smoke: {passed} PASS, {failures.Count} FAIL");
return failures.Count == 0 ? 0 : 1;

void Pump()
{
    for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
}

static void SaveShot(Window window, string path)
{
    using var frame = window.CaptureRenderedFrame();
    if (frame == null) return;
    using var file = File.Create(path);
#pragma warning disable CS0618 // The PNG default of the older overload is all a smoke screenshot needs.
    frame.Save(file);
#pragma warning restore CS0618
}

static int VisibleTabs(TabControl tabs) => tabs.Items.OfType<TabItem>().Count(t => t.IsVisible);

void WalkTabs(string pass, Window window, TabControl tabs, MainViewModel vm, bool expert)
{
    for (int i = 0; i < MainViewModel.PageCount; i++)
    {
        if (!expert && MainViewModel.ExpertPages.Contains(i)) continue;
        try
        {
            vm.Page = i; Pump();
            var item = (TabItem)tabs.Items[i]!;
            string header = item.Header?.ToString() ?? "";
            var texts = window.GetLogicalDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text)).Count();
            bool attached = item.Content is DeferredPage { Child: { IsEffectivelyVisible: true } } or ScrollViewer { IsEffectivelyVisible: true };
            bool ok = attached && tabs.SelectedIndex == i && header.Length > 0 && texts > 5;
            Check(ok, $"{pass}-tab{i:00}", $"selected {tabs.SelectedIndex}, header '{header}', texts {texts}");
            if (shots != null) SaveShot(window, Path.Combine(shots, $"{pass}-tab{i:00}.png"));
        }
        catch (Exception ex) { Check(false, $"{pass}-tab{i:00}", ex.GetType().Name + ": " + ex.Message); }
    }
}

static void CheckViewScopes(MainWindow window, TabControl tabs, Action<bool, string, string> check)
{
    // Loading a second instance must never redirect lookups into the first view.
    var main = NameScope.GetNameScope(window);
    check(main is not null && ReferenceEquals(main.Find("Pages"), tabs), "main-window-tab-name", "");
    var scopes = new HashSet<INameScope>(ReferenceEqualityComparer.Instance);
    if (main is not null) scopes.Add(main);
    UserControl[] views =
    [
        new GraMonitorView(), new StandSessionView(), new StandSeriesView(), new SupplyReplayView(), new VisitCheckGuideView(),
        new VisitMeasurementCaptureView(), new VisitManeuversView(), new VisitVersionsView(),
        new VisitManeuversView(), new VisitVersionsView()
    ];
    foreach (var view in views)
    {
        var scope = NameScope.GetNameScope(view);
        check(scope is not null && scopes.Add(scope) && scope.Find("Pages") is null,
            "independent-xaml-scope", view.GetType().Name);
        if (view is not (VisitManeuversView or VisitVersionsView)) continue;
        string name = view is VisitManeuversView ? "Metrics" : "ChangeRows";
        check(scope?.Find(name) is ItemsControl rows && view.GetLogicalDescendants().Contains(rows) &&
            main?.Find(name) is null, "table-belongs-to-own-view", name);
    }
}

public sealed class SmokeApp : App
{
    internal static TestPicker Picker { get; } = new();
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SmokeApp>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .With<Avalonia.Controls.Platform.IStorageProviderFactory>(Picker);
}

internal sealed class BindingErrorSink : ILogSink
{
    public List<string> Errors { get; } = [];
    public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning && area == LogArea.Binding;
    public void Log(LogEventLevel level, string area, object? source, string messageTemplate) => Add(level, area, messageTemplate, []);
    public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) =>
        Add(level, area, messageTemplate, propertyValues);
    private void Add(LogEventLevel level, string area, string template, object?[] values)
    {
        if (!IsEnabled(level, area)) return;
        string text = template;
        foreach (var value in values)
        {
            int start = text.IndexOf('{'), end = start < 0 ? -1 : text.IndexOf('}', start);
            if (end < 0) break;
            text = text[..start] + value + text[(end + 1)..];
        }
        lock (Errors) Errors.Add(text);
    }
}
