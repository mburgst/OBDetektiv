using System.Globalization;

namespace OBDetektiv.Core;

// Plain-language findings for one standard-data snapshot. Generic heuristics, no manufacturer limits.
public static class VehicleDataAnalysis
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(double v, string f = "0") => v.ToString(f, De);
    private static double? V(VehicleDataSnapshot s, string key) => s.Values.FirstOrDefault(v => v.Key == key)?.Value;

    // One-line summary in the style of a used-car check: what is conspicuous, what to ask about.
    public static (FindingLevel Level, string Text) UsedCarVerdict(VehicleDataSnapshot s) => VerdictFrom(Analyze(s));

    internal static (FindingLevel Level, string Text) VerdictFrom(IReadOnlyList<LiveFinding> findings)
    {
        var f = findings.Where(x => x.Area != "Steuergerät").ToArray();
        if (f.All(x => x.Level == FindingLevel.NotAssessable))
            return (FindingLevel.NotAssessable, "Gebrauchtwagen-Check ohne auswertbare Fahrzeugdaten.");
        var bad = f.Where(x => x.Level == FindingLevel.Abnormal).Select(x => x.Area).ToArray();
        var ask = f.Where(x => x.Level == FindingLevel.Notice).Select(x => x.Area).ToArray();
        if (bad.Length > 0) return (FindingLevel.Abnormal, "Gebrauchtwagen-Check: auffällig – " + string.Join(", ", bad) + (ask.Length > 0 ? "; nachfragen: " + string.Join(", ", ask) : "") + ".");
        if (ask.Length > 0) return (FindingLevel.Notice, "Gebrauchtwagen-Check: nachfragen – " + string.Join(", ", ask) + ".");
        return (FindingLevel.Normal, "Gebrauchtwagen-Check: im Motorsteuergerät keine Auffälligkeiten. Andere Steuergeräte und der technische Zustand sind damit nicht geprüft.");
    }

    public static IReadOnlyList<LiveFinding> Analyze(VehicleDataSnapshot s)
    {
        var list = new List<LiveFinding> { Mil(s), Readiness(s), SinceCleared(s), Tests(s) };
        if (Mileage(s) is { } mileage) list.Add(mileage);
        if (s.FreezeFrameDtc is { } dtc) list.Add(FreezeFrame(s, dtc));
        if (Trims(s) is { } t) list.Add(t);
        if (Egr(s) is { } e) list.Add(e);
        if (Pressure(s) is { } p) list.Add(p);
        list.Add(Identity(s));
        return list;
    }

    private static LiveFinding Mil(VehicleDataSnapshot s)
    {
        const string area = "Motorkontrollleuchte";
        if (s.Readiness is not { } r)
            return new(area, FindingLevel.NotAssessable, "PID 01 nicht gelesen.", "Ohne Statuswort keine Aussage.", "—");
        double? km = V(s, "mil-distance"), min = V(s, "mil-time");
        string extra = (km is > 0 ? $" Seit dem Einschalten {N(km.Value)} km gefahren." : "") + (min is > 0 ? $" Leuchtet seit {N(min.Value)} min Motorlaufzeit." : "");
        if (r.MilRequested)
            return new(area, FindingLevel.Abnormal, $"Leuchte angefordert, {r.ReportedDtcCount} abgasrelevante Fehlercode(s) gemeldet." + extra,
                "Das Motorsteuergerät hat einen abgasrelevanten Fehler bestätigt.", "Fehlerspeicher auslesen und den Freeze Frame zum Code ansehen.");
        if (r.ReportedDtcCount > 0)
            return new(area, FindingLevel.Notice, $"Leuchte aus, aber {r.ReportedDtcCount} Code(s) gemeldet.", "Gespeicherte Codes ohne aktive Leuchte, zum Beispiel ein zurückliegender Fehler.", "Fehlerspeicher auslesen.");
        return new(area, FindingLevel.Normal, "Leuchte aus, keine abgasrelevanten Fehlercodes gemeldet." + extra, "—", "—");
    }

    private static LiveFinding Readiness(VehicleDataSnapshot s)
    {
        const string area = "Bereitschaft der Abgasprüfungen";
        if (s.Readiness is not { } r)
            return new(area, FindingLevel.NotAssessable, "Nicht gelesen.", "—", "—");
        var supported = r.Monitors.Where(m => m.Supported).ToArray();
        var incomplete = supported.Where(m => m.State == "incomplete").Select(m => m.Name).ToArray();
        string obs = $"{supported.Length} Prüfungen unterstützt ({(r.IgnitionType == "compression" ? "Diesel" : "Benziner")}), {supported.Length - incomplete.Length} abgeschlossen.";
        return incomplete.Length == 0
            ? new(area, FindingLevel.Normal, obs, "Alle unterstützten Selbsttests sind seit dem letzten Löschen durchgelaufen.", "—")
            : new(area, FindingLevel.Notice, obs + " Offen: " + string.Join(", ", incomplete) + ".",
                "Offene Selbsttests sind nach dem Löschen des Fehlerspeichers oder einer Batterietrennung normal. Sie schließen sich nach einigen Fahrten mit warmem Motor. Für die Abgasuntersuchung müssen sie abgeschlossen sein.",
                "Einige Tage normal fahren (auch Landstraße) und erneut lesen. Beim Partikelfilter kann eine Regeneration nötig sein.");
    }

    private static LiveFinding SinceCleared(VehicleDataSnapshot s)
    {
        const string area = "Seit dem letzten Löschen";
        double? km = V(s, "clear-distance"), wu = V(s, "warmups"), min = V(s, "clear-time");
        if (km is null && wu is null && min is null)
            return new(area, FindingLevel.NotAssessable, "Vom Steuergerät nicht gemeldet.", "—", "—");
        var parts = new List<string>();
        if (km is { } k) parts.Add($"{N(k)} km");
        if (wu is { } w) parts.Add(w >= 255 ? "255 oder mehr Warmläufe" : $"{N(w)} Warmläufe");
        if (min is { } m) parts.Add(m >= 65535 ? "über 1000 Stunden" : $"{N(m / 60, "0.0")} h Motorlaufzeit");
        string obs = string.Join(", ", parts) + ".";
        bool recent = km is < 200 || wu is < 10;
        return recent
            ? new(area, FindingLevel.Notice, obs, "Der Fehlerspeicher wurde vor kurzem gelöscht oder die Batterie war abgeklemmt. Bei einem Gebrauchtwagen ist das ein Grund nachzufragen, weil damit auch Hinweise auf frühere Fehler verschwinden.",
                "Fragen, warum gelöscht wurde. Nach einigen hundert Kilometern erneut lesen.")
            : new(area, FindingLevel.Normal, obs, "Kein Hinweis auf kürzlich gelöschte Fehler.", "—");
    }

    // Mileage plausibility within one reading: the distance counters since clearing and with the warning
    // lamp can never exceed the total mileage. Without PID A6 only the comparison with the odometer is left.
    private static LiveFinding? Mileage(VehicleDataSnapshot s)
    {
        const string area = "Kilometerstand";
        double? odo = V(s, "odometer"), clear = V(s, "clear-distance"), mil = V(s, "mil-distance");
        if (odo is null && clear is null && mil is null) return null;
        if (odo is not { } o)
            return new(area, FindingLevel.NotAssessable, "Das Steuergerät meldet keinen Kilometerstand (PID A6)." + (clear is { } c ? $" Strecke seit dem Löschen {N(c, "#,0")} km." : ""),
                "Ohne Kilometerstand ist nur ein Abgleich mit dem Tacho möglich.", clear is { } c2 && c2 < 65535 ? $"Tacho ablesen: Er muss mindestens {N(c2, "#,0")} km zeigen, sonst passt etwas nicht." : "Tacho ablesen und notieren.");
        var bad = new List<string>();
        if (clear is { } cd && cd < 65535 && cd > o + 1) bad.Add($"Strecke seit dem Löschen {N(cd, "#,0")} km");
        if (mil is { } md && md < 65535 && md > o + 1) bad.Add($"Strecke mit Motorleuchte {N(md, "#,0")} km");
        return bad.Count > 0
            ? new(area, FindingLevel.Abnormal, $"Kilometerstand {N(o, "#,0")} km, aber {string.Join(" und ", bad)}.",
                "Die Zähler passen nicht zusammen. Mögliche Ursachen: Motorsteuergerät getauscht, Kilometerstand verändert oder ein Lesefehler.",
                "Mit Tacho und Serviceheft vergleichen; bei einem Gebrauchtwagen nachfragen.")
            : new(area, FindingLevel.Normal, $"Kilometerstand {N(o, "#,0")} km laut Motorsteuergerät" + (clear is { } c3 ? $", {N(c3, "#,0")} km seit dem Löschen" : "") + ".",
                "Die Zähler im Motorsteuergerät passen zusammen. Mit dem Tacho vergleichen: Große Abweichungen sind ein Grund nachzufragen.", "—");
    }

    private static LiveFinding Tests(VehicleDataSnapshot s)
    {
        const string area = "Bordprüfungen (Mode 06)";
        if (s.Tests.Count == 0)
            return new(area, FindingLevel.NotAssessable, "Keine Ergebnisse gelesen.", "Das Steuergerät bietet keine Bordprüfungsergebnisse an oder hat nicht geantwortet.", "—");
        var failed = s.Tests.Where(t => t.Passed == false).ToArray();
        var misfire = s.Tests.Where(t => t.Passed == null && t.Value > 0).ToArray();
        int counters = s.Tests.Count(t => t.Passed == null);
        string obs = $"{s.Tests.Count} Ergebnisse: {s.Tests.Count(t => t.Passed == true)} innerhalb der Grenzen" + (counters > 0 ? $", {counters} Aussetzerzähler" : "") + ".";
        if (failed.Length > 0)
            return new(area, FindingLevel.Abnormal, obs + " Außerhalb: " + string.Join(", ", failed.Select(t => t.Name).Distinct()) + ".",
                "Ein Selbsttest des Motorsteuergeräts liegt außerhalb seiner eigenen Grenzen. Das kann einem Fehlercode vorausgehen.",
                "Den betroffenen Bereich prüfen lassen und nach einigen Fahrten erneut lesen.");
        if (misfire.Length > 0)
            return new(area, FindingLevel.Notice, obs + " Aussetzer gezählt: " + string.Join(", ", misfire.Select(t => $"{t.Name} ({N(t.Value)})")) + ".",
                "Das Steuergerät hat Verbrennungsaussetzer gezählt, noch ohne Fehlercode.", "Bei weiteren Lesungen beobachten. Steigt der Wert, Zündung bzw. Einspritzung prüfen lassen.");
        return new(area, FindingLevel.Normal, obs, "Alle gelesenen Selbsttests liegen innerhalb ihrer Grenzen.", "—");
    }

    private static LiveFinding FreezeFrame(VehicleDataSnapshot s, string dtc)
    {
        var parts = s.FreezeFrame.Where(v => v.Value is not null).Select(v => $"{v.Label} {N(v.Value!.Value, v.Unit is "1/min" or "km/h" ? "0" : "0.#")} {v.Unit}".TrimEnd());
        string desc = $" ({DtcCatalog.Describe(dtc).Title})";
        var story = s.FreezeFrame.Count > 0 ? FreezeFrameStory.Read(s) : null;
        return new("Freeze Frame", FindingLevel.Notice, $"{dtc}{desc}: " + (s.FreezeFrame.Count > 0 ? string.Join(", ", parts) + "." : "keine Umgebungswerte gelesen."),
            story is { } r ? (r.Situation + (r.Notes.Count > 0 ? " " + string.Join(" ", r.Notes) : "")).Trim()
                : "So sah es im Motor aus, als der Fehler gespeichert wurde. Das hilft einzugrenzen, unter welchen Bedingungen er auftritt.",
            story?.Reproduce ?? "Bedingungen beim nächsten Test nachstellen, zum Beispiel gleiche Geschwindigkeit oder Temperatur.");
    }

    private static LiveFinding? Trims(VehicleDataSnapshot s)
    {
        var lt = new[] { V(s, "ltft1"), V(s, "ltft2") }.OfType<double>().ToArray();
        if (lt.Length == 0) return null;
        double worst = lt.MaxBy(Math.Abs);
        string obs = $"Langzeitkorrektur {N(worst, "0.0")} %.";
        return Math.Abs(worst) > 20
            ? new("Gemischkorrektur", FindingLevel.Abnormal, obs, worst > 0 ? "Das Steuergerät muss viel Kraftstoff zugeben: Falschluft, schwache Kraftstoffversorgung oder Luftmassenmesser." : "Das Steuergerät muss viel Kraftstoff wegnehmen: undichte Einspritzung oder zu hoher Kraftstoffdruck.", "Ansaugtrakt auf Undichtigkeit und die Kraftstoffversorgung prüfen lassen.")
            : Math.Abs(worst) > 10
                ? new("Gemischkorrektur", FindingLevel.Notice, obs, "Die Korrektur ist erhöht, aber noch im Regelbereich.", "Mit warmem Motor erneut lesen.")
                : new("Gemischkorrektur", FindingLevel.Normal, obs, "Gemisch im üblichen Bereich.", "—");
    }

    private static LiveFinding? Egr(VehicleDataSnapshot s)
    {
        if (V(s, "egr-error") is not { } e || V(s, "rpm") is not > 500) return null;
        return Math.Abs(e) > 25
            ? new("AGR", FindingLevel.Notice, $"Abweichung vom Sollwert {N(e, "0.0")} %.", "Das AGR-Ventil erreicht seinen Sollwert nicht gut, zum Beispiel durch Verkokung.", "Mit warmem Motor wiederholen, bei gleichem Bild AGR prüfen lassen.")
            : new("AGR", FindingLevel.Normal, $"Abweichung vom Sollwert {N(e, "0.0")} %.", "AGR folgt dem Sollwert.", "—");
    }

    private static LiveFinding? Pressure(VehicleDataSnapshot s)
    {
        if (V(s, "baro") is not { } baro) return null;
        if (baro is < 70 or > 106)
            return new("Luftdruck", FindingLevel.Abnormal, $"Luftdruck {N(baro)} kPa.", "Unplausibler Umgebungsluftdruck.", "Luftdrucksensor prüfen lassen.");
        if (V(s, "rpm") is 0 && V(s, "map") is { } map && Math.Abs(map - baro) > 6)
            return new("Luftdruck", FindingLevel.Notice, $"Motor aus: Saugrohr {N(map)} kPa, Umgebung {N(baro)} kPa.", "Bei stehendem Motor sollten beide Sensoren fast gleich anzeigen.", "Ladedrucksensor prüfen lassen.");
        return new("Luftdruck", FindingLevel.Normal, $"Luftdruck {N(baro)} kPa.", "Plausibel.", "—");
    }

    private static LiveFinding Identity(VehicleDataSnapshot s)
    {
        var parts = new List<string>();
        if (s.EcuName is { Length: > 0 } n) parts.Add("Steuergerät " + n);
        if (s.CalibrationIds.Count > 0) parts.Add("Software " + string.Join(", ", s.CalibrationIds));
        if (s.Cvns.Count > 0) parts.Add("Prüfsumme " + string.Join(", ", s.Cvns));
        if (s.Values.FirstOrDefault(v => v.Key == "obd-standard")?.Text is { } std) parts.Add("Norm " + std);
        if (s.Values.FirstOrDefault(v => v.Key == "fuel-type")?.Text is { } fuel) parts.Add(fuel);
        return parts.Count == 0
            ? new("Steuergerät", FindingLevel.NotAssessable, "Keine Kennungen gelesen.", "—", "—")
            : new("Steuergerät", FindingLevel.Normal, string.Join(" · ", parts) + ".", "Softwarestand und Prüfsumme helfen, Rückrufe und Updates beim Händler abzufragen.", "—");
    }
}
