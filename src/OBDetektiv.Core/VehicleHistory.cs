using System.Globalization;
using System.Text;

namespace OBDetektiv.Core;

// Vehicle history across visits: every real standard-data reading can be kept locally and the
// series is checked for trends a single reading cannot show (clearing between visits, odometer
// going backwards, recurring freeze-frame codes, on-board tests drifting towards their limit).
// Heuristics only; a finding names something to check, never a failed part.
public sealed record VehicleHistoryRow(DateTimeOffset? CapturedUtc, bool Simulated, double? Odometer, double? ClearDistance, double? Warmups,
    bool? Mil, int? DtcCount, int ReadyDone, int ReadySupported, int Mode06Fails, double? Ltft1, double? Ltft2, string? FreezeDtc);

public sealed record MonitorTrend(string Mid, string Tid, string Name, IReadOnlyList<double?> MarginPercent, FindingLevel Level, string Text);

public sealed record VehicleHistoryResult(IReadOnlyList<VehicleHistoryRow> Rows, IReadOnlyList<LiveFinding> Findings, IReadOnlyList<MonitorTrend> Trends, IReadOnlyList<string> Limits);

public static class VehicleHistory
{
    public const int MaxReadings = 200;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(double v) => v.ToString("#,0.#", De);
    private static string D(DateTimeOffset? t) => t is { } x ? x.ToLocalTime().ToString("dd.MM.yyyy", De) : "ohne Datum";

    public static readonly IReadOnlyList<string> Limits = [
        "Nur Standard-OBD-Werte des Motorsteuergeräts. Werte einer Lesung hängen vom Zustand bei der Lesung ab (kalt, warm, Leerlauf).",
        "Löschen wird aus sinkender Strecke oder sinkenden Warmläufen seit dem Löschen erkannt. Auch ein Abklemmen der Batterie oder ein Steuergerätetausch setzen diese Zähler zurück.",
        "Bordprüfungen (Mode 06) werden als Abstand zur nächsten Grenze in Prozent des erlaubten Bereichs verglichen. Das ist eine Tendenz, keine Herstellerbewertung.",
        "Ein Kilometerstand steht nur zur Verfügung, wenn das Steuergerät PID A6 anbietet; viele ältere Fahrzeuge tun das nicht."
    ];

    public static VehicleHistoryRow Row(VehicleDataSnapshot s)
    {
        double? V(string k) => s.Values.FirstOrDefault(v => v.Key == k)?.Value;
        var sup = s.Readiness?.Monitors.Where(m => m.Supported).ToArray() ?? [];
        return new(s.CapturedUtc, s.Source == ElmVehicleData.SimulationSource, V("odometer"), V("clear-distance"), V("warmups"),
            s.Readiness?.MilRequested, s.Readiness?.ReportedDtcCount, sup.Count(m => m.State == "complete"), sup.Length,
            s.Tests.Count(t => t.Passed == false), V("ltft1"), V("ltft2"), s.FreezeFrameDtc);
    }

    // Distance to the nearest limit as a share of the allowed range; null for counters or degenerate limits.
    public static double? Margin(MonitorTest t)
    {
        if (t.Passed is null || t.Max <= t.Min) return null;
        return Math.Round(Math.Min(t.Value - t.Min, t.Max - t.Value) / (t.Max - t.Min) * 100, 1);
    }

    public static VehicleHistoryResult Analyze(IReadOnlyList<VehicleDataSnapshot> readings)
    {
        if (readings.Count > MaxReadings) throw new ArgumentException($"Höchstens {MaxReadings} Lesungen.");
        var list = readings.Select((s, i) => (s, i)).OrderBy(x => x.s.CapturedUtc ?? DateTimeOffset.MinValue).ThenBy(x => x.i).Select(x => x.s).ToArray();
        var rows = list.Select(Row).ToArray();
        var findings = new List<LiveFinding>();
        if (rows.Length < 2)
        {
            findings.Add(new("Verlauf", FindingLevel.NotAssessable, $"{rows.Length} Lesung(en) vorhanden.", "Für einen Verlauf sind mindestens zwei Lesungen nötig.", "Bei jedem Werkstattbesuch oder vor einer langen Fahrt die Fahrzeugdaten lesen."));
            return new(rows, findings, [], Limits);
        }

        findings.Add(new("Verlauf", FindingLevel.Normal, $"{rows.Length} Lesungen vom {D(rows[0].CapturedUtc)} bis {D(rows[^1].CapturedUtc)}.", "—", "—"));
        if (rows.All(r => r.Simulated))
            findings.Add(new("Herkunft", FindingLevel.NotAssessable, "Alle Lesungen sind Simulationen.", "Der Verlauf zeigt nur, wie die Auswertung arbeitet.", "—"));
        else if (rows.Any(r => r.Simulated))
        {
            findings.Add(new("Herkunft", FindingLevel.Notice, $"{rows.Count(r => r.Simulated)} der Lesungen sind Simulationen.", "Der Verlauf sagt dann nichts über ein echtes Fahrzeug.", "Simulationen nicht mit echten Lesungen mischen."));
            return new(rows, findings, [], Limits);
        }

        // Identity
        var idChanges = new List<string>();
        for (int i = 1; i < list.Length; i++)
            if ((list[i].CalibrationIds.Count > 0 && list[i - 1].CalibrationIds.Count > 0 && !list[i].CalibrationIds.SequenceEqual(list[i - 1].CalibrationIds)) ||
                (list[i].EcuName is { } a && list[i - 1].EcuName is { } b && a != b))
                idChanges.Add(D(rows[i].CapturedUtc));
        if (idChanges.Count > 0)
            findings.Add(new("Software", FindingLevel.Notice, "Kennung des Motorsteuergeräts geändert bei: " + string.Join(", ", idChanges) + ".",
                "Ein Software-Update in der Werkstatt, ein Steuergerätetausch oder Lesungen von verschiedenen Fahrzeugen.", "Werkstattrechnung prüfen; nur Lesungen eines Fahrzeugs vergleichen."));

        // Odometer
        var odo = rows.Select((r, i) => (r, i)).Where(x => x.r.Odometer is not null).ToArray();
        var odoDrops = odo.Zip(odo.Skip(1)).Where(p => p.Second.r.Odometer!.Value < p.First.r.Odometer!.Value - 0.5).ToArray();
        if (odoDrops.Length > 0)
            findings.Add(new("Kilometerstand", FindingLevel.Abnormal,
                string.Join("; ", odoDrops.Select(p => $"{D(p.First.r.CapturedUtc)} {N(p.First.r.Odometer!.Value)} km → {D(p.Second.r.CapturedUtc)} {N(p.Second.r.Odometer!.Value)} km")) + ".",
                "Der vom Motorsteuergerät gemeldete Kilometerstand ist gesunken. Das passt nicht zu einem Fahrzeug, außer das Steuergerät wurde getauscht oder es sind verschiedene Fahrzeuge.",
                "Serviceheft, Rechnungen und Anzeige im Kombiinstrument vergleichen."));
        else if (odo.Length >= 2)
            findings.Add(new("Kilometerstand", FindingLevel.Normal, $"Steigt plausibel von {N(odo[0].r.Odometer!.Value)} auf {N(odo[^1].r.Odometer!.Value)} km.", "—", "—"));

        // Clearing between visits
        var clears = new List<int>();
        var mismatch = new List<string>();
        for (int i = 1; i < rows.Length; i++)
        {
            var (p, c) = (rows[i - 1], rows[i]);
            bool distReset = p.ClearDistance is { } pd && c.ClearDistance is { } cd && pd < 65535 && cd < pd - 0.5;
            bool warmReset = p.Warmups is { } pw && c.Warmups is { } cw && pw < 255 && cw < pw;
            if (distReset || warmReset) { clears.Add(i); continue; }
            if (p.ClearDistance is { } a && c.ClearDistance is { } b && a < 65535 && b < 65535 && p.Odometer is { } oa && c.Odometer is { } ob && ob >= oa)
            {
                double dClear = b - a, dOdo = ob - oa;
                if (Math.Abs(dClear - dOdo) > Math.Max(20, dOdo * 0.1))
                    mismatch.Add($"{D(c.CapturedUtc)}: {N(dOdo)} km laut Kilometerstand, {N(dClear)} km laut Zähler seit dem Löschen");
            }
        }
        if (clears.Count > 0)
            findings.Add(new("Löschen", clears.Count >= 2 ? FindingLevel.Abnormal : FindingLevel.Notice,
                "Fehlerspeicher zurückgesetzt zwischen: " + string.Join("; ", clears.Select(i => $"{D(rows[i - 1].CapturedUtc)} und {D(rows[i].CapturedUtc)}")) + ".",
                clears.Count >= 2 ? "Mehrfaches Löschen kann einen wiederkehrenden Fehler verbergen." : "Gelöscht in einer Werkstatt, mit einem Tester oder durch Abklemmen der Batterie.",
                "Fragen, wer gelöscht hat und warum; nach dem Löschen Fahrzeugdaten erneut lesen, sobald die Selbsttests durchgelaufen sind."));
        else if (rows.Zip(rows.Skip(1)).Any(pair =>
            (pair.First.ClearDistance is < 65535 && pair.Second.ClearDistance is < 65535) ||
            (pair.First.Warmups is < 255 && pair.Second.Warmups is < 255)))
            findings.Add(new("Löschen", FindingLevel.Normal, "Kein Rückgang bei vergleichbaren Zählerständen.", "—", "—"));
        if (mismatch.Count > 0)
            findings.Add(new("Zähler", FindingLevel.Notice, string.Join("; ", mismatch) + ".", "Die beiden Zähler laufen nicht gleich. Möglich bei einem Steuergerätetausch oder einer Rücksetzung ohne erkennbaren Sprung.", "Werte bei der nächsten Lesung erneut vergleichen."));

        // Warning lamp
        var milOn = rows.Select((r, i) => (r, i)).Where(x => x.r.Mil == true).ToArray();
        if (rows[^1].Mil == true)
            findings.Add(new("Motorkontrollleuchte", FindingLevel.Abnormal, $"Bei der letzten Lesung an ({milOn.Length} von {rows.Length} Lesungen).", "Das Steuergerät meldet einen aktiven abgasrelevanten Fehler.", "Fehlerspeicher lesen und den Code prüfen lassen."));
        else if (rows[^1].Mil is null)
            findings.Add(new("Motorkontrollleuchte", FindingLevel.NotAssessable,
                "Bei der letzten Lesung fehlt der Status der Motorkontrollleuchte.",
                milOn.Length > 0 ? $"Früher an bei {string.Join(", ", milOn.Select(x => D(x.r.CapturedUtc)))}." : "Der aktuelle Zustand ist unbekannt.",
                "Status bei der nächsten Lesung prüfen."));
        else if (milOn.Length > 0)
            findings.Add(new("Motorkontrollleuchte", FindingLevel.Notice, $"War an bei {string.Join(", ", milOn.Select(x => D(x.r.CapturedUtc)))} und ist jetzt aus.",
                clears.Any(c => c > milOn[^1].i) ? "Seitdem ging ein Zähler zurück. Die Ursache ist damit nicht geklärt." : "Die ausgeschaltete Leuchte allein belegt keine Behebung.",
                "Bereitschaft und Bordprüfungen der nächsten Lesung beachten."));
        else
            findings.Add(new("Motorkontrollleuchte", FindingLevel.Normal, "Bei allen Lesungen mit bekanntem Status aus.", "—", "—"));

        // Recurring freeze-frame trigger
        var recurring = rows.Where(r => r.FreezeDtc is not null).GroupBy(r => r.FreezeDtc!).Where(g => g.Count() >= 2).ToArray();
        foreach (var g in recurring)
        {
            var d = DtcCatalog.Describe(g.Key);
            int first = Array.FindIndex(rows, r => r.FreezeDtc == g.Key), last = Array.FindLastIndex(rows, r => r.FreezeDtc == g.Key);
            bool afterClear = clears.Any(c => c > first && c <= last);
            findings.Add(new("Wiederkehrender Fehler", afterClear ? FindingLevel.Abnormal : FindingLevel.Notice,
                $"{g.Key} ({d.Title}) als Freeze-Frame-Auslöser bei {g.Count()} Lesungen.",
                afterClear ? "Der Fehler kam nach dem Löschen wieder; die Ursache ist wahrscheinlich nicht behoben." : "Derselbe Auslöser steht über mehrere Besuche im Speicher.",
                d.Hint));
        }

        // Readiness regression without clearing
        var regress = new List<string>();
        for (int i = 1; i < list.Length; i++)
        {
            if (clears.Contains(i) || list[i].Readiness is not { } now || list[i - 1].Readiness is not { } before) continue;
            foreach (var m in now.Monitors.Where(m => m.Supported && m.State != "complete"))
                if (before.Monitors.Any(b => b.Id == m.Id && b.Supported && b.State == "complete"))
                    regress.Add($"{m.Name} ({D(rows[i].CapturedUtc)})");
        }
        if (regress.Count > 0)
            findings.Add(new("Bereitschaft", FindingLevel.Notice, "Wieder unvollständig ohne erkennbares Löschen: " + string.Join(", ", regress.Distinct()) + ".",
                "Ein Selbsttest, der schon abgeschlossen war, ist wieder offen. Das kann ein Zurücksetzen ohne Zählersprung oder ein Steuergerätetausch sein.", "Fahrzeugdaten nach einigen Fahrten erneut lesen."));

        // Fuel trim drift
        foreach (var (key, label, get) in new (string, string, Func<VehicleHistoryRow, double?>)[] { ("ltft1", "Gemischkorrektur Bank 1", r => r.Ltft1), ("ltft2", "Gemischkorrektur Bank 2", r => r.Ltft2) })
        {
            var vals = rows.Select(get).Where(v => v is not null).Select(v => v!.Value).ToArray();
            if (vals.Length < 2) continue;
            double drift = vals[^1] - vals[0];
            findings.Add(Math.Abs(drift) >= 5 && Math.Abs(vals[^1]) >= 8
                ? new(label, FindingLevel.Notice, $"Langzeitkorrektur von {N(vals[0])} % auf {N(vals[^1])} % gewandert.",
                    drift > 0 ? "Das Steuergerät gibt zunehmend mehr Kraftstoff zu: typisch für Falschluft, einen verschmutzten Luftmassenmesser oder schwache Einspritzung." : "Das Steuergerät nimmt zunehmend Kraftstoff weg: typisch für undichte Einspritzdüsen, zu hohen Kraftstoffdruck oder einen Sensorfehler.",
                    "Gemischkorrektur warm im Leerlauf und bei 2500 1/min messen (Live-Werte).")
                : new(label, FindingLevel.Normal, $"Langzeitkorrektur zwischen {N(vals.Min())} % und {N(vals.Max())} %.", "—", "—"));
        }

        // On-board test trends
        var trends = new List<MonitorTrend>();
        var keys = list.SelectMany(s => s.Tests).Where(t => t.Passed is not null).Select(t => (t.Mid, t.Tid)).Distinct().ToArray();
        foreach (var (mid, tid) in keys)
        {
            var series = list.Select(s => s.Tests.FirstOrDefault(t => t.Mid == mid && t.Tid == tid)).ToArray();
            var margins = series.Select(t => t is null ? null : Margin(t)).ToArray();
            var known = margins.Where(m => m is not null).Select(m => m!.Value).ToArray();
            if (known.Length < 2) continue;
            string name = series.Last(t => t is not null)!.Name;
            var lastTest = series.Last(t => t is not null)!;
            bool newFail = lastTest.Passed == false && series.Take(Array.LastIndexOf(series, lastTest)).Any(t => t?.Passed == true);
            bool falling = known.Length >= 3 && known.Zip(known.Skip(1)).All(p => p.Second < p.First) && known[0] - known[^1] >= 15 && known[^1] < 25;
            var (level, text) = lastTest.Passed == false
                ? (FindingLevel.Abnormal, newFail ? "Jetzt außerhalb der Grenzen, vorher in Ordnung." : "Außerhalb der Grenzen.")
                : falling ? (FindingLevel.Notice, $"Abstand zur Grenze sinkt stetig auf {N(known[^1])} %.")
                : (FindingLevel.Normal, $"Abstand zur Grenze {N(known.Min())}–{N(known.Max())} %.");
            trends.Add(new(mid, tid, name, margins, level, text));
        }
        if (trends.Count > 0)
        {
            var bad = trends.Where(t => t.Level == FindingLevel.Abnormal).ToArray();
            var warn = trends.Where(t => t.Level == FindingLevel.Notice).ToArray();
            findings.Add(bad.Length > 0
                ? new("Bordprüfungen", FindingLevel.Abnormal, "Außerhalb der Grenzen: " + string.Join(", ", bad.Select(t => $"{t.Name} Test {t.Tid}").Distinct()) + ".", "Ein Selbsttest des Steuergeräts ist nicht bestanden.", "Betroffenen Bereich prüfen lassen.")
                : warn.Length > 0
                    ? new("Bordprüfungen", FindingLevel.Notice, "Nähert sich der Grenze: " + string.Join(", ", warn.Select(t => $"{t.Name} Test {t.Tid}").Distinct()) + ".",
                        "Der Selbsttest ist noch bestanden, verschlechtert sich aber über die Besuche. So lässt sich ein Fehler oft erkennen, bevor die Leuchte angeht.", "Bereich beobachten; bei weiterer Verschlechterung prüfen lassen.")
                    : new("Bordprüfungen", FindingLevel.Normal, $"{trends.Count} vergleichbare Prüfungen ohne Verschlechterung.", "—", "—"));
        }
        return new(rows, findings, trends.OrderBy(t => t.Level switch { FindingLevel.Abnormal => 0, FindingLevel.Notice => 1, _ => 2 }).ThenBy(t => t.Name, StringComparer.Ordinal).ToArray(), Limits);
    }

    public static VerdictText Summary(VehicleHistoryResult r)
    {
        var bad = r.Findings.Where(f => f.Level == FindingLevel.Abnormal).Select(f => f.Area).ToArray();
        var notice = r.Findings.Where(f => f.Level == FindingLevel.Notice).Select(f => f.Area).ToArray();
        if (r.Rows.Count < 2) return new(FindingLevel.NotAssessable, $"Verlauf: {r.Rows.Count} Lesung(en). Ab zwei Lesungen werden Trends ausgewertet.");
        return bad.Length > 0 ? new(FindingLevel.Abnormal, "Verlauf auffällig: " + string.Join(", ", bad) + ".")
            : notice.Length > 0 ? new(FindingLevel.Notice, "Verlauf zu beobachten: " + string.Join(", ", notice) + ".")
            : r.Rows[^1].Mil is null ? new(FindingLevel.NotAssessable, "Verlauf unvollständig. Der letzte Status der Motorkontrollleuchte fehlt.")
            : new(FindingLevel.Normal, $"Verlauf über {r.Rows.Count} Lesungen ohne Auffälligkeit.");
    }

    public sealed record VerdictText(FindingLevel Level, string Text);

    // Section for the visit report and the standalone history page.
    public static string SectionHtml(VehicleHistoryResult r)
    {
        static string E(string s) => VisitReport.E(s);
        string O(double? v, string unit = "") => v is { } x ? N(x) + unit : "—";
        var s = Summary(r);
        var h = new StringBuilder("<section><h2>Verlauf über mehrere Lesungen</h2>");
        h.Append("<p class=\"verdict ").Append(VisitReport.Css(s.Level)).Append("\">").Append(E(s.Text)).Append("</p>");
        h.Append("<table><tr><th>Datum</th><th>km-Stand</th><th>km seit Löschen</th><th>Warmläufe</th><th>Leuchte</th><th>Selbsttests</th><th>Mode 06 außerhalb</th><th>LTFT B1</th><th>Freeze Frame</th></tr>");
        foreach (var row in r.Rows)
            h.Append("<tr><td>").Append(E(D(row.CapturedUtc) + (row.Simulated ? " (Simulation)" : ""))).Append("</td><td>").Append(E(O(row.Odometer)))
             .Append("</td><td>").Append(E(O(row.ClearDistance))).Append("</td><td>").Append(E(O(row.Warmups)))
             .Append("</td><td class=\"").Append(row.Mil switch { true => "bad", false => "ok", _ => "na" }).Append("\">").Append(row.Mil switch { true => "an", false => "aus", _ => "—" })
             .Append("</td><td>").Append(E(row.ReadySupported > 0 ? $"{row.ReadyDone}/{row.ReadySupported}" : "—"))
             .Append("</td><td class=\"").Append(row.Mode06Fails > 0 ? "bad" : "ok").Append("\">").Append(row.Mode06Fails)
             .Append("</td><td>").Append(E(O(row.Ltft1, " %"))).Append("</td><td>").Append(E(row.FreezeDtc ?? "—")).Append("</td></tr>");
        h.Append("</table>").Append(VisitReport.Findings(r.Findings));
        if (r.Trends.Count > 0)
        {
            h.Append("<h3>Bordprüfungen im Verlauf</h3><table><tr><th>Prüfung</th><th>Abstand zur Grenze je Lesung</th><th>Tendenz</th><th>Bewertung</th></tr>");
            foreach (var t in r.Trends)
                h.Append("<tr><td>").Append(E($"{t.Name} · Test {t.Tid}")).Append("</td><td>").Append(E(string.Join(" → ", t.MarginPercent.Select(m => m is { } x ? N(x) + " %" : "—"))))
                 .Append("</td><td>").Append(Spark(t.MarginPercent)).Append("</td><td class=\"").Append(VisitReport.Css(t.Level)).Append("\">").Append(E(t.Text)).Append("</td></tr>");
            h.Append("</table>");
        }
        h.Append("<ul class=\"muted\">").Append(string.Concat(r.Limits.Select(l => "<li>" + E(l) + "</li>"))).Append("</ul></section>");
        return h.ToString();
    }

    private static string Spark(IReadOnlyList<double?> m)
    {
        const int W = 120, H = 28;
        var pts = m.Select((v, i) => (v, i)).Where(x => x.v is not null).ToArray();
        if (pts.Length < 2) return "";
        var inv = CultureInfo.InvariantCulture;
        string P(int i, double v) => (i * (W - 4.0) / Math.Max(1, m.Count - 1) + 2).ToString("0.0", inv) + "," + (H - 2 - Math.Clamp(v, 0, 50) / 50 * (H - 4)).ToString("0.0", inv);
        return $"<svg width=\"{W}\" height=\"{H}\" viewBox=\"0 0 {W} {H}\" role=\"img\" aria-label=\"Tendenz\"><polyline fill=\"none\" stroke=\"#2f6fb0\" stroke-width=\"2\" points=\"{string.Join(" ", pts.Select(p => P(p.i, p.v!.Value)))}\"/></svg>";
    }

    public static string RenderHtml(VehicleHistoryResult r, string vehicle, DateTimeOffset createdLocal)
    {
        if (vehicle.Length > VisitReport.MaxVehicle) throw new ArgumentException("Fahrzeugtext zu lang.");
        var h = new StringBuilder("<!doctype html><html lang=\"de\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>");
        h.Append(VisitReport.E("Fahrzeugverlauf " + vehicle)).Append("</title><style>").Append(VisitReport.Style).Append("</style></head><body><header><h1>Fahrzeugverlauf</h1><p class=\"sub\">")
         .Append(VisitReport.E((vehicle.Length > 0 ? vehicle : "Fahrzeug nicht angegeben") + " · " + createdLocal.ToString("dd.MM.yyyy HH:mm", De))).Append("</p>");
        if (r.Rows.Any(x => x.Simulated)) h.Append("<p class=\"sim\">SIMULATION · Dieser Verlauf enthält erfundene Werte und sagt nichts über ein echtes Fahrzeug aus.</p>");
        h.Append("</header>").Append(SectionHtml(r));
        h.Append("<footer>Erstellt mit OBDetektiv ").Append(VisitReport.E(AppVersion.Value)).Append(". Nur lesende Standarddiagnose. Enthält keine Fahrgestellnummer; vor dem Weitergeben trotzdem prüfen.</footer></body></html>");
        return h.ToString();
    }
}

// Local store of real readings under %LocalAppData%\OBDetektiv\history\vehicle-data. Simulations are never stored.
public sealed class VehicleHistoryStore(string directory)
{
    public string Directory { get; } = directory;
    public static string Root => AppPaths.Combine("history", "vehicle-data");
    public static VehicleHistoryStore Default => new(Root);

    // Readings of one vehicle profile live in a subfolder named by the profile id (32 hex digits).
    public static VehicleHistoryStore ForProfile(string root, string? profileId) =>
        profileId is null ? new(root)
        : IsProfileFolder(profileId) ? new(Path.Combine(root, profileId)) : throw new ArgumentException("Ungültige Profil-ID.");
    public static bool IsProfileFolder(string name) => name.Length == 32 && name.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public string Add(VehicleDataSnapshot s)
    {
        if (s.Source != ElmVehicleData.Source) throw new ArgumentException("Simulationen werden nicht im Verlauf gespeichert.");
        System.IO.Directory.CreateDirectory(Directory);
        var t = (s.CapturedUtc ?? DateTimeOffset.UtcNow).UtcDateTime;
        for (int n = 0; ; n++)
        {
            string path = Path.Combine(Directory, $"{t:yyyyMMdd-HHmmss}{(n > 0 ? "-" + n.ToString(CultureInfo.InvariantCulture) : "")}.json");
            try
            {
                using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                var bytes = new UTF8Encoding(false).GetBytes(VehicleDataFile.Serialize(s));
                f.Write(bytes);
                return path;
            }
            catch (IOException) when (File.Exists(path) && n < 50) { }
        }
    }

    public int Count => System.IO.Directory.Exists(Directory) ? System.IO.Directory.EnumerateFiles(Directory, "*.json").Count() : 0;

    // Newest MaxReadings files; damaged or foreign files are skipped and counted.
    public (IReadOnlyList<VehicleDataSnapshot> Readings, int Skipped) LoadAll()
    {
        if (!System.IO.Directory.Exists(Directory)) return ([], 0);
        var files = System.IO.Directory.EnumerateFiles(Directory, "*.json").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Take(VehicleHistory.MaxReadings).ToArray();
        var list = new List<VehicleDataSnapshot>(); int skipped = 0;
        foreach (var f in files)
        {
            try
            {
                var reading = VehicleDataFile.Load(f);
                if (reading.Source == ElmVehicleData.Source) list.Add(reading);
                else skipped++;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { skipped++; }
        }
        list.Reverse();
        return (list, skipped);
    }
}
