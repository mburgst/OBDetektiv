using System.Globalization;

namespace OBDetektiv.Core;

// Thermostat and coolant-temperature check for one stationary recording (cold start, idle) plus,
// optionally, the fault codes read before and the outside temperature. Limits are generic heuristics
// for passenger cars, not manufacturer specifications. The result names a suspicion and the next
// check, never a failed part with certainty.
public enum ThermostatVerdict { NoFinding, Borderline, StuckOpenSuspected, SensorSuspected, Overheating, NotAssessable }

public sealed record ThermostatConditions(double? AmbientC = null, IReadOnlyList<string>? FaultCodes = null);

public sealed record ThermostatMilestone(double TargetC, double? Minutes)
{
    public string Text => Minutes is { } m
        ? $"{TargetC.ToString("0", CultureInfo.InvariantCulture)} °C nach {m.ToString("0.0", ThermostatAnalysis.German)} min"
        : $"{TargetC.ToString("0", CultureInfo.InvariantCulture)} °C nicht erreicht";
}

public sealed record ThermostatResult(string Source, ThermostatVerdict Verdict, string Headline, string Explanation,
    IReadOnlyList<ThermostatMilestone> Milestones, IReadOnlyList<LiveFinding> Findings, IReadOnlyList<string> Remedies,
    IReadOnlyList<string> Limits)
{
    public string VerdictText => Headline;
    public string MilestoneText => string.Join(" · ", Milestones.Select(m => m.Text));
}

public static class ThermostatAnalysis
{
    public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    public const double WarmC = 80, OverheatC = 110, HotNoticeC = 105, ColdStartMaxC = 45;
    public const double SensorOpenC = -39, SensorShortC = 140;
    public const double DropAbnormalC = 8, DropNoticeC = 4, JumpC = 15;
    public const double PlateauRatePerMin = 0.3, MinWarmupMinutes = 15;
    public static readonly double[] Targets = [40, 60, 75, 80];

    // Codes from SAE J2012 (generic, P0xxx) that bear on the cooling system.
    private static readonly Dictionary<string, (FindingLevel Level, string Text, ThermostatVerdict Hint)> Codes = new(StringComparer.Ordinal)
    {
        ["P0128"] = (FindingLevel.Abnormal, "Kühlmitteltemperatur unter Thermostat-Regeltemperatur", ThermostatVerdict.StuckOpenSuspected),
        ["P0125"] = (FindingLevel.Notice, "Kühlmitteltemperatur für geregelten Betrieb zu spät erreicht", ThermostatVerdict.StuckOpenSuspected),
        ["P0126"] = (FindingLevel.Notice, "Kühlmitteltemperatur für stabilen Betrieb nicht ausreichend", ThermostatVerdict.StuckOpenSuspected),
        ["P0115"] = (FindingLevel.Abnormal, "Kühlmitteltemperaturgeber: Stromkreis", ThermostatVerdict.SensorSuspected),
        ["P0116"] = (FindingLevel.Abnormal, "Kühlmitteltemperaturgeber: Bereich/Funktion", ThermostatVerdict.SensorSuspected),
        ["P0117"] = (FindingLevel.Abnormal, "Kühlmitteltemperaturgeber: Signal zu klein", ThermostatVerdict.SensorSuspected),
        ["P0118"] = (FindingLevel.Abnormal, "Kühlmitteltemperaturgeber: Signal zu groß", ThermostatVerdict.SensorSuspected),
        ["P0119"] = (FindingLevel.Abnormal, "Kühlmitteltemperaturgeber: Signal unterbrochen", ThermostatVerdict.SensorSuspected),
        ["P0217"] = (FindingLevel.Abnormal, "Motor überhitzt", ThermostatVerdict.Overheating),
        ["P2181"] = (FindingLevel.Abnormal, "Kühlsystem: Funktion", ThermostatVerdict.StuckOpenSuspected)
    };

    public static string? Describe(string code) => Codes.TryGetValue(code, out var c) ? c.Text : null;

    public static string VerdictText(ThermostatVerdict v) => v switch
    {
        ThermostatVerdict.NoFinding => "Kein Hinweis auf einen Thermostatfehler",
        ThermostatVerdict.Borderline => "Grenzwertig, bitte wiederholen",
        ThermostatVerdict.StuckOpenSuspected => "Verdacht: Thermostat öffnet zu früh oder bleibt offen",
        ThermostatVerdict.SensorSuspected => "Verdacht: Temperaturgeber oder Leitung",
        ThermostatVerdict.Overheating => "Motor wird zu heiß",
        _ => "Nicht bewertbar"
    };

    private readonly record struct Point(double T, double C, double? Iat, double? Rpm, double? Speed);

    public static ThermostatResult Analyze(TelemetryRecording recording, ThermostatConditions? conditions = null)
    {
        Telemetry.Validate(recording);
        conditions ??= new();
        if (conditions.AmbientC is { } amb && (double.IsNaN(amb) || amb is < -40 or > 50))
            throw new ArgumentException("Außentemperatur muss zwischen -40 und 50 °C liegen.");
        var frames = recording.Frames;
        var points = frames.Select(f => new Point((f.CapturedAt - frames[0].CapturedAt).TotalMinutes, Value(f, "coolant") ?? double.NaN,
                Value(f, "iat"), Value(f, "rpm"), Value(f, "speed")))
            .Where(p => !double.IsNaN(p.C)).ToArray();

        var milestones = Milestones(points);
        var sensor = Sensor(points, conditions.AmbientC);
        var warmup = Warmup(points, milestones);
        var regulation = Regulation(points);
        var heat = Heat(points);
        var codes = FaultCodes(conditions.FaultCodes, out var codeHints);
        var findings = new List<LiveFinding> { sensor, warmup, regulation, heat, codes };
        if (OilFinding(frames, points) is { } oil) findings.Insert(2, oil);

        var verdict = Decide(sensor, warmup, regulation, heat, codeHints);
        var measured = codeHints.Count == 0 ? verdict : Decide(sensor, warmup, regulation, heat, []);
        var (headline, explanation) = Headline(verdict, measured, points.Length, codes);
        bool drove = points.Any(p => p.Speed is > 10);
        return new(recording.Source, verdict, headline, explanation, milestones, findings, Remedies(verdict), Limits(recording.Source, drove));
    }

    // Extended ELM set only. Oil that runs clearly warmer than the coolant while the coolant stays low is a
    // further hint that heat leaves through the radiator (thermostat open). A hint, never a part verdict.
    private static LiveFinding? OilFinding(IReadOnlyList<TelemetryFrame> frames, Point[] points)
    {
        var pairs = frames.Select(f => (Oil: Value(f, "oil"), Cool: Value(f, "coolant"), T: (f.CapturedAt - frames[0].CapturedAt).TotalMinutes))
            .Where(p => p.Oil is not null && p.Cool is not null).ToArray();
        if (pairs.Length < 5) return null;
        var late = pairs.Where(p => p.T >= pairs[^1].T - 5).ToArray();
        double oil = late.Average(p => p.Oil!.Value), cool = late.Average(p => p.Cool!.Value);
        string obs = $"Am Ende Öl {N(oil, "0")} °C, Kühlmittel {N(cool, "0")} °C.";
        if (cool < 75 && oil - cool >= 10)
            return new("Öl und Kühlmittel", FindingLevel.Abnormal, obs,
                "Das Öl wird deutlich wärmer als das Kühlmittel, während das Kühlmittel niedrig bleibt. Der Motor erzeugt also genug Wärme, sie geht aber über den Kühler verloren. Das stützt den Verdacht auf ein offen hängendes Thermostat.",
                "Thermostat prüfen lassen; vorher Kühlmittelstand prüfen.");
        if (cool < 75 && oil < 70)
            return new("Öl und Kühlmittel", FindingLevel.Notice, obs, "Auch das Öl ist noch kalt. Der Motor hatte vermutlich zu wenig Last oder Zeit zum Warmwerden.", "Länger messen oder den Fahrtest machen.");
        return new("Öl und Kühlmittel", FindingLevel.Normal, obs, "Öl- und Kühlmitteltemperatur passen zueinander.", "—");
    }

    private static double? Value(TelemetryFrame f, string key) => f.Values.SingleOrDefault(v => v.Id == key)?.Value;
    private static string N(double v, string format = "0.0") => v.ToString(format, German);
    private static bool Running(Point p) => p.Rpm is > LiveAnalysis.IdleRpmMin;

    private static ThermostatMilestone[] Milestones(Point[] points)
    {
        var running = points.Where(Running).ToArray();
        if (running.Length == 0 || running[0].C > ColdStartMaxC) return [];
        double t0 = running[0].T;
        return Targets.Where(t => t > running[0].C)
            .Select(t => new ThermostatMilestone(t, running.FirstOrDefault(p => p.C >= t) is { T: var tt } hit && hit.C >= t ? tt - t0 : null))
            .ToArray();
    }

    private static LiveFinding Sensor(Point[] points, double? ambient)
    {
        const string area = "Temperaturgeber (Plausibilität)";
        if (points.Length == 0)
            return new(area, FindingLevel.NotAssessable, "Keine Kühlmittelwerte in der Aufzeichnung.", "Ohne PID 05 ist keine Prüfung möglich.",
                "Prüfen, ob das Steuergerät die Kühlmitteltemperatur liefert (Live-Messung, Liste „Unterstützt“).");
        var bad = points.FirstOrDefault(p => p.C <= SensorOpenC || p.C >= SensorShortC);
        if (bad != default)
            return new(area, FindingLevel.Abnormal, $"Kühlmittel meldet {N(bad.C, "0")} °C.",
                bad.C <= SensorOpenC
                    ? "−40 °C ist der Wert, den Steuergeräte bei einer Unterbrechung von Geber oder Leitung ausgeben."
                    : "Ein so hoher Wert passt eher zu einem Kurzschluss in Geber oder Leitung als zu einer echten Temperatur.",
                "Stecker am Kühlmitteltemperaturgeber auf Korrosion und festen Sitz prüfen, Geber und Leitung prüfen lassen.");
        for (int i = 1; i < points.Length; i++)
            if (points[i].T - points[i - 1].T <= 0.5 && Math.Abs(points[i].C - points[i - 1].C) >= JumpC)
                return new(area, FindingLevel.Abnormal,
                    $"Sprung von {N(points[i - 1].C, "0")} auf {N(points[i].C, "0")} °C innerhalb von {N((points[i].T - points[i - 1].T) * 60, "0")} s.",
                    "So schnell ändert sich die Kühlmitteltemperatur nicht. Das deutet auf einen Wackelkontakt oder einen schadhaften Geber.",
                    "Stecker und Leitung des Gebers prüfen. Messung wiederholen und dabei am Stecker leicht wackeln lassen (Motor aus).");
        var first = points[0];
        if (first.C > ColdStartMaxC)
            return new(area, FindingLevel.NotAssessable, $"Messung beginnt bei {N(first.C, "0")} °C, keine Sprünge oder Grenzwerte.",
                "Der Vergleich mit der Ansaugluft ist nur bei kaltem Motor möglich.", "Für den Vergleich nach mindestens 6 Stunden Standzeit messen.");
        var parts = new List<string>();
        double worst = 0;
        if (first.Iat is { } iat) { parts.Add($"Ansaugluft {N(iat, "0")} °C"); worst = Math.Max(worst, Math.Abs(first.C - iat)); }
        if (ambient is { } a) { parts.Add($"außen {N(a, "0")} °C"); worst = Math.Max(worst, Math.Abs(first.C - a)); }
        if (parts.Count == 0)
            return new(area, FindingLevel.NotAssessable, $"Kühlmittel beim Start {N(first.C, "0")} °C, keine Vergleichswerte.",
                "Ohne Ansaugluft (PID 0F) oder Außentemperatur gibt es keinen Vergleich.", "Außentemperatur im Feld darüber eintragen.");
        string obs = $"Beim Start: Kühlmittel {N(first.C, "0")} °C, {string.Join(", ", parts)}.";
        return worst > 10
            ? new(area, FindingLevel.Notice, obs + $" Abweichung bis {N(worst, "0")} °C.",
                "Nach langer Standzeit sollten Kühlmittel, Ansaugluft und Außentemperatur nah beieinander liegen. Eine größere Abweichung kann vom Geber kommen, aber auch von zu kurzer Standzeit oder Sonne auf dem Motorraum.",
                "Nach einer Nacht Standzeit wiederholen. Bleibt die Abweichung, Geber prüfen lassen.")
            : new(area, FindingLevel.Normal, obs, "Die Werte passen zueinander, der Geber zeigt beim Kaltstart plausibel an.", "—");
    }

    internal static string MilestoneSummary(ThermostatMilestone[] milestones) =>
        milestones.Length > 0 ? string.Join(", ", milestones.Select(m => m.Text)) + "." : "";

    private static LiveFinding Warmup(Point[] points, ThermostatMilestone[] milestones)
    {
        const string area = "Warmlaufkurve";
        var running = points.Where(Running).ToArray();
        if (running.Length < 2)
            return new(area, FindingLevel.NotAssessable, "Motor lief während der Messung nicht.", "Ohne laufenden Motor kein Warmlauf.",
                "Kalt starten und aufzeichnen (Standtest 30 min Leerlauf oder Fahrtest 25 min).");
        if (running[0].C > ColdStartMaxC)
            return new(area, FindingLevel.NotAssessable, $"Messung beginnt mit warmem Motor ({N(running[0].C, "0")} °C).",
                "Die Warmlaufkurve lässt sich nur ab Kaltstart bewerten.", "Nach mindestens 6 Stunden Standzeit kalt starten.");
        double span = running[^1].T - running[0].T, max = running.Max(p => p.C);
        string obs = $"{N(running[0].C, "0")} → {N(running[^1].C, "0")} °C in {N(span)} min. " +
            MilestoneSummary(milestones);
        if (milestones.FirstOrDefault(m => m.TargetC == WarmC) is { Minutes: { } m80 })
            return new(area, FindingLevel.Normal, obs,
                $"Die Messung erreicht {WarmC:0} °C nach {N(m80)} min.",
                "—");
        if (span < MinWarmupMinutes)
            return new(area, FindingLevel.NotAssessable, obs, $"Für eine Aussage braucht es mindestens {MinWarmupMinutes:0} min Leerlauf ab Kaltstart.",
                "Thermostat-Test einstellen (180 Messungen alle 10 s, 30 min) und erneut messen.");
        if (Rate(running, 5) is not double rate)
            return new(area, FindingLevel.NotAssessable, obs,
                "In den letzten 5 Minuten fehlen zwei unterschiedliche Messzeitpunkte bei laufendem Motor. Der Temperaturanstieg ist nicht bestimmbar.",
                "Eine Aufzeichnung mit mehreren Messzeitpunkten im letzten Abschnitt auswerten.");
        string rateText = $" Anstieg in den letzten 5 min: {N(rate, "0.00")} °C/min.";
        if (rate < PlateauRatePerMin && max < 75)
            return new(area, FindingLevel.Abnormal, obs + rateText,
                $"Die Temperatur bleibt bei etwa {N(max, "0")} °C stehen, deutlich unter der Betriebstemperatur. Das ist das typische Bild eines Thermostats, das zu früh öffnet oder offen hängt: Das Kühlmittel fließt schon kalt durch den großen Kühler.",
                "Kühlmittelstand bei kaltem Motor prüfen. Temperaturverlauf in der Werkstatt gegenprüfen lassen.");
        if (rate < PlateauRatePerMin)
            return new(area, FindingLevel.Notice, obs + rateText,
                $"Die Temperatur bleibt knapp unter der Betriebstemperatur bei etwa {N(max, "0")} °C. Ein Diesel kann im Leerlauf bei Kälte so langsam warm werden, ein früh öffnendes Thermostat ist aber möglich.",
                "Bei milder Außentemperatur wiederholen und die Anzeige im Kombiinstrument auf der nächsten Fahrt beobachten.");
        if (span >= 25 && max < 60)
            return new(area, FindingLevel.Abnormal, obs + rateText,
                "Nach 25 min Leerlauf noch unter 60 °C. Das ist auch für einen Diesel im Winter sehr langsam.",
                "Kühlmittelstand und Thermostat prüfen lassen.");
        return new(area, FindingLevel.NotAssessable, obs + rateText,
            "Die Temperatur steigt noch. Die Messung endete, bevor sich das Thermostat zeigen konnte.",
            "Länger messen (300 Messungen alle 10 s, 50 min).");
    }

    // Rise over the trailing window in °C per minute, from the last point and the first point inside the window.
    private static double? Rate(Point[] running, double windowMinutes)
    {
        var end = running[^1];
        var start = running.First(p => p.T >= end.T - windowMinutes);
        double dt = end.T - start.T;
        return dt > 0 ? (end.C - start.C) / dt : null;
    }

    public const double MinStableMinutes = 3;

    private static LiveFinding Regulation(Point[] points)
    {
        const string area = "Regelverhalten warm";
        int warmIndex = Array.FindIndex(points, p => p.C >= WarmC);
        if (warmIndex < 0)
            return new(area, FindingLevel.NotAssessable, $"{WarmC:0} °C wurden nicht erreicht.", "Das Regelverhalten zeigt sich erst bei warmem Motor.", "—");
        var warm = points[warmIndex..];
        double peak = double.MinValue, drop = 0; Point dropAt = warm[0];
        foreach (var p in warm)
        {
            peak = Math.Max(peak, p.C);
            if (peak - p.C > drop) { drop = peak - p.C; dropAt = p; }
        }
        double min = warm.Min(p => p.C), max = warm.Max(p => p.C), span = warm[^1].T - warm[0].T;
        string obs = $"Nach Erreichen von {WarmC:0} °C: {N(min, "0")}–{N(max, "0")} °C über {N(span)} min.";
        bool driving = dropAt.Speed is > 30;
        if (drop >= DropAbnormalC)
            return new(area, FindingLevel.Abnormal, obs + $" Abfall um {N(drop, "0")} °C" + (driving ? $" bei {N(dropAt.Speed!.Value, "0")} km/h." : "."),
                driving
                    ? "Der Motor kühlt bei Fahrt deutlich ab. Das ist das klassische Zeichen eines Thermostats, das nicht mehr schließt: Fahrtwind kühlt das Kühlmittel im großen Kreislauf zu stark."
                    : "Die Temperatur fällt im warmen Zustand deutlich ab. Das passt zu einem Thermostat, das zu weit öffnet, oder zu einem unzuverlässigen Geber.",
                "Kühlmittelstand prüfen, Thermostat prüfen lassen. Heizung und Gebläse beim nächsten Test ausgeschaltet lassen.");
        if (drop >= DropNoticeC)
            return new(area, FindingLevel.Notice, obs + $" Schwankung bis {N(drop, "0")} °C.",
                "Etwas Schwankung ist normal, wenn das Thermostat öffnet und der Lüfter anläuft.", "Bei längerer Messung beobachten.");
        // Stability needs some minutes of warm data; a short snapshot of a warm engine says nothing about regulation.
        if (span < MinStableMinutes)
            return new(area, FindingLevel.NotAssessable, obs, $"Zu kurz: Ob das Thermostat regelt, zeigt sich erst nach mindestens {MinStableMinutes:0} Minuten warmer Messung.",
                "Für die Thermostat-Prüfung die Voreinstellung Standtest oder Fahrtest nutzen.");
        bool droveWarm = warm.Any(p => p.Speed is > 50);
        return new(area, FindingLevel.Normal, obs,
            droveWarm ? "Die Temperatur bleibt auch bei Fahrt über 50 km/h stabil. Das Thermostat schließt und regelt." : "Die Temperatur bleibt nach dem Warmlauf stabil. Das Thermostat regelt.",
            droveWarm ? "—" : "Ob die Temperatur auch bei Fahrt hält, zeigt der Fahrtest.");
    }

    private static LiveFinding Heat(Point[] points)
    {
        const string area = "Überhitzung";
        var valid = points.Where(p => p.C > SensorOpenC && p.C < SensorShortC).ToArray();
        if (valid.Length == 0)
            return new(area, FindingLevel.NotAssessable, "Keine gültigen Kühlmittelwerte.", "—", "—");
        double max = valid.Max(p => p.C);
        if (max >= OverheatC)
            return new(area, FindingLevel.Abnormal, $"Höchstwert {N(max, "0")} °C.",
                "Das ist zu heiß. Mögliche Ursachen sind Kühlmittelmangel, ein Thermostat, das nicht öffnet, ein Lüfter, der nicht anläuft, oder die Wasserpumpe.",
                "Motor abstellen und abkühlen lassen. Kühlmittelbehälter nicht heiß öffnen. Erst nach Prüfung in der Werkstatt weiterfahren.");
        if (max >= HotNoticeC)
            return new(area, FindingLevel.Notice, $"Höchstwert {N(max, "0")} °C.",
                "Etwas über dem üblichen Bereich. Bei Motoren mit kennfeldgesteuertem Thermostat in Teillast möglich, im Leerlauf eher ungewöhnlich.",
                "Beobachten, ob der Kühlerlüfter anläuft.");
        return new(area, FindingLevel.Normal, $"Höchstwert {N(max, "0")} °C.", "Keine Überhitzung.", "—");
    }

    private static LiveFinding FaultCodes(IReadOnlyList<string>? codes, out List<ThermostatVerdict> hints)
    {
        const string area = "Fehlerspeicher";
        hints = [];
        if (codes is null)
            return new(area, FindingLevel.NotAssessable, "Fehlerspeicher wurde für diese Auswertung nicht gelesen.",
                "Das Motorsteuergerät überwacht das Thermostat selbst und speichert bei Bedarf P0128.",
                "Im Bericht prüfen, welche Fehlercodelisten der Messung zugeordnet sind.");
        var relevant = codes.Distinct(StringComparer.Ordinal).Where(Codes.ContainsKey).ToArray();
        if (relevant.Length == 0)
            return new(area, FindingLevel.Normal,
                codes.Count == 0 ? "In den vorliegenden Listen kein Code." : $"Unter {codes.Count} Code(s) kein Treffer für diese Prüfung.",
                "Ein fehlender Code schließt eine Störung nicht aus.", "—");
        foreach (var c in relevant) hints.Add(Codes[c].Hint);
        var level = relevant.Any(c => Codes[c].Level == FindingLevel.Abnormal) ? FindingLevel.Abnormal : FindingLevel.Notice;
        return new(area, level, string.Join("; ", relevant.Select(c => $"{c} {Codes[c].Text}")) + ".",
            relevant.Contains("P0128")
                ? "Das Motorsteuergerät hat selbst festgestellt, dass der Motor nicht warm genug wird. Häufigste Ursache ist das Thermostat, seltener der Temperaturgeber."
                : "Das Steuergerät meldet einen Fehler im Kühlsystem oder am Temperaturgeber.",
            "Code und Messung gemeinsam bewerten. OBDetektiv löscht keine Codes. Nach einer Reparatur erlischt die Warnung nach einigen fehlerfreien Fahrten oder wird in der Werkstatt gelöscht.");
    }

    private static ThermostatVerdict Decide(LiveFinding sensor, LiveFinding warmup, LiveFinding regulation, LiveFinding heat, List<ThermostatVerdict> codeHints)
    {
        if (heat.Level == FindingLevel.Abnormal || codeHints.Contains(ThermostatVerdict.Overheating)) return ThermostatVerdict.Overheating;
        if (sensor.Level == FindingLevel.Abnormal || codeHints.Contains(ThermostatVerdict.SensorSuspected)) return ThermostatVerdict.SensorSuspected;
        if (warmup.Level == FindingLevel.Abnormal || regulation.Level == FindingLevel.Abnormal || codeHints.Contains(ThermostatVerdict.StuckOpenSuspected))
            return ThermostatVerdict.StuckOpenSuspected;
        if (warmup.Level == FindingLevel.Notice || regulation.Level == FindingLevel.Notice || sensor.Level == FindingLevel.Notice || heat.Level == FindingLevel.Notice)
            return ThermostatVerdict.Borderline;
        if (warmup.Level == FindingLevel.Normal || regulation.Level == FindingLevel.Normal) return ThermostatVerdict.NoFinding;
        return ThermostatVerdict.NotAssessable;
    }

    private static (string, string) Headline(ThermostatVerdict verdict, ThermostatVerdict measured, int pointCount, LiveFinding codes)
    {
        if (measured != verdict)
        {
            string current = measured switch
            {
                ThermostatVerdict.NoFinding => "Die aktuelle Temperaturkurve ist unauffällig. Sie bestätigt den Verdacht in diesem Zeitraum nicht.",
                ThermostatVerdict.NotAssessable => "Die aktuelle Messung reicht für eine Gegenprüfung nicht aus.",
                _ => $"Die aktuelle Messung ergibt einen anderen Befund ({VerdictText(measured)})."
            };
            string title = verdict == ThermostatVerdict.Overheating
                ? "Überhitzung im Fehlerspeicher gemeldet"
                : "Hinweis aus dem Fehlerspeicher · " + VerdictText(verdict);
            return (title, $"{codes.Observation} {current} Erfassungszeit und Betriebsbedingungen des Codes mit der Messung abgleichen.");
        }
        string text = VerdictText(verdict);
        string why = verdict switch
        {
            ThermostatVerdict.NoFinding => "Der Motor wurde warm und die Temperatur blieb danach stabil.",
            ThermostatVerdict.Borderline => "Einzelne Werte liegen im Grenzbereich. Eine zweite Messung unter gleichen Bedingungen schafft Klarheit.",
            ThermostatVerdict.StuckOpenSuspected => "Der Motor erreicht oder hält die Betriebstemperatur nicht. Das ist der häufigste Thermostatfehler und passt zu einer Temperaturanzeige, die nicht konstant auf 90 steht.",
            ThermostatVerdict.SensorSuspected => "Der Temperaturwert selbst ist nicht plausibel. Vor einem Thermostattausch erst Geber und Leitung prüfen.",
            ThermostatVerdict.Overheating => "Die Temperatur steigt über den sicheren Bereich. Das ist dringender als ein zu kalter Motor.",
            _ => pointCount == 0 ? "Keine Kühlmittelwerte." : "Die Messung reicht für eine Aussage nicht aus (kein Kaltstart, zu kurz oder Motor aus)."
        };
        return (text, why);
    }

    public static IReadOnlyList<string> Remedies(ThermostatVerdict verdict) => verdict switch
    {
        ThermostatVerdict.StuckOpenSuspected =>
        [
            "Kühlmittelstand bei kaltem Motor prüfen (zwischen MIN und MAX). Zu wenig Kühlmittel kann ein ähnliches Bild erzeugen und muss zuerst behoben werden.",
            "Temperaturgeber und Kühlkreislauf in der Werkstatt prüfen lassen. Ein berührungsloser Schlauchtest nach Herstellervorgabe kann beim Abgleich mit dem Messwert helfen.",
            "Vor einem Teiletausch den Verdacht unabhängig bestätigen lassen. Für einen späteren Vergleich Starttemperatur, Außentemperatur und Heizungsbetrieb dokumentieren."
        ],
        ThermostatVerdict.SensorSuspected =>
        [
            "Temperaturgeber, Steckverbindung und Leitung in der Werkstatt nach Herstellervorgabe prüfen lassen.",
            "Danach den Thermostat-Test wiederholen, denn erst mit plausiblem Geber lässt sich das Thermostat beurteilen."
        ],
        ThermostatVerdict.Overheating =>
        [
            "Motor abstellen und abkühlen lassen. Ausgleichsbehälter nicht öffnen, solange der Motor heiß ist.",
            "Kalt den Kühlmittelstand prüfen und nach Undichtigkeiten unter dem Auto und an Schläuchen suchen.",
            "In der Werkstatt Kühlerlüfter, Thermostat (öffnet nicht), Wasserpumpe und Kühler prüfen lassen.",
            "Nicht weiterfahren, bevor die Ursache bekannt ist."
        ],
        ThermostatVerdict.Borderline =>
        [
            "Test unter gleichen Bedingungen wiederholen: mindestens 6 Stunden Standzeit, Heizung und Gebläse aus, Außentemperatur eintragen.",
            "Auf der nächsten Fahrt die Temperaturanzeige beobachten. Fällt sie auf der Landstraße oder Autobahn unter 90, spricht das für ein offenes Thermostat.",
            "Kühlmittelstand prüfen."
        ],
        ThermostatVerdict.NoFinding =>
        [
            "Kein Handlungsbedarf aus dieser Messung.",
            "Fällt die Anzeige trotzdem bei Fahrt ab, den Fahrtest machen (kalt starten, 25 min Landstraße oder Autobahn). Ein Thermostat kann im Stand reichen und bei Fahrt trotzdem zu weit offen sein."
        ],
        _ =>
        [
            "Ablauf aus der Anleitung einhalten: Auto mindestens 6 Stunden stehen lassen, Fehlerspeicher lesen, dann Standtest (30 min Leerlauf) oder Fahrtest (25 min Fahrt) ab Kaltstart."
        ]
    };

    private static IReadOnlyList<string> Limits(string source, bool drove)
    {
        var limits = new List<string>
        {
            "Grenzwerte sind allgemeine Erfahrungswerte für Pkw, keine Herstellervorgaben. Das Ergebnis ist ein Verdacht für die nächste Prüfung, kein Bauteilbefund.",
            drove
                ? "Fahrtaufzeichnung: Heizung, Außentemperatur, Geschwindigkeit und Steigungen beeinflussen den Verlauf. Für einen Vergleich dieselbe Strecke wählen."
                : "Standmessung: Ob der Motor bei Fahrt abkühlt, zeigt erst der Fahrtest (Aufzeichnung während der Fahrt) oder die Anzeige im Kombiinstrument.",
            "Die Temperaturanzeige im Kombiinstrument ist bei vielen Audi-Modellen gedämpft und steht über einen breiten Bereich auf 90. Fällt der Zeiger sichtbar darunter, ist das Kühlmittel deutlich kälter."
        };
        if (source is "simulation" or ElmLive.SimulationSource)
            limits.Insert(0, "SIMULATION · erfundene Werte, kein Befund über ein echtes Fahrzeug.");
        else if (source == ExternalMeasurements.Source)
            limits.Insert(0, "Importierte Messwerte · Herkunft und Fahrzeug nicht geprüft.");
        else
            limits.Insert(0, "Fahrzeugmessung · Fahrzeugidentität nicht automatisch geprüft. Außentemperatur, Heizung und Standzeit mit dokumentieren.");
        return limits;
    }
}
