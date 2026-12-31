using OBDetektiv.Core;
using OBDetektiv.History;
using OBDetektiv.J2534;
using System.Globalization;

internal static class HistoryCommands
{
    private const string CompareSyntax =
        "history compare-visit PROFILE|- VISIT_ID EARLIER LATER [--align elapsed|utc|position] [--details | --series PAGE [--paired]]";
    private const string ManeuverSyntax =
        "history compare-visit PROFILE|- VISIT_ID EARLIER LATER --maneuvers [NUMBER]";
    private const string ResourceSyntax =
        "[--minutes 1..1440|unlimited] [--available basic,extended,pressure,target,independent,context|none|all]";
    private const string SettingsSyntax = "history countercheck-settings PROFILE " + ResourceSyntax + " | --reset";
    private const string RecurrenceSyntax =
        "history visit-recurrences PROFILE|- VISIT_ID [--profile] [NUMBER " + ResourceSyntax + "]";

    private const string CaptureSyntax =
        "history visit-capture PROFILE|- VISIT_ID [--profile] NUMBER CAUSE_ID REVIEW_ID (--recording FILE | --manual FIRST SECOND CONTEXT)";

    private const string CheckSyntax =
        "history visit-check PROFILE|- VISIT_ID [--profile] NUMBER " + ResourceSyntax + " [--control FILE] CAUSE_ID REVIEW_ID supports|contradicts|inconclusive|clear [NOTE]";

    private static object Capture(HistoryStore store, List<string> args)
    {
        bool profile = args.Count > 4 && args[4] == "--profile";
        int next = profile ? 5 : 4;
        if (args.Count < next + 5) throw new ArgumentException(CaptureSyntax);
        int number = int.Parse(args[next], CultureInfo.InvariantCulture);
        var report = store.ReviewVisitManeuvers(Guid.Parse(args[3]), args[2] == "-" ? null : args[2], profile);
        if (number < 1 || number > report.Findings.Count || args[next + 2] != report.ReviewId ||
            report.Findings[number - 1].Plan.CaptureFor(args[next + 1]) is not { } plan)
            throw new InvalidOperationException("Messauftrag nicht aktuell. Bitte den Vergleich erneut öffnen.");

        var review = args[next + 3] switch
        {
            "--recording" when args.Count == next + 5 && plan.AcceptsRecording =>
                ManeuverCaptureReview.Inspect(report, number, Telemetry.Load(args[next + 4]), plan.CauseId),
            "--manual" when args.Count == next + 7 && plan.Kind != ManeuverCaptureKind.Recording =>
                ManeuverCaptureReview.Manual(plan, args[next + 4], args[next + 5], args[next + 6]),
            _ => throw new ArgumentException(CaptureSyntax)
        };
        return new { report.ReviewId, number, plan.CauseId, plan.Control, review };
    }

    private static object RecordCheck(HistoryStore store, List<string> args)
    {
        bool profile = args.Count > 4 && args[4] == "--profile";
        int next = profile ? 5 : 4;
        var resources = ReadResources(args, next + 1);
        string? control = null;
        if (args.Count > next + 2 && args[next + 1] == "--control")
        {
            control = args[next + 2];
            args.RemoveRange(next + 1, 2);
        }
        if (args.Count < next + 4 || args.Count > next + 5) throw new ArgumentException(CheckSyntax);
        int number = int.Parse(args[next], CultureInfo.InvariantCulture);
        CheckOutcome? outcome = args[next + 3] switch
        {
            "supports" => CheckOutcome.Supports,
            "contradicts" => CheckOutcome.Contradicts,
            "inconclusive" => CheckOutcome.Inconclusive,
            "clear" when args.Count == next + 4 && control == null => null,
            _ => throw new ArgumentException(CheckSyntax)
        };
        var report = store.SetManeuverCheck(Guid.Parse(args[3]), args[2] == "-" ? null : args[2], profile,
            args[next + 2], number, args[next + 1], outcome, args.ElementAtOrDefault(next + 4) ?? "",
            control: control == null ? null : Telemetry.Load(control));
        return RecurrenceReport(report, number, resources);
    }

    private static object Recurrences(HistoryStore store, List<string> args)
    {
        bool profile = args.Count > 4 && args[4] == "--profile";
        int next = profile ? 5 : 4;
        var resources = ReadResources(args, next + 1);
        if (args.Count < next || args.Count > next + 1) throw new ArgumentException(RecurrenceSyntax);
        int? number = args.Count == next ? null : int.Parse(args[next], CultureInfo.InvariantCulture);
        var report = store.ReviewVisitManeuvers(Guid.Parse(args[3]), args[2] == "-" ? null : args[2], profile);
        return RecurrenceReport(report, number, resources);
    }

    private static CountercheckResources ProfileSettings(HistoryStore store, List<string> args)
    {
        if (args.Count < 3) throw new ArgumentException(SettingsSyntax);
        var current = store.GetCountercheckResources(args[2]);
        if (args.Count == 3) return current;

        bool reset = args.Count == 4 && args[3] == "--reset";
        var updated = reset ? new CountercheckResources() : ReadResources(args, 3).Apply(current);
        if (!reset && args.Count != 3) throw new ArgumentException(SettingsSyntax);
        store.SaveCountercheckResources(args[2], updated, current);
        return updated;
    }

    private readonly record struct ResourceOverrides(int? Minutes, bool Unlimited, CountercheckSource? Available)
    {
        public CountercheckResources Apply(CountercheckResources profile) =>
            new(Unlimited ? null : Minutes ?? profile.Minutes, Available ?? profile.Available);
    }

    // Visit options follow NUMBER so a free-form decision note cannot be parsed as a preference.
    private static ResourceOverrides ReadResources(List<string> args, int index)
    {
        int? minutes = null;
        bool unlimited = false;
        CountercheckSource? available = null;
        while (index < args.Count && args[index] is "--minutes" or "--available")
        {
            if (index + 1 >= args.Count) throw new ArgumentException(ResourceSyntax);
            string value = args[index + 1];
            if (args[index] == "--minutes")
            {
                if (minutes != null || unlimited) throw new ArgumentException(ResourceSyntax);
                if (value == "unlimited") unlimited = true;
                else if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int limit)
                    && limit is >= 1 and <= CountercheckResources.MaxMinutes) minutes = limit;
                else throw new ArgumentException(ResourceSyntax);
            }
            else
            {
                if (available != null) throw new ArgumentException(ResourceSyntax);
                available = ParseSources(value);
            }
            args.RemoveRange(index, 2);
        }
        return new(minutes, unlimited, available);
    }

    private static CountercheckSource ParseSources(string value)
    {
        var sources = CountercheckSource.None;
        if (value == "none") return sources;
        if (value == "all") return CountercheckSource.All;
        foreach (var name in value.Split(','))
        {
            // TryParse also accepts arbitrary numeric bit masks, including negative values.
            if (!Enum.TryParse<CountercheckSource>(name, true, out var source) || !Enum.IsDefined(source) ||
                source is CountercheckSource.None or CountercheckSource.All || sources.HasFlag(source) ||
                name != source.ToString().ToLowerInvariant()) throw new ArgumentException(ResourceSyntax);
            sources |= source;
        }
        return sources;
    }

    private static object RecurrenceReport(ManeuverRecurrence report, int? number, ResourceOverrides resources)
    {
        if (number < 1 || number > report.Findings.Count) throw new ArgumentOutOfRangeException(nameof(number));
        var finding = number is int index ? report.Findings[index - 1] : null;
        return new
        {
            report.ReviewId, report.AcrossProfile, report.Origin, report.Source, report.Recordings, report.DetectedSources, report.Reassessment, report.OutsideWindow,
            report.UnreadableProfileVersions, report.WithoutData, report.Incompatible, report.Overlapping, ManeuverRecurrence.Limitation,
            count = report.Findings.Count, number,
            finding = finding == null ? null : finding with { Resources = resources.Apply(finding.Resources) },
            findings = number != null ? null : report.Findings.Select((f, i) => new
            {
                number = i + 1, f.MetricId, f.Label, f.Unit, f.Higher, f.Reference.FirstFrame, f.Reference.LastFrame,
                hits = f.Hits.Count, f.Assessed, f.Opposite, f.BelowThreshold, f.Notices, f.Unassessed, f.WithoutMatch,
                f.PossibleCause, f.Counterevidence, f.NextCheck, f.Recommendation,
                recordedChecks = f.Hypotheses.Count(h => h.Result != null), totalChecks = f.Hypotheses.Count,
                leadingCauses = f.Hypotheses.Where(h => h.Rank == 1).Select(h => new { h.Id, h.Title, h.Support })
            })
        };
    }

    private static object CompareVisit(HistoryStore store, List<string> args)
    {
        var basis = VisitTimeBasis.Elapsed;
        int option = args.IndexOf("--align");
        if (option >= 0)
        {
            if (option < 6 || option + 1 >= args.Count) throw new ArgumentException(CompareSyntax);
            basis = args[option + 1] switch
            {
                "elapsed" => VisitTimeBasis.Elapsed,
                "utc" => VisitTimeBasis.Utc,
                "position" => VisitTimeBasis.Position,
                _ => throw new ArgumentException(CompareSyntax)
            };
            args.RemoveRange(option, 2);
        }

        bool details = args.Count == 7 && args[6] == "--details";
        bool maneuvers = args.Count is 7 or 8 && args[6] == "--maneuvers" && option < 0;
        bool paired = args.Count == 9 && args[8] == "--paired";
        bool series = (args.Count == 8 || paired) && args[6] == "--series";
        if (!details && !series && !maneuvers && args.Count != 6) throw new ArgumentException(CompareSyntax);
        long earlier = long.Parse(args[4], CultureInfo.InvariantCulture);
        long later = long.Parse(args[5], CultureInfo.InvariantCulture);
        var comparison = store.InspectVisitVersions(Guid.Parse(args[3]), args[2] == "-" ? null : args[2], earlier, later, basis);
        if (maneuvers) return Maneuvers(comparison, earlier, later, args.ElementAtOrDefault(7));
        if (series)
        {
            int page = int.Parse(args[7], CultureInfo.InvariantCulture);
            if (paired && !comparison.Alignments.Any(a => a.Basis != VisitTimeBasis.Position))
                throw new ArgumentException("Für --paired ist ein zeitlicher Vergleich erforderlich.");
            return new { earlier, later, comparison.Alignments, series = comparison.SeriesDetails.Page(page, pairedOnly: paired) };
        }
        return new
        {
            earlier, later, comparison.Alignments, changedFields = comparison.Summary.Select(c => c.Field),
            details = details ? comparison.Summary : null
        };
    }

    private static object Maneuvers(VisitComparison comparison, long earlier, long later, string? selection)
    {
        var report = comparison.Maneuvers ?? throw new InvalidOperationException("Beide Stände brauchen eine Messreihe.");
        if (selection != null)
        {
            int number = int.Parse(selection, CultureInfo.InvariantCulture);
            if (number < 1 || number > report.Sections.Count) throw new ArgumentOutOfRangeException(nameof(number));
            return new { earlier, later, report.BeforeSource, report.AfterSource, number, section = report.Sections[number - 1] };
        }
        return new
        {
            earlier, later, report.BeforeSource, report.AfterSource, report.Compatible, report.UnknownBefore, report.UnknownAfter,
            report.Matched, report.OnlyBefore, report.OnlyAfter, report.AbnormalPairs, report.NoticeOnlyPairs,
            sections = report.Sections.Select((s, i) => new
            {
                number = i + 1, s.Paired, s.Before, s.After, s.AbnormalCount, s.NoticeCount, s.UnassessedCount
            })
        };
    }

    public static object Run(string[] args)
    {
        // Optional DB override is explicit and applies only to history commands.
        var a=args.ToList();var index=a.IndexOf("--db");string db=HistoryStore.DefaultPath;
        if(index>=0){if(index+1>=a.Count)throw new ArgumentException("--db PATH");db=a[index+1];a.RemoveRange(index,2);}
        DateTimeOffset? captured = null;
        int captureIndex = a.IndexOf("--captured");
        if (captureIndex >= 0)
        {
            if (captureIndex + 1 >= a.Count || a[1] != "import")
                throw new ArgumentException("--captured ISO nur bei history import");
            captured = HistoryStore.ParseCapture(a[captureIndex + 1]);
            a.RemoveRange(captureIndex, 2);
        }
        var store=new HistoryStore(db);
        void Count(int n){if(a.Count!=n)throw new ArgumentException("history help zeigt die Syntax.");}
        int? Km(int i)=>a.Count>i?int.Parse(a[i],CultureInfo.InvariantCulture):null;
        if (a.Count < 2 || a[1] == "help")
            return new
            {
                commands = new[]
                {
                    "history path",
                    "history backup NEW_FILE",
                    "history verify-backup FILE",
                    "history restore BACKUP NEW_DB --confirm",
                    "history vehicles",
                    "history visits PROFILE|-",
                    "history cruise-guides PROFILE",
                    "history cruise-guide PROFILE BASIS",
                    "history visit-versions PROFILE|- VISIT_ID",
                    CompareSyntax,
                    ManeuverSyntax,
                    RecurrenceSyntax, CaptureSyntax, CheckSyntax, SettingsSyntax,
                    "history visit-summary PROFILE|- VISIT_ID [REVISION]",
                    "history restore-visit PROFILE|- VISIT_ID REVISION CURRENT_REVISION --confirm",
                    "history delete-visit PROFILE|- VISIT_ID REVISION --confirm",
                    "history add-vehicle LABEL MODEL ENGINE YEAR TRANSMISSION",
                    "history bind-dossier VEHICLE_ID CASE NEW_FILE",
                    "history list VEHICLE_ID",
                    "history import VEHICLE_ID KIND FILE TITLE [KM] [--captured ISO]",
                    "history import-reference VEHICLE_ID FILE CONTEXT TITLE [KM]",
                    "history list-dossier-references VEHICLE_ID",
                    "history attach-reference CASE ENTRY_ID NEW_FILE",
                    "history module-history ENTRY_ID ENTRY_ID [ENTRY_ID ...]",
                    "history reference-plan ENTRY_ID TOPIC",
                    "history maintenance VEHICLE_ID TITLE NOTE [KM]",
                    "history show ENTRY_ID",
                    "history advise ENTRY_ID TOPIC",
                    "history compare BEFORE AFTER [METRIC]",
                    "history fault-case BEFORE AFTER",
                    "history export ENTRY_ID FILE",
                    "history share ENTRY_ID FILE",
                    "history delete ENTRY_ID --confirm",
                    "history delete-vehicle VEHICLE_ID --confirm"
                },
                option = "--db PATH",
                limitation = "Importierte OBD-Daten sind unbestätigt. Keine Fahrzeugabfrage."
            };
        switch(a[1]){
            case "backup":Count(3);return HistoryBackup.Copy(store.DatabasePath,a[2]);
            case "verify-backup":Count(3);return HistoryBackup.Verify(a[2]);
            case "restore":Count(5);if(a[4]!="--confirm")throw new ArgumentException("--confirm erforderlich; nur neue Datenbank.");return HistoryBackup.Copy(a[2],a[3]);
            case "path":Count(2);return new{path=store.DatabasePath};
            case "cruise-guides":
                Count(3);
                return store.CruiseGuides(a[2]);
            case "cruise-guide":
                Count(4);
                var savedGuide = store.LoadCruiseGuide(a[2], a[3]);
                return StandSeries.ResumeGuide(savedGuide.Info.ProfileId, savedGuide.Info.Basis, savedGuide.Snapshot, savedGuide.Answers)
                    .CompareHistory(store);
            case "visits":
                Count(3);
                return store.Visits(a[2] == "-" ? null : a[2]).Select(v => new
                    { v.Id, v.ProfileId, v.Started, v.SavedUtc, v.Revision, v.Origin, v.Display });
            case "visit-versions":
                Count(4);
                return store.VisitVersions(Guid.Parse(a[3]), a[2] == "-" ? null : a[2])
                    .Select(v => new { v.Id, v.ProfileId, v.Revision, v.SavedUtc, v.Origin, v.RestoredFrom });
            case "compare-visit": return CompareVisit(store, a);
            case "countercheck-settings": return ProfileSettings(store, a);
            case "visit-recurrences": return Recurrences(store, a);
            case "visit-capture": return Capture(store, a);
            case "visit-check": return RecordCheck(store, a);
            case "restore-visit":
                Count(7);
                if (a[6] != "--confirm") throw new ArgumentException("--confirm erforderlich");
                var restored = store.RestoreVisitVersion(Guid.Parse(a[3]), a[2] == "-" ? null : a[2],
                    long.Parse(a[4], CultureInfo.InvariantCulture), long.Parse(a[5], CultureInfo.InvariantCulture)).Index;
                return new { restored.Id, restored.ProfileId, restored.Revision, restored.SavedUtc, restored.RestoredFrom };
            case "visit-summary":
                if (a.Count != 5) Count(4);
                var saved = store.LoadVisit(Guid.Parse(a[3]), a[2] == "-" ? null : a[2],
                    a.Count == 5 ? long.Parse(a[4], CultureInfo.InvariantCulture) : null);
                var visit = saved.Snapshot;
                return new
                {
                    visit.Id, visit.ProfileId, visit.Started, visit.Origin, saved.Index.Revision, saved.Index.SavedUtc,
                    faults = visit.Faults?.Value.Describe(), frames = visit.Recording?.Value.Frames.Count,
                    vehicleData = visit.Data?.Value.Source, battery = visit.Battery?.Value.Points.Count,
                    hasNotes = visit.Notes.Length > 0, visit.LastAttempt
                };
            case "delete-visit":
                Count(6);
                if (a[5] != "--confirm") throw new ArgumentException("--confirm erforderlich");
                return new { deleted = store.DeleteVisit(Guid.Parse(a[3]), a[2] == "-" ? null : a[2],
                    long.Parse(a[4], CultureInfo.InvariantCulture)) };
            case "vehicles":Count(2);return store.Vehicles();
            case "add-vehicle":Count(7);return store.AddVehicle(a[2],a[3],a[4],int.Parse(a[5],CultureInfo.InvariantCulture),a[6]);
            case "bind-dossier":
                Count(5);
                var bound=store.BindDossierVehicle(DiagnosticDossier.Load(a[3]),a[2]);
                DiagnosticDossier.SaveNew(a[4],bound);
                return new{bound.VehicleProfileId,path=a[4],association="manual-local-profile",privacy="private-review-before-sharing"};
            case "list":Count(3);return store.Entries(a[2]);
            case "import":if(a.Count is not (6 or 7))throw new ArgumentException("history import VEHICLE_ID KIND FILE TITLE [KM] [--captured ISO]");return store.Import(a[2],a[3],a[4],a[5],Km(6),captured);
            case "import-reference":
                if(a.Count is not (6 or 7))throw new ArgumentException("history import-reference VEHICLE_ID FILE CONTEXT TITLE [KM]");
                return store.ImportReference(a[2],a[3],a[4],a[5],Km(6));
            case "module-history":return store.ReviewReferenceHistory(a.Skip(2).ToArray());
            case "reference-plan":Count(4);return store.ReviewReferencePlan(a[2],a[3]);
            case "list-dossier-references":Count(3);return store.DossierReferenceEntries(a[2]);
            case "attach-reference":
                Count(5);
                var associated=store.AttachDossierReference(DiagnosticDossier.Load(a[2]),a[3]);
                DiagnosticDossier.SaveNew(a[4],associated);
                return new{associated.VehicleProfileId,associated.ReferenceSnapshot!.EntryId,path=a[4],association="historical-unverified",privacy="private-review-before-sharing"};
            case "maintenance":if(a.Count is not (5 or 6))throw new ArgumentException("history maintenance VEHICLE_ID TITLE NOTE [KM]");return store.Maintenance(a[2],a[4],a[3],Km(5));
            case "advise":Count(4);return HistoryAdvice.Review(store,a[2],a[3]);
            case "show":Count(3);return store.Get(a[2]);
            case "fault-case":Count(4);return HistoryFaultCases.Create(store,a[2],a[3]);
            case "compare":if(a.Count is not (4 or 5))throw new ArgumentException("history compare BEFORE AFTER [METRIC]");return store.Compare(a[2],a[3],a.Count==5?a[4]:"coolant");
            case "export":Count(4);HistoryStore.WriteNew(a[3],store.Get(a[2]).Payload);return new{path=a[3],privacy="private-raw-data"};
            case "share":Count(4);HistoryStore.WriteNew(a[3],ReportJson.Serialize(store.ShareSummary(a[2])));return new{path=a[3],privacy="allowlisted-summary-review-before-sharing"};
            case "delete":Count(4);if(a[3]!="--confirm")throw new ArgumentException("--confirm erforderlich");return new{deleted=store.DeleteEntry(a[2])};
            case "delete-vehicle":Count(4);if(a[3]!="--confirm")throw new ArgumentException("--confirm erforderlich");return new{deleted=store.DeleteVehicle(a[2])};
            default:throw new ArgumentException("Unbekannter Historienbefehl.");
        }
    }
}
