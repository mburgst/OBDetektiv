using System.Globalization;
using System.Net;
using System.Text;

namespace OBDetektiv.Core;

// One self-contained HTML page per workshop visit: fault memory, live analysis, thermostat check and
// the user's notes. Contains no VIN, no raw traces and no adapter serials; review before sharing.
public sealed record VisitFaultSection(string Label, bool Read, IReadOnlyList<string> Codes, string Note);

public sealed record VisitReportInput(DateTimeOffset CreatedLocal, string Vehicle, string Notes,
    IReadOnlyList<VisitFaultSection>? Faults, bool FaultsSimulated, TelemetryRecording? Recording, double? AmbientC, VehicleDataSnapshot? Data = null, IBatteryObservation? Battery = null, VehicleHistoryResult? History = null, EngineKind Engine = EngineKind.Unknown,
    double? DisplacementLiters = null, bool? Turbo = null, FaultHistoryResult? FaultHistory = null, IReadOnlyList<ServiceDue>? Service = null,
    bool RecordingImported = false, VisitContext? Context = null, IReadOnlyList<string>? ScenarioCodes = null,
    bool FaultsMatchRecording = true, bool DataMatchRecording = true);

public static class VisitReport
{
    public const int MaxNotes = 8000, MaxVehicle = 120;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static IReadOnlyList<VisitFaultSection> FromElm(ElmFaultResult fault)
    {
        var list = new List<VisitFaultSection>
        {
            fault.Report is { } r
                ? new("Bestätigt (Mode 03)", true, r.Codes, r.Codes.Count == 0 ? "Keine bestätigten Codes." : "")
                : new("Bestätigt (Mode 03)", false, [], fault.Message)
        };
        if (fault.Report is null) return list;
        foreach (var kind in new[] { "pending", "permanent" })
        {
            var m = fault.Additional?.FirstOrDefault(m => m.Kind == kind);
            string label = kind == "pending" ? "Anstehend (Mode 07)" : "Permanent (Mode 0A)";
            list.Add(m?.Report is { } mr
                ? new(label, true, mr.Codes, mr.Codes.Count == 0 ? "Keine Codes." : "")
                : new(label, false, [], m is null ? "Keine Abfrage dokumentiert." : ElmFaults.Describe(m)));
        }
        return list;
    }

    public static IReadOnlyList<VisitFaultSection> FromCodes(IReadOnlyList<string> codes) =>
        [new("Übergebene Codes (nicht von OBDetektiv gelesen)", true, codes, codes.Count == 0 ? "Keine Codes." : "")];

    public static IReadOnlyList<string> AllCodes(IReadOnlyList<VisitFaultSection>? faults) =>
        faults is null ? [] : faults.Where(f => f.Read).SelectMany(f => f.Codes).Distinct(StringComparer.Ordinal).ToArray();

    // Independent demos and external imports have no link to the current ELM fault read.
    public static IReadOnlyList<string>? CodesForRecording(TelemetryRecording recording,
        IReadOnlyList<VisitFaultSection>? faults, bool simulated)
    {
        if (simulated || recording.Source != ElmLive.Source || faults is null || !faults.Any(f => f.Read)) return null;
        var codes = AllCodes(faults);
        return codes.Count == 0 && faults.Any(f => !f.Read) ? null : codes;
    }

    public static string Render(VisitReportInput input) => Render(input, VisitAnalysis.Evaluate(input));

    internal static string Render(VisitReportInput input, VisitAnalysis analysis)
    {
        if (input.Vehicle.Length > MaxVehicle || input.Notes.Length > MaxNotes) throw new ArgumentException("Fahrzeugtext oder Notizen zu lang.");
        var (simulated, live, thermo, dataFindings) = analysis;
        var dataVerdict = dataFindings is null
            ? (Level: FindingLevel.NotAssessable, Text: "")
            : VehicleDataAnalysis.VerdictFrom(dataFindings);

        var h = new StringBuilder();
        h.Append("<!doctype html><html lang=\"de\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">");
        h.Append("<title>").Append(E("Diagnosebericht " + input.Vehicle)).Append("</title><style>").Append(Style).Append("</style></head><body>");
        h.Append("<header><h1>Diagnosebericht</h1><p class=\"sub\">").Append(E(input.Vehicle.Length > 0 ? input.Vehicle : "Fahrzeug nicht angegeben"))
         .Append(" · ").Append(E(input.CreatedLocal.ToString("dd.MM.yyyy HH:mm", De))).Append("</p>");
        if (simulated) h.Append("<p class=\"sim\">SIMULATION · Dieser Bericht enthält erfundene Werte und sagt nichts über ein echtes Fahrzeug aus.</p>");
        if (input.Context is { } context) h.Append("<p>").Append(E(context.Summary)).Append("</p>");
        h.Append("</header>");

        // Summary
        h.Append("<section><h2>Zusammenfassung</h2><ul class=\"summary\">");
        if (input.Faults is null) h.Append(Li("na", "Fehlerspeicher wurde bei diesem Termin nicht gelesen."));
        else
        {
            var all = AllCodes(input.Faults);
            h.Append(all.Count > 0 ? Li("bad", $"Fehlerspeicher: {all.Count} Code(s) – {string.Join(", ", all.Select(c => $"{c} ({DtcUrgency.For(c).Label})"))}.")
                : input.Faults.All(x => x.Read) && input.Faults.Count > 0 ? Li("ok", "In den vorliegenden Fehlercodelisten sind keine Codes enthalten.")
                : input.Faults.Any(x => x.Read) ? Li("na", "Fehlerspeicher unvollständig. In den gelesenen Listen kein Code.")
                : Li("na", "Fehlerspeicher konnte nicht gelesen werden."));
        }
        if (dataFindings is { } df)
        {
            var bad = df.Where(x => x.Level == FindingLevel.Abnormal).Select(x => x.Area).ToArray();
            var notice = df.Where(x => x.Level == FindingLevel.Notice).Select(x => x.Area).ToArray();
            h.Append(bad.Length > 0 ? Li("bad", "Fahrzeugdaten auffällig: " + string.Join(", ", bad) + ".")
                : notice.Length > 0 ? Li("warn", "Fahrzeugdaten zu beobachten: " + string.Join(", ", notice) + ".")
                : dataVerdict.Level == FindingLevel.NotAssessable ? Li("na", "Fahrzeugdaten nicht bewertbar.")
                : Li("ok", "Fahrzeugdaten ohne Auffälligkeit."));
        }
        if (input.History is { } hist) { var hs = VehicleHistory.Summary(hist); h.Append(Li(Css(hs.Level), hs.Text)); }
        if (thermo is { } t) h.Append(Li(Css(t.Verdict), "Thermostat: " + t.Headline + "."));
        if (input.Battery is { } bt && bt.Findings.Count > 0)
            h.Append(bt.Findings.Any(x => x.Level == FindingLevel.Abnormal) ? Li("bad", "Batterie/Start auffällig: " + string.Join(", ", bt.Findings.Where(x => x.Level == FindingLevel.Abnormal).Select(x => x.Area)) + ".")
                : Li(bt.Findings.Any(x => x.Level == FindingLevel.Notice) ? "warn" : "ok", "Batterie/Start: " + string.Join("; ", bt.Findings.Select(x => x.Observation))));
        if (live is { } l)
        {
            var bad = l.Findings.Where(x => x.Level == FindingLevel.Abnormal).Select(x => x.Area).ToArray();
            var notice = l.Findings.Where(x => x.Level == FindingLevel.Notice).Select(x => x.Area).ToArray();
            h.Append(bad.Length > 0 ? Li("bad", "Live-Werte auffällig: " + string.Join(", ", bad) + ".")
                : notice.Length > 0 ? Li("warn", "Live-Werte zu beobachten: " + string.Join(", ", notice) + ".")
                : Li("ok", "Live-Werte ohne Auffälligkeit."));
        }
        else h.Append(Li("na", "Keine Live-Messung in diesem Bericht."));
        h.Append("</ul></section>");

        // What to do first: the most urgent findings of all parts, each with its next step.
        var priorities = OverallPicture.Build(input, analysis).Priorities;
        if (priorities.Count > 0)
        {
            h.Append("<section><h2>Was zuerst zu tun ist</h2><ol class=\"priorities\">");
            foreach (var item in priorities.Take(6))
                h.Append("<li class=\"").Append(Css(item.Level)).Append("\"><strong>").Append(E(item.Source + " · " + item.Topic)).Append("</strong><br>")
                 .Append(E(item.Text)).Append(item.NextStep is { Length: > 1 } next ? "<br><i>Nächster Schritt: " + E(next) + "</i>" : "").Append("</li>");
            h.Append("</ol>");
            if (priorities.Count > 6)
                h.Append("<p class=\"sub\">").Append(E(priorities.Count == 7 ? "Ein weiterer Punkt in den Abschnitten unten."
                    : $"Weitere {priorities.Count - 6} Punkte in den Abschnitten unten.")).Append("</p>");
            h.Append("</section>");
        }

        // Fault memory
        h.Append("<section><h2>Fehlerspeicher Motorsteuergerät</h2>");
        if (input.Faults is null) h.Append("<p class=\"muted\">Nicht gelesen.</p>");
        else
        {
            h.Append("<table><tr><th>Speicher</th><th>Ergebnis</th></tr>");
            foreach (var s in input.Faults)
            {
                h.Append("<tr><td>").Append(E(s.Label)).Append("</td><td>");
                if (!s.Read) h.Append("<span class=\"muted\">").Append(E(s.Note)).Append("</span>");
                else if (s.Codes.Count == 0) h.Append(E(s.Note));
                else h.Append(string.Join("<br>", s.Codes.Select(c => DtcCatalog.Describe(c) is var d ? "<strong>" + E(c) + "</strong> · " + E(d.Title) + "<br><span class=\"muted\">" + E(d.Hint) + "</span>" : "")));
                h.Append("</td></tr>");
            }
            h.Append("</table><p class=\"muted\">Nur abgasrelevante Standardcodes (SAE J1979) von 7E8. Andere Steuergeräte wie Tempomat, Lenksäule oder Bremse sind nicht enthalten. OBDetektiv löscht keine Codes.</p>");
        }
        h.Append("</section>");

        if (input.Data is { } data && dataFindings is { } dfs)
        {
            h.Append("<section><h2>Fahrzeugdaten Motorsteuergerät</h2><p class=\"verdict ").Append(Css(dataVerdict.Level)).Append("\">").Append(E(dataVerdict.Text)).Append("</p>").Append(Findings(dfs));
            var guide = ReadinessGuide.Build(data);
            h.Append("<h3>Selbsttests und Vorcheck Abgasuntersuchung</h3><p class=\"").Append(Css(guide.Level)).Append("\">").Append(E(guide.Headline)).Append("</p>");
            if (guide.Open.Count > 0)
                h.Append("<table><tr><th>Offener Selbsttest</th><th>So wird er meist fertig</th></tr>")
                 .Append(string.Concat(guide.Open.Select(o => "<tr><td>" + E(o.Monitor) + "</td><td>" + E(o.Condition) + "</td></tr>"))).Append("</table>")
                 .Append("<p><strong>Fahrprogramm:</strong></p><ol>").Append(string.Concat(guide.DrivePlan.Select(x => "<li>" + E(x) + "</li>"))).Append("</ol>");
            h.Append("<p>").Append(E(guide.Inspection)).Append("</p>").Append(List(guide.Limits, "muted"));
            var vals = data.Values.Where(v => v.Key is not ("readiness" or "ff-dtc")).ToArray();
            if (vals.Length > 0)
            {
                h.Append("<h3>Gelesene Werte</h3><table><tr><th>Wert</th><th>Ergebnis</th></tr>");
                foreach (var v in vals)
                    h.Append("<tr><td>").Append(E(v.Label)).Append("</td><td>").Append(E(v.Text ?? (v.Value is { } x ? x.ToString("0.##", De) + " " + v.Unit : "—"))).Append("</td></tr>");
                h.Append("</table>");
            }
            if (data.Tests.Count > 0)
            {
                h.Append("<h3>Bordprüfungen (Mode 06)</h3><table><tr><th>Prüfung</th><th>Wert</th><th>Grenzen</th><th>Ergebnis</th></tr>");
                foreach (var mt in data.Tests)
                    h.Append("<tr><td>").Append(E($"{mt.Name} · Test {mt.Tid}")).Append("</td><td>").Append(E(mt.Value.ToString(De))).Append("</td><td>")
                     .Append(E($"{mt.Min.ToString(De)} – {mt.Max.ToString(De)}")).Append("</td><td class=\"").Append(mt.Passed switch { true => "ok", false => "bad", _ => "na" }).Append("\">")
                     .Append(mt.Passed switch { true => "in Ordnung", false => "außerhalb", _ => "Zählerwert" }).Append("</td></tr>");
                h.Append("</table><p class=\"muted\">Rohwerte ohne Einheitenumrechnung. Bewertet wird nur, ob der Wert innerhalb der vom Steuergerät gemeldeten Grenzen liegt.</p>");
            }
            if (data.NotAnswered.Count > 0) h.Append("<p class=\"muted\">Nicht gelesen: ").Append(E(string.Join("; ", data.NotAnswered))).Append("</p>");
            h.Append("</section>");
        }

        if (input.History is { } history) h.Append(VehicleHistory.SectionHtml(history));
        if (input.FaultHistory is { Readings: >= 2 } faultHistory) h.Append(FaultHistory.SectionHtml(faultHistory));

        if (input.Service is { Count: > 0 } service) h.Append(ServiceSection(service));

        if (input.Battery is { } bat && bat.Findings.Count > 0)
            h.Append("<section><h2>Batterie- und Starttest</h2><p>").Append(E(bat.Message)).Append("</p>").Append(Findings(bat.Findings)).Append("</section>");

        if (input.Recording is { } recording && live is { } la && thermo is { } th)
        {
            double minutes = la.DurationSeconds / 60;
            h.Append("<section><h2>Live-Messung</h2><p>").Append(E($"{la.Frames} Messungen über {minutes.ToString("0.0", De)} min · Quelle: {SourceText(recording.Source)}"));
            if (input.AmbientC is { } amb) h.Append(E($" · Außentemperatur {amb.ToString("0", De)} °C"));
            h.Append("</p>").Append(Chart(recording)).Append(DriveChart(recording)).Append(Findings(la.Findings)).Append(List(la.Limits, "muted")).Append("</section>");

            h.Append("<section><h2>Thermostat-Prüfung</h2><p class=\"verdict ").Append(Css(th.Verdict)).Append("\">").Append(E(th.Headline)).Append("</p><p>").Append(E(th.Explanation)).Append("</p>");
            if (th.Milestones.Count > 0) h.Append("<p><strong>Warmlauf:</strong> ").Append(E(th.MilestoneText)).Append("</p>");
            h.Append(Findings(th.Findings)).Append("<h3>Was jetzt zu tun ist</h3>").Append(List(th.Remedies, "")).Append(List(th.Limits, "muted")).Append("</section>");
        }

        h.Append("<section><h2>Notizen</h2>");
        h.Append(input.Notes.Trim().Length > 0 ? "<p class=\"notes\">" + E(input.Notes.Trim()) + "</p>"
            : "<p class=\"muted\">Keine Notizen. Hier gehören Beobachtungen hin, zum Beispiel Tempomat-Verhalten, Anzeige im Kombiinstrument, Außentemperatur, Strecke.</p>");
        h.Append("</section>");

        h.Append("<footer>Erstellt mit OBDetektiv ").Append(E(AppVersion.Value)).Append(". Nur lesende Standarddiagnose. Befunde sind Hinweise für die nächste Prüfung, keine Bauteilaussage und keine Reparaturfreigabe. Enthält keine Fahrgestellnummer und keine Rohdaten; vor dem Weitergeben trotzdem prüfen.</footer>");
        h.Append("</body></html>");
        return h.ToString();
    }

    public static void Save(string path, VisitReportInput input)
    {
        if (!Path.GetExtension(path).Equals(".html", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("HTML-Dateiendung erforderlich.");
        OfflineEvidenceFiles.SaveHtml(path, Render(input));
    }

    // Maintenance as entered by the owner: only what is overdue or due soon, so the report stays short.
    internal static string ServiceSection(IReadOnlyList<ServiceDue> service)
    {
        var due = service.Where(d => d.State is ServiceState.Overdue or ServiceState.Soon).ToArray();
        int known = service.Count(d => d.State != ServiceState.Unknown);
        if (due.Length == 0 && known == 0) return "";
        var h = new StringBuilder("<section><h2>Wartung</h2>");
        if (due.Length == 0) h.Append("<p>Nichts überfällig oder bald fällig (").Append(known).Append(" von ").Append(service.Count).Append(" Einträgen bewertet).</p>");
        else
        {
            h.Append("<ul>");
            foreach (var d in due)
                h.Append("<li class=\"").Append(d.State == ServiceState.Overdue ? "bad" : "warn").Append("\">").Append(E(d.Item.Name + ": " + ServicePlan.Label(d.State) + ", " + d.Text)).Append("</li>");
            h.Append("</ul>");
        }
        h.Append("<p class=\"muted\">Nach den Intervallen im Wartungsplan von OBDetektiv; das sind Einträge des Halters, keine Herstellerangaben.</p></section>");
        return h.ToString();
    }

    internal static string E(string s) => WebUtility.HtmlEncode(VinMask.Apply(s));
    private static string Li(string cls, string text) => $"<li class=\"{cls}\">{E(text)}</li>";
    private static string List(IEnumerable<string> items, string cls) =>
        "<ul class=\"" + cls + "\">" + string.Concat(items.Select(i => "<li>" + E(i) + "</li>")) + "</ul>";
    private static string Css(ThermostatVerdict v) => v switch
    {
        ThermostatVerdict.NoFinding => "ok",
        ThermostatVerdict.Borderline => "warn",
        ThermostatVerdict.NotAssessable => "na",
        _ => "bad"
    };
    internal static string Css(FindingLevel l) => l switch { FindingLevel.Normal => "ok", FindingLevel.Notice => "warn", FindingLevel.Abnormal => "bad", _ => "na" };
    private static string SourceText(string source) => source switch
    {
        ElmLive.Source => "Fahrzeug über ELM327 (experimentell)",
        ElmLive.SimulationSource or "simulation" => "Simulation",
        ExternalMeasurements.Source => "importierte CSV, nicht geprüft",
        _ => "Standard-OBD (experimentell)"
    };

    internal static string Findings(IEnumerable<LiveFinding> findings)
    {
        var b = new StringBuilder("<table class=\"findings\"><tr><th>Bereich</th><th>Bewertung</th><th>Beobachtung und Bedeutung</th><th>Nächster Schritt</th></tr>");
        foreach (var f in findings)
            b.Append("<tr><td>").Append(E(f.Area)).Append("</td><td class=\"").Append(Css(f.Level)).Append("\">").Append(E(f.LevelText))
             .Append("</td><td>").Append(E(f.Observation)).Append("<br><span class=\"muted\">").Append(E(f.Meaning)).Append("</span></td><td>")
             .Append(E(f.NextStep)).Append("</td></tr>");
        return b.Append("</table>").ToString();
    }

    // Coolant (left axis) and engine speed (right axis) over time; gaps stay gaps.
    // For drives: coolant on a zoomed scale next to the speed, so a drop at motorway speed (heat lost
    // through the radiator) stands out. Empty when the recording has no driving part.
    internal static bool ValidAxis(double steps) => steps is > 0 and <= 32;

    public static string DriveChart(TelemetryRecording r)
    {
        static double? V(TelemetryFrame f, string k) => f.Values.FirstOrDefault(x => x.Id == k)?.Value;
        var speeds = r.Frames.Select(f => V(f, "speed")).OfType<double>().ToArray();
        var cool = r.Frames.Select(f => V(f, "coolant")).OfType<double>().ToArray();
        if (r.Frames.Count < 2 || speeds.Count(v => v >= 5) < 5 || cool.Length < 2) return "";
        double cMin = Math.Floor((cool.Min() - 5) / 10) * 10, cMax = Math.Ceiling((cool.Max() + 5) / 10) * 10;
        if (cMax - cMin < 30) { double mid = (cMax + cMin) / 2; cMin = Math.Floor((mid - 15) / 10) * 10; cMax = cMin + 30; }
        double top = Math.Max(60, speeds.Max()), sStep = top <= 80 ? 20 : top <= 160 ? 40 : 50, sMax = Math.Ceiling(top / sStep) * sStep;
        // Imported measurements can be finite but outside any useful plot scale. Bound the SVG work
        // independently of input magnitude and avoid incrementing a floating point value indefinitely.
        double coolantSteps = (cMax - cMin) / 10, speedSteps = sMax / sStep;
        if (!ValidAxis(coolantSteps) || !ValidAxis(speedSteps)) return "";
        const int W = 820, H = 220, L = 46, R = 52, T = 14, B = 30;
        var t0 = r.Frames[0].CapturedAt;
        double span = Math.Max(1.0 / 60, (r.Frames[^1].CapturedAt - t0).TotalMinutes);
        string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
        string Y(double frac) => F(T + (1 - frac) * (H - T - B));
        string Path(string key, double min, double max)
        {
            var sb = new StringBuilder(); bool pen = false;
            foreach (var f in r.Frames)
            {
                if (V(f, key) is not double d) { pen = false; continue; }
                double x = L + (f.CapturedAt - t0).TotalMinutes / span * (W - L - R);
                sb.Append(pen ? " L" : " M").Append(F(x)).Append(' ').Append(Y((Math.Clamp(d, min, max) - min) / (max - min)));
                pen = true;
            }
            return sb.ToString();
        }
        var s = new StringBuilder($"<h3>Kühlmittel und Geschwindigkeit</h3><svg viewBox=\"0 0 {W} {H}\" role=\"img\" aria-label=\"Kühlmittel und Geschwindigkeit über die Zeit\">");
        for (int i = 0; i <= coolantSteps; i++)
        {
            double c = cMin + i * 10;
            s.Append($"<line x1=\"{L}\" x2=\"{W - R}\" y1=\"{Y((c - cMin) / (cMax - cMin))}\" y2=\"{Y((c - cMin) / (cMax - cMin))}\" class=\"grid\"/><text x=\"{L - 6}\" y=\"{Y((c - cMin) / (cMax - cMin))}\" class=\"axl\">{c.ToString("0", De)} °C</text>");
        }
        for (int i = 0; i <= speedSteps; i++)
        {
            double v = i * sStep;
            s.Append($"<text x=\"{W - R + 6}\" y=\"{Y(v / sMax)}\" class=\"axr\">{v.ToString("0", De)}</text>");
        }
        double bandLo = Math.Max(cMin, 80), bandHi = Math.Min(cMax, 90);
        if (bandHi > bandLo)
            s.Append($"<rect x=\"{L}\" y=\"{Y((bandHi - cMin) / (cMax - cMin))}\" width=\"{W - L - R}\" height=\"{F((bandHi - bandLo) / (cMax - cMin) * (H - T - B))}\" class=\"band\"/>");
        s.Append($"<path d=\"{Path("speed", 0, sMax)}\" class=\"spd\"/><path d=\"{Path("coolant", cMin, cMax)}\" class=\"cool\"/>");
        string end = span < 1 ? (span * 60).ToString("0", De) + " s" : span.ToString("0", De) + " min";
        s.Append($"<text x=\"{L}\" y=\"{H - 8}\" class=\"axb\">0</text><text x=\"{W - R}\" y=\"{H - 8}\" class=\"axe\">{end}</text>");
        s.Append("</svg><p class=\"legend\"><span class=\"k cool\"></span>Kühlmittel °C (links, vergrößert) <span class=\"k spd\"></span>Geschwindigkeit km/h (rechts) <span class=\"k band\"></span>80–90 °C</p>");
        return s.ToString();
    }

    internal static string Chart(TelemetryRecording r)
    {
        const int W = 820, H = 240, L = 46, R = 52, T = 14, B = 30;
        var t0 = r.Frames[0].CapturedAt;
        double span = Math.Max(1, (r.Frames[^1].CapturedAt - t0).TotalMinutes);
        string Path(string key, double min, double max)
        {
            var sb = new StringBuilder(); bool pen = false;
            foreach (var f in r.Frames)
            {
                var v = f.Values.SingleOrDefault(x => x.Id == key)?.Value;
                if (v is not double d) { pen = false; continue; }
                double x = L + (f.CapturedAt - t0).TotalMinutes / span * (W - L - R);
                double y = T + (1 - (Math.Clamp(d, min, max) - min) / (max - min)) * (H - T - B);
                sb.Append(pen ? " L" : " M").Append(x.ToString("0.0", CultureInfo.InvariantCulture)).Append(' ').Append(y.ToString("0.0", CultureInfo.InvariantCulture));
                pen = true;
            }
            return sb.ToString();
        }
        string Y(double frac) => (T + (1 - frac) * (H - T - B)).ToString("0.0", CultureInfo.InvariantCulture);
        var s = new StringBuilder($"<svg viewBox=\"0 0 {W} {H}\" role=\"img\" aria-label=\"Kühlmittel und Drehzahl über die Zeit\">");
        foreach (var c in new[] { 0, 40, 80, 120 })
            s.Append($"<line x1=\"{L}\" x2=\"{W - R}\" y1=\"{Y((c + 40) / 160.0)}\" y2=\"{Y((c + 40) / 160.0)}\" class=\"grid\"/><text x=\"{L - 6}\" y=\"{Y((c + 40) / 160.0)}\" class=\"axl\">{c} °C</text>");
        foreach (var rpm in new[] { 0, 2000, 4000 })
            s.Append($"<text x=\"{W - R + 6}\" y=\"{Y(rpm / 5000.0)}\" class=\"axr\">{rpm}</text>");
        s.Append($"<rect x=\"{L}\" y=\"{Y(0.8125)}\" width=\"{W - L - R}\" height=\"{(0.0625 * (H - T - B)).ToString("0.0", CultureInfo.InvariantCulture)}\" class=\"band\"/>");
        s.Append($"<path d=\"{Path("rpm", 0, 5000)}\" class=\"rpm\"/><path d=\"{Path("coolant", -40, 120)}\" class=\"cool\"/>");
        s.Append($"<text x=\"{L}\" y=\"{H - 8}\" class=\"axb\">0 min</text><text x=\"{W - R}\" y=\"{H - 8}\" class=\"axe\">{span.ToString("0", De)} min</text>");
        s.Append("</svg><p class=\"legend\"><span class=\"k cool\"></span>Kühlmittel °C (links) <span class=\"k rpm\"></span>Drehzahl 1/min (rechts) <span class=\"k band\"></span>übliche Betriebstemperatur 80–90 °C</p>");
        return s.ToString();
    }

    internal const string Style =
        "body{font:15px/1.5 system-ui,Segoe UI,sans-serif;max-width:960px;margin:32px auto;padding:0 20px;color:#18263a}" +
        "h1{margin:0}h2{border-bottom:2px solid #d7dee8;padding-bottom:4px;margin-top:32px}.sub{color:#516178;margin:4px 0 0}" +
        ".sim{background:#fff3cd;border:1px solid #e0b400;padding:8px 12px;font-weight:600}" +
        "table{border-collapse:collapse;width:100%;margin:8px 0}th,td{text-align:left;vertical-align:top;border-bottom:1px solid #e2e7ee;padding:6px 8px}th{background:#f2f5f9}" +
        ".muted{color:#5d6b80}.notes{white-space:pre-wrap;background:#f7f9fb;padding:10px;border-left:3px solid #9fb3c8}" +
        "td.ok,li.ok{color:#1d7a46}td.warn,li.warn{color:#9a6a00}td.bad,li.bad{color:#b33a1a}td.na,li.na{color:#5d6b80}" +
        "ul.summary li{font-weight:600}ol.priorities li{margin:6px 0;padding:4px 8px;border-left:4px solid #9aa6b5}ol.priorities li.bad{border-color:#b33a1a}ol.priorities li.warn{border-color:#c79100}.verdict{font-size:18px;font-weight:700}.verdict.ok{color:#1d7a46}.verdict.warn{color:#9a6a00}.verdict.bad{color:#b33a1a}.verdict.na{color:#5d6b80}" +
        "svg{width:100%;height:auto;background:#fbfcfd;border:1px solid #e2e7ee}.grid{stroke:#e2e7ee}.band{fill:#1d7a46;opacity:.10}" +
        ".cool{fill:none;stroke:#c2410c;stroke-width:2}.rpm{fill:none;stroke:#2563eb;stroke-width:1.2;opacity:.6}.spd{fill:none;stroke:#7c3aed;stroke-width:1.2;opacity:.7}.k.spd{background:#7c3aed}" +
        "text{font-size:11px;fill:#5d6b80}.axl{text-anchor:end;dominant-baseline:middle}.axr{dominant-baseline:middle}.axe{text-anchor:end}" +
        ".legend{font-size:13px;color:#5d6b80}.k{display:inline-block;width:14px;height:3px;margin:0 4px 3px 12px;vertical-align:middle}.k.cool{background:#c2410c}.k.rpm{background:#2563eb}.k.band{background:#1d7a4633;height:8px}" +
        "footer{margin-top:36px;color:#5d6b80;font-size:13px;border-top:1px solid #e2e7ee;padding-top:10px}@media print{body{margin:0}section{break-inside:avoid-page}}";
}
