using Avalonia.Media;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void ReportBoundaries(VisitReportInput input, Action<bool, string, string> check)
    {
        var due = new ServiceItem("Öl & Filter", 10000, null, null, null);
        var battery = ElmBatteryLab.Run("good").Result;
        foreach (var state in new[] { ServiceState.Overdue, ServiceState.Soon, ServiceState.Ok, ServiceState.Unknown })
        {
            var service = new ServiceDue(due, state, "Offline", null, null);
            var html = VisitReport.Render(input with { Service = [service] });
            check(html.Contains("<h2>Wartung") == (state != ServiceState.Unknown) &&
                html.Contains(System.Net.WebUtility.HtmlEncode(due.Name)) == (state is ServiceState.Overdue or ServiceState.Soon),
                "service-summary-" + state, ServicePlan.Label(state));
        }

        // A visible notice may have no specific next step. Do not invent a recommendation.
        var notice = new LiveFinding("Prüfpunkt", FindingLevel.Notice, "Hinweis", "—", "—");
        var brief = input with { Battery = battery with { Findings = [notice] } };
        var briefReport = new VisitReportViewModel(brief, new(brief, null));
        check(briefReport.PictureItems is [{ LevelText: "beobachten", Next: "" }] &&
            VisitReport.Render(brief).Contains("Batterie/Start: Hinweis"), "notice-without-follow-up", briefReport.PictureHeadline);
        var noBattery = input with { Battery = battery with { Findings = [] } };
        check(!VisitReport.Render(noBattery).Contains("<h2>Batterie- und Starttest"),
            "empty-test-has-no-battery-verdict", "");

        var codes = Enumerable.Range(300, 13).Select(i => $"P{i:0000}").ToArray();
        var crowded = input with { Faults = VisitReport.FromCodes(codes) };
        var report = new VisitReportViewModel(crowded, new(crowded, null));
        var page = VisitReport.Render(crowded);
        check(report.PictureItems.Count == 12 && report.PictureCoverage.Contains("Ein weiterer Punkt") &&
            report.FaultCards.Count == 13 && page.Contains("Weitere 7 Punkte") && codes.All(c => page.Contains(c)),
            "truncated-priorities-retain-all-codes", report.PictureCoverage);
        var longer = crowded with { Faults = VisitReport.FromCodes([..codes, "P0313"]) };
        var shorter = crowded with { Faults = VisitReport.FromCodes(codes[..7]) };
        check(new VisitReportViewModel(longer, new(longer, null)).PictureCoverage.Contains("Weitere 2 Punkte") &&
            VisitReport.Render(shorter).Contains("Ein weiterer Punkt"), "overflow-count-uses-singular-or-plural", "");
        var complete = input with { Battery = battery, Faults = VisitReport.FromCodes([]),
            Recording = ElmLiveLab.Run("thermostat-ok").Result.Recording, Data = ElmDataLab.Run("diesel").Result.Data };
        var full = new VisitReportViewModel(complete, new(complete, null));
        check(!full.PictureCoverage.Contains("Noch offen") && full.FaultHeadline.Contains("kein Code"),
            "all-areas-observed-with-positive-empty-list", full.PictureCoverage);
        var mixed = complete with { Data = ElmDataLab.Run("mil-on").Result.Data, DataMatchRecording = false };
        check(new VisitAnalysisViewModel(mixed, null).FreezeCoverage.Contains("verschiedenen Sitzungen") &&
            new VisitAnalysisViewModel(mixed with { Data = mixed.Data! with { FreezeFrameDtc = "invalid" } }, null).FreezeCoverage == "",
            "unrelated-or-invalid-freeze-frames-have-no-exposure-claim", "");
    }

    private static void DisplayBoundaries(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        check(!vm.DossierReady && !vm.DossierReferenceAvailable && vm.DossierReferenceCaption.StartsWith("Keine") &&
            vm.DossierReferenceText.StartsWith("Keine") && vm.DossierVehicleProfileText.StartsWith("Keine"),
            "absent-case-no-association",vm.DossierStatus);
        vm.RemoveWorkflow();
        check(!vm.DossierReady && vm.DossierStatus.Contains("Zuerst Akte beginnen"), "absent-case-no-workflow",vm.DossierStatus);
        try { vm.DossierHtml(); check(false,"absent-case-no-html",""); }
        catch (InvalidOperationException ex) { check(ex.Message.Contains("Akte beginnen"),"absent-case-no-html",ex.Message); }
        Run(vm.DossierLoadReferencesCommand);
        Run(vm.DossierBindVehicleCommand);
        check(!vm.DossierReady && vm.DossierReferenceChoices.Count==0 && !vm.DossierCanBindVehicle,
            "absent-case-cannot-bind-profile", vm.DossierStatus);

        vm.RecoveryEnabled = true;
        vm.RecoveryEnabled = true;
        check(vm.RecoveryStatus.Contains("wartet auf erste"), "recovery-needs-an-accepted-case", vm.RecoveryStatus);
        vm.RecoveryEnabled = false;
        var input = new VisitReportInput(DateTimeOffset.Now, "Demo", "", null, false, null, null);
        ReportBoundaries(input, check);
        var empty = new VisitAnalysisViewModel(input, null);
        var report = new VisitReportViewModel(input, empty);
        check(!report.HasDtcChecks && !report.HasFaultResult && report.FaultHeadline == "" &&
            report.FaultCards.Count == 0 && !report.PictureHasItems && report.PictureCoverage.StartsWith("Noch offen"),
            "report-without-observations",report.PictureCoverage);
        var testCodes = new[] { "P0217","P0300","P0420","P0128","P1999" };
        var faults = VisitReport.FromCodes(testCodes);
        var simulated = input with { FaultsSimulated = true, Faults = [..faults, new("Offen", false, [], "Timeout")] };
        var partial = new VisitReportViewModel(simulated, new(simulated, null));
        check(partial.FaultHeadline.StartsWith("SIMULATION") && partial.FaultHeadline.Contains("5 Code(s)") &&
            partial.FaultHeadline.Contains("unvollständig") && !partial.FaultHeadline.Contains("Gelesen "),
            "incomplete-simulation-no-invented-time", partial.FaultHeadline);
        var withoutReading = simulated with { Context = vm.ActiveVisit.Context };
        var headline = new VisitReportViewModel(withoutReading, new(withoutReading, null)).FaultHeadline;
        check(headline.StartsWith("SIMULATION") && !headline.Contains("Gelesen "),
            "context-without-reading-has-no-timestamp", headline);
        var cards = partial.FaultCards;
        IBrush[] colors = [Brushes.Crimson, Brushes.DarkOrange, Brushes.Goldenrod, Brushes.SeaGreen, Brushes.SlateGray];
        for (int i=0; i<testCodes.Length; i++)
            check(cards[i].Title.StartsWith(testCodes[i]) && cards[i].Accent == colors[i] &&
                cards[i].Urgency == DtcUrgency.Label((UrgencyLevel)i), "fault-card-"+testCodes[i], cards[i].Title);

        var snapshot = ElmDataLab.Run("mil-on").Result.Data!;
        var warmup = ElmLiveLab.Run("thermostat-ok").Result.Recording!;
        var data = input with { Data = snapshot, Recording = warmup, ScenarioCodes = Array.Empty<string>() };
        var cached = new VisitAnalysisViewModel(data, null);
        check(cached.Matches(data with { Notes = "new text", Vehicle = "Display name" }, null) &&
            cached.ThermostatAccent == Brushes.SeaGreen && cached.ThermostatMilestones.StartsWith("Warmlauf"),
            "display-edit-keeps-analysis",cached.ThermostatHeadline);
        // Keep every other acquisition identical so early returns cannot mask a stale cache.
        void Invalidated(string field, VisitReportInput change) =>
            check(!cached.Matches(change, null), "refresh-analysis-"+field, "");
        Invalidated("context", data with { Context = vm.ActiveVisit.Context });
        Invalidated("recording", data with { Recording = warmup with { } });
        Invalidated("snapshot", data with { Data = snapshot with { } });
        Invalidated("faults", data with { Faults = faults });
        Invalidated("scenario", data with { ScenarioCodes = testCodes });
        Invalidated("history", data with { History = new([],[],[],[]) });
        Invalidated("fault-history", data with { FaultHistory = new(0,true,[],[],[]) });
        Invalidated("battery", data with { Battery = VisitBattery.From(ElmBatteryLab.Run("good").Result) });
        Invalidated("ambient", data with { AmbientC = 0 });
        Invalidated("data-link", data with { DataMatchRecording = false });
        Invalidated("fault-link", data with { FaultsMatchRecording = false });
        Invalidated("import", data with { RecordingImported = true });
        Invalidated("simulated", data with { FaultsSimulated = true });
        Invalidated("engine", data with { Engine = EngineKind.Diesel });
        Invalidated("displacement", data with { DisplacementLiters = 2 });
        Invalidated("turbo", data with { Turbo = false });
        var plateau = warmup with {
            Frames = warmup.Frames.Select((frame,i) => frame with {
                Values = frame.Values.Select(v => v.Id == "coolant" ? v with { Value = Math.Min(77, 8 + i * 0.8) } : v).ToArray()
            }).ToArray()
        };
        var near = new VisitAnalysisViewModel(data with { Recording = plateau }, null);
        var hot = new VisitAnalysisViewModel(data with { Recording = ElmLiveLab.Run("overheat").Result.Recording }, null);
        check(near.ThermostatAccent == Brushes.Goldenrod && near.ThermostatHeadline != hot.ThermostatHeadline,
            "borderline-thermal-presentation", near.ThermostatHeadline);
        check(hot.ThermostatAccent == Brushes.Firebrick && hot.ThermostatRemedies[0].Contains("abstellen"),
            "stop-thermal-presentation",hot.ThermostatHeadline);
        var warning = VisitReport.Render(data with { Recording = plateau });
        check(warning.Contains("Thermostat-Prüfung</h2><p class=\"verdict warn\">") &&
            warning.Contains("Warmlauf:"), "html-agrees-with-thermal-warning", near.ThermostatHeadline);
        var unread = new VisitFaultSection("Anstehend",false,[],"Keine Antwort");
        var emptyRead = new VisitFaultSection("Bestätigt",true,[],"Keine Codes");
        foreach (var (label,sections,summary) in new (string, VisitFaultSection[], string)[] {
            ("none", [], "konnte nicht gelesen werden"),
            ("unavailable", [unread], "konnte nicht gelesen werden"),
            ("incomplete", [emptyRead,unread], "unvollständig"),
            ("empty", [emptyRead], "vorliegenden Fehlercodelisten sind keine Codes")
        })
        {
            var item = input with { Faults=sections };
            var html = System.Net.WebUtility.HtmlDecode(VisitReport.Render(item));
            check(html.Contains(summary) && html.Contains("vorliegenden Fehlercodelisten sind keine Codes") == (label=="empty"),
                "fault-summary-"+label,summary);
        }
        foreach (var scenario in new[] { "diesel","minimal","recently-cleared","mode06-fail","mil-on" })
        {
            var item = input with { Data=ElmDataLab.Run(scenario).Result.Data! };
            var analysis = new VisitAnalysisViewModel(item,null);
            var (level,verdict) = VehicleDataAnalysis.UsedCarVerdict(item.Data!);
            var accent = level switch { FindingLevel.Abnormal => Brushes.DarkOrange, FindingLevel.Notice => Brushes.Goldenrod,
                FindingLevel.Normal => Brushes.SeaGreen, _ => Brushes.SlateGray };
            var html = System.Net.WebUtility.HtmlDecode(VisitReport.Render(item));
            check(analysis.VehicleDataAccent == accent && analysis.VehicleDataVerdict == verdict &&
                html.Contains("Fahrzeugdaten Motorsteuergerät") && (scenario!="mode06-fail" || html.Contains("außerhalb")),
                "vehicle-assessment-presentation-"+scenario,verdict);
        }
        var profile = new OBDetektiv.History.VehicleProfile(Guid.NewGuid().ToString("N"),
            "UI synthetic profile", "Demo", "TDI", 2010, "unknown", DateTimeOffset.UtcNow);
        var demo = new VisitAnalysisViewModel(data, profile);
        check(!cached.Matches(data,profile) && demo.VehicleDataFindings.All(f => f.Area != "Fahrzeugprofil"),
            "simulation-no-profile-claim", demo.VehicleDataVerdict);
        var external = input with { Data = snapshot with { Source = "manual-unverified" } };
        var matched = new VisitAnalysisViewModel(external, profile);
        var unknown = new VisitAnalysisViewModel(external, profile with { Engine = "?", Model = "?" });
        check(matched.VehicleDataFindings[0] is { Area:"Fahrzeugprofil", Level:FindingLevel.Normal } &&
            unknown.VehicleDataFindings.All(f => f.Area != "Fahrzeugprofil"),
            "only-known-engine-adds-profile-comparison", matched.VehicleDataFindings[0].Area);
    }

    private static void ModulePresentations(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        foreach (var address in new[] { "03","16" })
        foreach (var scenario in new[] { "faults","identity","mismatch","supply","silent","negative" })
        {
            var report = GraDirectLab.Run(address, scenario).Report;
            vm.ShowGraDirect(report);
            var row = vm.GraFaultRows.Single();
            check(vm.GraModuleStatus.StartsWith("SIMULATION") && vm.GraModuleStatus.Contains("Offline") &&
                row.Title.StartsWith(address) && row.Next.Contains("ausgelassen") == (report.UnusedExchanges > 0) &&
                row.Detail.Contains("(abweichend)") == (scenario == "mismatch") &&
                (report.Faults != null || row.Next.StartsWith("Keine auswertbare")),
                "offline-module-"+address+"-"+scenario, row.Detail);
        }
        var modules = GraModuleFaults.Review(GraModuleFaults.Demo());
        var gateway = modules.Gateway with { State = "reference-response", Identity = null, NextCheck = "Identität offen" };
        vm.ShowGraModules(modules with { Gateway = gateway });
        check(vm.GraModuleStatus.Contains("Identität offen") && !vm.GraModuleStatus.Contains("Identität gemeldet"),
            "gateway-response-alone-has-no-identity", vm.GraModuleStatus);
        var demo = GraModuleFaults.Demo().Reference;
        var incomplete = demo with {
            Source = "manual-unverified", CaptureContext = "stationary",
            Modules = [new("19","responded","reported-absent"),new("03","responded","unknown")]
        };
        vm.ShowGraModules(GraModuleFaults.Parse(ReportJson.Serialize(incomplete)));
        check(vm.GraModuleStatus.StartsWith("Manuelle Angabe") && vm.GraModuleStatus.Contains("stationary") &&
            vm.GraModuleStatus.Contains("widersprechen") &&
            vm.GraFaultRows.Any(row => row.Title.Contains("Protokoll offen") && row.Title.Contains("Software offen") &&
                row.Title.Contains("Teilenummer offen")), "manual-module-unknown-fields",vm.GraModuleStatus);
    }
}
