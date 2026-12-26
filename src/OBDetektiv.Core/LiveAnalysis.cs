namespace OBDetektiv.Core;

// Plain-language checks for one recording of standard OBD values. All limits are generic,
// documented heuristics for passenger cars, not manufacturer specifications. A finding marks
// something to check next; it never names a failed part.
public enum FindingLevel { Normal, Notice, Abnormal, NotAssessable }

public sealed record LiveFinding(string Area, FindingLevel Level, string Observation, string Meaning, string NextStep)
{
    public string LevelText => Level switch
    {
        FindingLevel.Normal => "unauffällig",
        FindingLevel.Notice => "beobachten",
        FindingLevel.Abnormal => "auffällig",
        _ => "nicht bewertbar"
    };
}

public sealed record LiveAnalysisResult(string Source, int Frames, double DurationSeconds, IReadOnlyList<LiveFinding> Findings, IReadOnlyList<string> Limits);

public static class LiveAnalysis
{
    public const double IdleRpmMin = 500, IdleRpmMax = 1200;

    public static LiveAnalysisResult Analyze(TelemetryRecording recording, EngineKind engine = EngineKind.Unknown,
        double? displacementLiters = null, bool? turbo = null)
    {
        Telemetry.Validate(recording);
        var frames = recording.Frames;
        double duration = (frames[^1].CapturedAt - frames[0].CapturedAt).TotalSeconds;
        var findings = new List<LiveFinding>
        {
            DataQuality(frames),
            Voltage(frames),
            Coolant(frames, duration),
            Idle(frames),
            Manifold(frames, engine, frames.Any(f => Value(f, "speed") is > 0)),
            Airflow(frames, engine, displacementLiters)
        };
        // Only for recordings made while driving: charge pressure under load.
        if (frames.Any(f => Value(f, "speed") is > 0)) findings.Add(Boost(frames, engine, turbo));
        // Extended ELM set only: mixture adaptation, oil temperature, EGR.
        if (frames.Any(f => f.Values.Any(v => v.Id is "stft1" or "ltft1"))) findings.Add(Mixture(frames));
        if (frames.Any(f => f.Values.Any(v => v.Id == "oil" && v.Value is not null))) findings.Add(Oil(frames));
        if (frames.Count(f => Value(f, "speed") is >= 5) >= 5) findings.Add(Consumption(frames, engine));
        if (TripSummary.Finding(frames) is { } trip) findings.Insert(1, trip);
        if (KeyOn(frames) is { } keyOn) findings.Add(keyOn);
        var limits = new List<string>
        {
            "Grenzwerte sind allgemeine Erfahrungswerte für Pkw, keine Herstellervorgaben. Ein auffälliger Wert ist ein Hinweis für die nächste Prüfung, kein Bauteilbefund.",
            "Die Spannung stammt vom Motorsteuergerät (PID 42) und kann einige Zehntel Volt von der Batteriespannung abweichen."
        };
        if (recording.Source is "simulation" or ElmLive.SimulationSource)
            limits.Insert(0, "SIMULATION · erfundene Werte, kein Befund über ein echtes Fahrzeug.");
        else if (recording.Source == ExternalMeasurements.Source)
            limits.Insert(0, "Importierte Messwerte · Herkunft und Fahrzeug nicht geprüft.");
        else
            limits.Insert(0, "Fahrzeugmessung · Fahrzeugidentität nicht automatisch geprüft. Bedingungen (Außentemperatur, Heizung, Verbraucher) mit dokumentieren.");
        return new(recording.Source, frames.Count, duration, findings, limits);
    }

    private static double? Value(TelemetryFrame f, string key) => f.Values.Single(v => v.Id == key).Value;
    private static double[] Series(IEnumerable<TelemetryFrame> frames, string key) =>
        frames.Select(f => Value(f, key)).OfType<double>().ToArray();
    private static string N(double v, string format = "0.0") => v.ToString(format, System.Globalization.CultureInfo.GetCultureInfo("de-DE"));

    private static double? Opt(TelemetryFrame f, string key) => f.Values.FirstOrDefault(v => v.Id == key)?.Value;

    // Average consumption while driving, like a trip computer. Measured with PID 5E (engine fuel rate);
    // for a petrol engine without 5E estimated from the air mass at lambda 1. Diesel runs lean, so the
    // air mass says nothing about its fuel: without 5E it is not assessed. Information only, no limit.
    public const double PetrolDensityGramsPerLitre = 745, Stoichiometric = 14.7;
    private static LiveFinding Consumption(IReadOnlyList<TelemetryFrame> frames, EngineKind engine)
    {
        const string area = "Verbrauch (Bordcomputer)";
        var driving = frames.Where(f => Value(f, "speed") is >= 5).ToArray();
        var rated = driving.Where(f => Opt(f, "fuel-rate") is not null).ToArray();
        string kind; double[] rates; double[] speeds;
        if (rated.Length >= 5)
        {
            kind = "gemessen (PID 5E)";
            rates = rated.Select(f => Opt(f, "fuel-rate")!.Value).ToArray(); speeds = rated.Select(f => Value(f, "speed")!.Value).ToArray();
        }
        else if (engine == EngineKind.Petrol && driving.Count(f => Value(f, "maf") is > 0) >= 5)
        {
            kind = "geschätzt aus der Luftmasse (Benziner, Lambda 1)";
            var withMaf = driving.Where(f => Value(f, "maf") is > 0).ToArray();
            rates = withMaf.Select(f => Value(f, "maf")!.Value * 3600 / (Stoichiometric * PetrolDensityGramsPerLitre)).ToArray();
            speeds = withMaf.Select(f => Value(f, "speed")!.Value).ToArray();
        }
        else
            return new(area, FindingLevel.NotAssessable, "Kein Kraftstoffverbrauch (PID 5E) mitgelesen.",
                engine == EngineKind.Petrol ? "Zu wenige Fahrwerte mit Luftmasse." : "Ohne PID 5E lässt sich der Verbrauch nur beim Benziner aus der Luftmasse schätzen. Ein Diesel läuft mit Luftüberschuss; seine Luftmasse sagt nichts über den Kraftstoff. Motorart im Fahrzeugprofil eintragen.",
                "Fahrt mit erweiterten Werten aufzeichnen; nicht jedes Steuergerät bietet PID 5E an.");
        double perHundred = rates.Average() / speeds.Average() * 100;
        var idleRates = frames.Where(f => Value(f, "speed") is 0 && Value(f, "rpm") is >= IdleRpmMin and <= IdleRpmMax && Opt(f, "fuel-rate") is not null).Select(f => Opt(f, "fuel-rate")!.Value).ToArray();
        string idle = idleRates.Length >= 3 ? $" Leerlauf {N(idleRates.Average())} l/h." : "";
        return new(area, FindingLevel.Normal, $"Etwa {N(perHundred)} l/100 km bei durchschnittlich {N(speeds.Average(), "0")} km/h ({driving.Length} Fahrwerte), {kind}.{idle}",
            "Nur ein Abschnitt dieser Aufzeichnung, kein Langzeitverbrauch. Hängt stark von Strecke, Steigung und Fahrweise ab.", "—");
    }

    // Ignition on, engine off: nothing moves air or heat, so related sensors must agree. Intake pressure
    // equals barometric pressure; after a long rest coolant, intake air, outside air and oil are close.
    // Generic plausibility, no limit from a manufacturer. Only when the recording has frames with rpm 0.
    public const double KeyOnPressureNoticeKpa = 5, KeyOnPressureAbnormalKpa = 10, KeyOnColdMaxC = 40, KeyOnSpreadNoticeC = 10;
    private static LiveFinding? KeyOn(IReadOnlyList<TelemetryFrame> frames)
    {
        const string area = "Sensorabgleich (Zündung an, Motor aus)";
        var off = frames.Where(f => Value(f, "rpm") is 0 && Value(f, "speed") is 0).ToArray();
        if (off.Length == 0) return null;
        var obs = new List<string>(); var bad = new List<string>(); var notice = new List<string>();
        // Compare only within a frame. Opposite errors in different frames must not cancel.
        var pairs = off.Select(f => (Map: Value(f, "map"), Baro: Opt(f, "baro")))
            .Where(p => p.Map.HasValue && p.Baro.HasValue)
            .Select(p => (Map: p.Map!.Value, Baro: p.Baro!.Value)).ToArray();
        if (pairs.Length > 0)
        {
            double d = pairs.Average(p => Math.Abs(p.Map - p.Baro));
            obs.Add($"{pairs.Length} Druckpaar(e), mittlere absolute Abweichung {N(d)} kPa");
            string difference = $"Saugrohrdruck und Luftdruck weichen im Mittel um {N(d, "0")} kPa voneinander ab";
            if (d > KeyOnPressureAbnormalKpa) bad.Add(difference + ". Zuordnung und Druckmessung prüfen");
            else if (d > KeyOnPressureNoticeKpa) notice.Add(difference);
        }
        else if (off.Any(f => Value(f, "map") is not null))
            obs.Add(off.Any(f => Opt(f, "baro") is not null)
                ? "Saugrohrdruck und Luftdruck liegen in getrennten Messrahmen vor"
                : "Kein Luftdruck zum Vergleich, PID 33 fehlt");
        else if (off.Any(f => Opt(f, "baro") is not null)) obs.Add("Kein Saugrohrdruck zum Vergleich");
        var first = off[0];
        var temps = new (string Label, double? V)[] { ("Kühlmittel", Value(first, "coolant")), ("Ansaugluft", Value(first, "iat")), ("außen", Opt(first, "ambient")), ("Öl", Opt(first, "oil")) }
            .Where(t => t.V is not null).Select(t => (t.Label, V: t.V!.Value)).ToArray();
        bool tempsJudged = false;
        if (temps.Length >= 2)
        {
            obs.Add(string.Join(", ", temps.Select(t => $"{t.Label} {N(t.V, "0")} °C")));
            if (temps[0].Label == "Kühlmittel" && temps[0].V <= KeyOnColdMaxC)
            {
                tempsJudged = true;
                double spread = temps.Max(t => t.V) - temps.Min(t => t.V);
                if (spread > KeyOnSpreadNoticeC) notice.Add($"Die Temperaturen liegen {N(spread, "0")} °C auseinander. Nach einer Nacht Standzeit sollten sie nah beieinander sein; Sonne auf dem Motorraum oder kurze Standzeit erklären das auch, ein falsch messender Geber ist möglich");
            }
        }
        if (obs.Count == 0) return null;
        string observation = string.Join(". ", obs) + ".";
        if (bad.Count > 0) return new(area, FindingLevel.Abnormal, observation, string.Join(". ", bad.Concat(notice)) + ".", "Sensor und Leitung prüfen lassen; den Abgleich nach einer Nacht Standzeit wiederholen.");
        if (notice.Count > 0) return new(area, FindingLevel.Notice, observation, string.Join(". ", notice) + ".", "Nach mindestens 6 Stunden Standzeit mit Zündung an wiederholen, bevor der Motor startet.");
        if (pairs.Length == 0 && !tempsJudged)
            return new(area, FindingLevel.NotAssessable, observation, "Es fehlt ein vergleichbares Druck- oder Temperaturpaar.",
                "Für den Vergleich Messwerte im selben Messrahmen bei kaltem, stehendem Motor erfassen.");
        string meaning = (pairs.Length > 0, tempsJudged) switch
        {
            (true, true) => "Druck- und Temperaturvergleich unauffällig.",
            (true, false) => "Druckvergleich unauffällig.",
            _ => "Temperaturvergleich unauffällig."
        };
        if (!tempsJudged && temps.Length >= 2) meaning += " Die Temperaturen sind nur bei kaltem Motor vergleichbar.";
        return new(area, FindingLevel.Normal, observation, meaning, "—");
    }

    // Total fuel adaptation (short + long term) with a warm engine. Generic heuristic: within ±10 % is normal.
    private static LiveFinding Mixture(IReadOnlyList<TelemetryFrame> frames)
    {
        const string area = "Gemisch (Gemischkorrektur)";
        var warm = frames.Where(f => Value(f, "coolant") is >= 70 && Value(f, "rpm") is > IdleRpmMin).ToArray();
        double? Total(TelemetryFrame f, string bank) => Opt(f, "stft" + bank) is { } s && Opt(f, "ltft" + bank) is { } l ? s + l : null;
        var b1 = warm.Select(f => Total(f, "1")).OfType<double>().OrderBy(x => x).ToArray();
        var b2 = warm.Select(f => Total(f, "2")).OfType<double>().OrderBy(x => x).ToArray();
        if (b1.Length < 5)
            return new(area, FindingLevel.NotAssessable, $"{b1.Length} Werte mit warmem Motor.", "Die Gemischkorrektur ist erst mit warmem Motor (über 70 °C) aussagekräftig.", "Mit warmem Motor im Leerlauf und bei 2500 1/min messen.");
        double m1 = b1[b1.Length / 2];
        double? m2 = b2.Length >= 5 ? b2[b2.Length / 2] : null;
        string obs = $"Summe aus Kurz- und Langzeitkorrektur Bank 1: {N(m1, "+0.0;-0.0;0")} %" + (m2 is { } x ? $", Bank 2: {N(x, "+0.0;-0.0;0")} %" : "") + $" (Median aus {b1.Length} warmen Werten).";
        double worst = Math.Max(Math.Abs(m1), Math.Abs(m2 ?? 0));
        double side = Math.Abs(m1) >= Math.Abs(m2 ?? 0) ? m1 : m2!.Value;
        string meaning = side > 0
            ? "Das Steuergerät gibt mehr Kraftstoff zu, weil es zu viel Luft sieht oder zu wenig Kraftstoff ankommt: typisch Falschluft (Schläuche, Ansaugtrakt, Kurbelgehäuseentlüftung), Luftmassenmesser oder Kraftstoffdruck."
            : "Das Steuergerät nimmt Kraftstoff weg: typisch zu hoher Kraftstoffdruck, undichte Einspritzdüsen, Tankentlüftung oder ein falsch messender Sensor.";
        if (worst > 20) return new(area, FindingLevel.Abnormal, obs, meaning, "Ansaugtrakt auf Falschluft prüfen, Luftmassenmesser und Kraftstoffdruck prüfen lassen.");
        if (worst > 10) return new(area, FindingLevel.Notice, obs, meaning, "Im Leerlauf und bei 2500 1/min vergleichen: Ist es nur im Leerlauf so, spricht das für Falschluft.");
        if (m2 is { } y && Math.Abs(m1 - y) > 10)
            return new(area, FindingLevel.Notice, obs, "Die beiden Zylinderbänke werden unterschiedlich korrigiert. Das deutet auf ein Problem nur einer Seite hin, etwa Falschluft oder eine Lambdasonde.", "Bank mit der größeren Korrektur prüfen lassen.");
        return new(area, FindingLevel.Normal, obs, "Das Gemisch wird nur wenig nachgeregelt.", "—");
    }

    private static LiveFinding Oil(IReadOnlyList<TelemetryFrame> frames)
    {
        const string area = "Motoröl";
        var oil = frames.Select(f => Opt(f, "oil")).OfType<double>().ToArray();
        double max = oil.Max();
        string obs = $"Öltemperatur {N(oil.Min(), "0")}–{N(max, "0")} °C.";
        if (max >= 140) return new(area, FindingLevel.Abnormal, obs, "Sehr heißes Öl. Das kann den Motor schädigen.", "Last reduzieren, Ölstand und Kühlung prüfen lassen.");
        if (max >= 125) return new(area, FindingLevel.Notice, obs, "Hohe Öltemperatur, bei langer Volllast noch möglich.", "Ölstand prüfen; bei normaler Fahrt wiederholen.");
        return new(area, FindingLevel.Normal, obs, "Öltemperatur unauffällig.", "—");
    }

    private static LiveFinding DataQuality(IReadOnlyList<TelemetryFrame> frames)
    {
        int total = frames.Sum(f => f.Values.Count);
        var missing = frames.SelectMany(f => f.Values).Where(v => v.Value is null).ToArray();
        var keys = frames.SelectMany(f => f.Values.Select(v => v.Id)).Distinct().ToArray();
        var unsupportedKeys = keys.Where(k => frames.All(f => f.Values.FirstOrDefault(v => v.Id == k) is not { } m || m.Quality == "unsupported")).ToArray();
        var unsupported = unsupportedKeys.Select(k => ObdMode01.Find(k)?.Label ?? k).ToArray();
        int gaps = missing.Length - frames.Sum(f => f.Values.Count(v => unsupportedKeys.Contains(v.Id)));
        string obs = $"{frames.Count} Messungen, {total - missing.Length} von {total} Werten vorhanden.";
        if (unsupported.Length > 0) obs += $" Nicht unterstützt: {string.Join(", ", unsupported)}.";
        return gaps > 0
            ? new("Datenqualität", FindingLevel.Notice, obs + $" {gaps} Lücken bei unterstützten Werten.",
                "Lücken bedeuten keine Antwort, nicht den Wert 0.", "Bei vielen Lücken Kabel, Stecker und Versorgung prüfen und neu messen.")
            : new("Datenqualität", FindingLevel.Normal, obs, "Alle unterstützten Werte lückenlos erfasst.", "—");
    }

    private static LiveFinding Voltage(IReadOnlyList<TelemetryFrame> frames)
    {
        const string area = "Bordnetz / Batterie";
        var running = frames.Where(f => Value(f, "rpm") is > IdleRpmMin).ToArray();
        var off = frames.Where(f => Value(f, "rpm") is 0).ToArray();
        double[] runV = Series(running, "voltage"), offV = Series(off, "voltage");
        if (runV.Length == 0 && offV.Length == 0)
            return new(area, FindingLevel.NotAssessable, "Keine Spannungswerte mit bekanntem Motorzustand.",
                "Ohne PID 42 oder Drehzahl lässt sich die Spannung nicht einordnen.", "Batteriespannung mit einem Multimeter messen.");
        if (runV.Length >= 3)
        {
            double mean = runV.Average(), min = runV.Min(), max = runV.Max();
            string obs = $"Motor läuft: Mittel {N(mean, "0.00")} V (min {N(min, "0.00")}, max {N(max, "0.00")}).";
            if (mean < 13.2)
                return new(area, FindingLevel.Abnormal, obs, "Ladespannung unter etwa 13,2 V: Die Batterie wird bei laufendem Motor kaum geladen.",
                    "Ladespannung direkt an der Batterie messen, Keilriemen und Lichtmaschine prüfen lassen.");
            if (max > 14.9)
                return new(area, FindingLevel.Abnormal, obs, "Spannung über etwa 14,9 V: mögliche Überladung.",
                    "Spannung an der Batterie messen, Laderegler prüfen lassen.");
            if (max - min > 0.8)
                return new(area, FindingLevel.Notice, obs, "Spannung schwankt um mehr als 0,8 V.",
                    "Mit eingeschalteten und ausgeschalteten Verbrauchern vergleichen.");
            return new(area, FindingLevel.Normal, obs, "Ladespannung im üblichen Bereich von etwa 13,2–14,9 V.", "—");
        }
        if (offV.Length == 0)
            return new(area, FindingLevel.NotAssessable, $"Nur {runV.Length} Spannungswert(e) bei laufendem Motor.",
                "Für die Auswertung fehlen weitere Messwerte.", "Mindestens drei Spannungswerte bei laufendem Motor erfassen.");
        double meanOff = offV.Average();
        string offObs = $"Motor aus, Zündung an: Mittel {N(meanOff, "0.00")} V.";
        if (meanOff < 12.0)
            return new(area, FindingLevel.Abnormal, offObs, "Unter etwa 12,0 V ist die Batterie deutlich entladen. Bei so niedriger Spannung können Steuergeräte Funktionen abschalten, auch den Tempomaten.",
                "Batterie laden und Ruhespannung nach einigen Stunden messen. Bei Bedarf Batterietest in der Werkstatt.");
        if (meanOff < 12.4)
            return new(area, FindingLevel.Notice, offObs, "Zwischen etwa 12,0 und 12,4 V ist die Batterie nur teilweise geladen. Mit Zündung an liegt der Wert etwas niedriger als die Ruhespannung.",
                "Nach einer längeren Fahrt erneut messen; zusätzlich mit laufendem Motor messen.");
        return new(area, FindingLevel.Normal, offObs, "Batteriespannung mit Zündung an im üblichen Bereich.", "Zusätzlich mit laufendem Motor messen, um die Ladung zu prüfen.");
    }

    private static LiveFinding Coolant(IReadOnlyList<TelemetryFrame> frames, double duration)
    {
        const string area = "Kühlmittel / Warmlauf";
        var points = frames.Select(f => (t: (f.CapturedAt - frames[0].CapturedAt).TotalMinutes, c: Value(f, "coolant"), rpm: Value(f, "rpm")))
            .Where(p => p.c is not null).Select(p => (p.t, c: p.c!.Value, p.rpm)).ToArray();
        if (points.Length < 2)
            return new(area, FindingLevel.NotAssessable, "Zu wenige Kühlmittelwerte.", "Kein Verlauf erkennbar.", "Längere Messung mit laufendem Motor aufzeichnen.");
        double first = points[0].c, last = points[^1].c, max = points.Max(p => p.c);
        bool runningAll = points.All(p => p.rpm is > IdleRpmMin);
        double minutes = duration / 60;
        string obs = $"{N(first)} → {N(last)} °C in {N(minutes)} min (Maximum {N(max)} °C).";
        double peakAfterWarm = 0, earlierMax = double.NegativeInfinity;
        foreach (var point in points)
        {
            if (earlierMax >= ThermostatAnalysis.WarmC)
                peakAfterWarm = Math.Max(peakAfterWarm, earlierMax - point.c);
            earlierMax = Math.Max(earlierMax, point.c);
        }
        if (peakAfterWarm >= 8)
            return new(area, FindingLevel.Abnormal, obs + $" Nach Erreichen von 80 °C fällt die Temperatur um {N(peakAfterWarm)} °C.",
                "Ein deutlicher Abfall im warmen Zustand passt zu einem Thermostat, das zu früh oder dauerhaft öffnet, oder zu einem unzuverlässigen Sensor.",
                "Mit gleicher Drehzahl und ausgeschalteter Heizung wiederholen. Danach Thermostat und Temperaturgeber prüfen lassen.");
        if (max >= 80)
            return new(area, FindingLevel.Normal, obs, "Betriebstemperatur von etwa 80–95 °C erreicht.", "—");
        if (!runningAll)
            return new(area, FindingLevel.NotAssessable, obs, "Der Motor lief nicht durchgehend, daher ist der Warmlauf nicht bewertbar.",
                "Kalt starten, im Leerlauf bei ausgeschalteter Heizung 15–20 min aufzeichnen.");
        if (first > 60)
            return new(area, FindingLevel.NotAssessable, obs, "Die Messung beginnt bereits mit warmem Motor.", "Für den Warmlauf bei kaltem Motor beginnen.");
        double rate = minutes > 0 ? (last - first) / minutes : 0;
        if (minutes >= 15 && max < 70)
            return new(area, FindingLevel.Abnormal, obs + $" Anstieg etwa {N(rate)} °C/min.",
                "Nach 15 min Leerlauf unter 70 °C. Das passt zu einem Thermostat, das zu früh oder dauerhaft öffnet. Ein Diesel wärmt sich im Leerlauf allerdings langsam auf, besonders im Winter.",
                "Außentemperatur notieren und den Verlauf mit einer zweiten Messung vergleichen. Bei gleichem Ergebnis Thermostat prüfen lassen.");
        return new(area, FindingLevel.NotAssessable, obs + $" Anstieg etwa {N(rate)} °C/min.",
            "Für eine Aussage zum Thermostat ist die Messung zu kurz.", "Kalt starten und mindestens 15–20 min im Leerlauf aufzeichnen (z. B. 120 Messungen alle 10 s).");
    }

    private static LiveFinding Idle(IReadOnlyList<TelemetryFrame> frames)
    {
        const string area = "Leerlauf";
        var idle = frames.Where(f => Value(f, "rpm") is >= IdleRpmMin and <= IdleRpmMax && Value(f, "speed") is 0)
            .Select(f => Value(f, "rpm")!.Value).ToArray();
        if (idle.Length < 5)
            return new(area, FindingLevel.NotAssessable, $"{idle.Length} Leerlaufwerte.", "Zu wenige Messungen im Leerlauf.", "Motor im Leerlauf mindestens 10 Messungen aufzeichnen.");
        double mean = idle.Average(), sd = Math.Sqrt(idle.Sum(v => (v - mean) * (v - mean)) / (idle.Length - 1));
        string obs = $"Mittel {N(mean, "0")} 1/min, Streuung ±{N(sd, "0")} 1/min aus {idle.Length} Werten.";
        if (sd > 50)
            return new(area, FindingLevel.Abnormal, obs, "Die Drehzahl schwankt im Leerlauf deutlich.",
                "Mit warmem Motor und ohne Verbraucher wiederholen. Bei gleichem Bild Laufruhe der Zylinder in der Werkstatt prüfen lassen.");
        if (sd > 25)
            return new(area, FindingLevel.Notice, obs, "Leichte Schwankung. Bei kaltem Motor und mit Verbrauchern ist das noch üblich.", "Mit warmem Motor wiederholen.");
        return new(area, FindingLevel.Normal, obs, "Ruhiger Leerlauf.", "—");
    }

    private static LiveFinding Manifold(IReadOnlyList<TelemetryFrame> frames, EngineKind engine, bool driving)
    {
        const string area = "Saugrohrdruck / Ladedruck";
        var idle = frames.Where(f => Value(f, "rpm") is >= IdleRpmMin and <= IdleRpmMax && Value(f, "speed") is 0).Select(f => Value(f, "map")).OfType<double>().ToArray();
        var off = frames.Where(f => Value(f, "rpm") is 0).Select(f => Value(f, "map")).OfType<double>().ToArray();
        if (off.Length > 0 && idle.Length == 0)
        {
            double p = off.Average();
            return p is >= 80 and <= 106
                ? new(area, FindingLevel.Normal, $"Motor aus: {N(p, "0")} kPa.", "Entspricht etwa dem Luftdruck der Umgebung.", "Ladedruck lässt sich nur unter Last bewerten, nicht im Stand.")
                : new(area, FindingLevel.Abnormal, $"Motor aus: {N(p, "0")} kPa.", "Mit stehendem Motor sollte der Sensor etwa den Umgebungsluftdruck zeigen (ca. 80–106 kPa).",
                    "Ladedrucksensor und Leitung prüfen lassen.");
        }
        if (idle.Length < 3)
            return new(area, FindingLevel.NotAssessable, "Keine Werte im Leerlauf.", "Ohne Leerlaufwerte keine Einordnung des Leerlaufdrucks.",
                driving ? "Ladedruck unter Last: siehe eigenen Befund." : "Ladedruck lässt sich nur unter Last bewerten, nicht im Stand.");
        double mean = idle.Average();
        string obs = $"Leerlauf: Mittel {N(mean, "0")} kPa.";
        string load = driving ? "Ladedruck unter Last: siehe eigenen Befund." : "Der Ladedruck unter Last lässt sich nur bei einer Fahrt prüfen. Das ist bewusst nicht Teil der Standprüfung.";
        // Diesel engines run unthrottled (near ambient pressure); petrol engines draw a vacuum at idle (about 20–55 kPa).
        bool dieselLike = mean is >= 85 and <= 115, petrolLike = mean is >= 20 and <= 55;
        return (engine, dieselLike, petrolLike) switch
        {
            (EngineKind.Diesel, true, _) or (EngineKind.Unknown, true, _) => new(area, FindingLevel.Normal, obs, "Beim Diesel liegt der Saugrohrdruck im Leerlauf nahe am Umgebungsluftdruck.", load),
            (EngineKind.Petrol, _, true) or (EngineKind.Unknown, _, true) => new(area, FindingLevel.Normal, obs, "Beim Benziner erzeugt die fast geschlossene Drosselklappe im Leerlauf einen Unterdruck; das ist normal.", load),
            (EngineKind.Diesel, _, true) or (EngineKind.Petrol, true, _) => new(area, FindingLevel.Notice, obs, $"Der Wert passt zu einem anderen Motortyp als im Fahrzeugprofil ({VehicleProfileHints.Name(engine)}).", "Fahrzeugprofil prüfen; wenn es stimmt, Saugrohrdrucksensor prüfen lassen."),
            _ => new(area, FindingLevel.Abnormal, obs, engine == EngineKind.Petrol ? "Beim Benziner liegt der Leerlauf-Unterdruck üblicherweise bei etwa 20–55 kPa." : "Im Leerlauf weicht der Druck deutlich von den üblichen Werten ab (Diesel nahe Umgebungsdruck, Benziner deutlicher Unterdruck).",
                engine == EngineKind.Petrol ? "Auf Falschluft prüfen; Saugrohrdrucksensor und Schläuche prüfen lassen." : "Ladedrucksensor, Schläuche und Unterdrucksystem prüfen lassen.")
        };
    }

    // Air mass plausibility (speed-density comparison): the air mass an engine of this size can draw at the
    // measured speed, manifold pressure and intake temperature is compared with the air mass meter (PID 10).
    // The ratio is the volumetric efficiency. Generic rule of thumb for four-stroke engines: about 0.65–1.10
    // with fresh air only. Exhaust gas recirculation replaces fresh air, so a diesel is judged finely only
    // when the EGR command is (near) zero or under high load, otherwise only coarsely.
    public const double AirGasConstant = 287.05;

    public static double? VolumetricEfficiency(double maf, double rpm, double mapKpa, double iatC, double litres)
    {
        if (rpm < 400 || mapKpa <= 0 || litres <= 0) return null;
        double theoretical = mapKpa * 1000 / (AirGasConstant * (iatC + 273.15)) * (litres / 1000) * rpm / 120 * 1000;
        return theoretical > 0 ? maf / theoretical : null;
    }

    private static LiveFinding Airflow(IReadOnlyList<TelemetryFrame> frames, EngineKind engine, double? litres)
    {
        const string area = "Luftmasse (Plausibilität)";
        if (litres is not double l)
            return new(area, FindingLevel.NotAssessable, "Hubraum unbekannt.", "Ohne Hubraum lässt sich nicht abschätzen, wie viel Luft der Motor ansaugen müsste.",
                "Im Fahrzeugprofil den Motor mit Hubraum eintragen, z. B. „2.0 TDI“.");
        var warm = frames.Where(f => Value(f, "coolant") is >= 70 && Value(f, "maf") is > 0 && Value(f, "rpm") is >= 600 && Value(f, "map") is > 0 && Value(f, "iat") is not null).ToList();
        bool Fine(TelemetryFrame f) => engine != EngineKind.Diesel || Opt(f, "egr-cmd") is <= 5 || Value(f, "load") is >= 70;
        double Ve(TelemetryFrame f) => VolumetricEfficiency(Value(f, "maf")!.Value, Value(f, "rpm")!.Value, Value(f, "map")!.Value, Value(f, "iat")!.Value, l) ?? double.NaN;
        var fine = warm.Where(Fine).Select(Ve).Where(double.IsFinite).ToArray();
        var coarse = warm.Where(f => !Fine(f)).Select(Ve).Where(double.IsFinite).ToArray();
        string basis = $"Hubraum {N(l, "0.0")} l";
        if (fine.Length >= 5)
        {
            double ve = Median(fine);
            string obs = $"Liefergrad {N(ve * 100, "0")} % (Median aus {fine.Length} Messungen bei warmem Motor, {basis}).";
            if (ve is >= 0.65 and <= 1.10)
                return new(area, FindingLevel.Normal, obs, "Gemessene Luftmasse passt zu Drehzahl, Saugrohrdruck und Hubraum.", "—");
            bool low = ve < 0.65;
            var level = ve is >= 0.5 and <= 1.25 ? FindingLevel.Notice : FindingLevel.Abnormal;
            return new(area, level, obs,
                low ? "Der Luftmassenmesser meldet weniger Luft, als der Motor bei diesem Saugrohrdruck ansaugen müsste. Typische Ursachen: verschmutzter oder alternder Luftmassenmesser, Falschluft hinter dem Messer, beim Diesel offenes AGR-Ventil."
                    : "Der Luftmassenmesser meldet mehr Luft, als bei diesem Saugrohrdruck möglich ist. Typisch: Luftmassenmesser misst zu hoch oder Saugrohrdrucksensor zu niedrig.",
                low ? "Ansaugtrakt hinter dem Luftmassenmesser auf Risse und lose Schellen prüfen, Luftfilter prüfen, Messung mit warmem Motor wiederholen. Bleibt es so, Luftmassenmesser in der Werkstatt prüfen lassen."
                    : "Messung wiederholen; bleibt es so, Luftmassenmesser und Saugrohrdrucksensor in der Werkstatt vergleichen lassen.");
        }
        if (coarse.Length >= 5)
        {
            double ve = Median(coarse);
            bool egrKnown = warm.Any(f => Opt(f, "egr-cmd") is not null);
            string obs = $"Liefergrad Frischluft {N(ve * 100, "0")} % (Median aus {coarse.Length} Messungen, {basis}), " +
                (egrKnown ? "bei geöffneter Abgasrückführung." : "Abgasrückführung nicht mitgelesen, im Leerlauf meist offen.");
            return ve is >= 0.30 and <= 1.15
                ? new(area, FindingLevel.Normal, obs, "Grob plausibel. Die Abgasrückführung ersetzt einen Teil der Frischluft, daher nur eine grobe Einordnung.", "Genauer lässt sich das bei einer Fahrt unter Last bewerten (Abgasrückführung dann zu).")
                : new(area, FindingLevel.Notice, obs, "Selbst mit Abgasrückführung ungewöhnlich. Luftmassenmesser, Ansaugtrakt oder AGR-Ventil könnten beteiligt sein.", "Bei einer Fahrt mit Volllast wiederholen; dann ist die Bewertung genauer.");
        }
        return new(area, FindingLevel.NotAssessable, $"{fine.Length + coarse.Length} geeignete Messungen ({basis}).", "Zu wenige Messungen mit warmem Motor und laufender Luftmassenmessung.", "Mit warmem Motor mindestens 10 Messungen aufzeichnen.");
    }

    // Charge pressure under load, only from drives: manifold pressure minus barometric pressure at high load.
    // Generic rule of thumb for charged car engines: clearly more than 60 kPa above ambient at full load.
    private static LiveFinding Boost(IReadOnlyList<TelemetryFrame> frames, EngineKind engine, bool? turbo)
    {
        const string area = "Ladedruck unter Last";
        double? baro = frames.Select(f => Opt(f, "baro")).OfType<double>().DefaultIfEmpty(double.NaN).Average() is var b && double.IsFinite(b) ? b
            : frames.Where(f => Value(f, "rpm") is 0).Select(f => Value(f, "map")).OfType<double>().DefaultIfEmpty(double.NaN).Average() is var o && double.IsFinite(o) ? o : null;
        var load = frames.Where(f => Value(f, "load") is >= 80 && Value(f, "rpm") is >= 1800 && Value(f, "speed") is > 0).Select(f => Value(f, "map")).OfType<double>().ToArray();
        if (load.Length < 3)
            return new(area, FindingLevel.NotAssessable, $"{load.Length} Messungen unter hoher Last.", "Ladedruck lässt sich nur bei kräftigem Beschleunigen bewerten (Last ab 80 %, ab etwa 1800 1/min).",
                "Bei der nächsten Fahrt einmal zügig im 3. oder 4. Gang beschleunigen, wo das sicher und erlaubt ist.");
        if (baro is not double ambient)
            return new(area, FindingLevel.NotAssessable, $"Saugrohrdruck unter Last bis {N(load.Max(), "0")} kPa.", "Ohne Luftdruck (PID 33) oder Messung bei stehendem Motor fehlt der Bezug.", "Erweiterte Werte mitlesen oder die Aufzeichnung mit Zündung an und Motor aus beginnen.");
        double peak = load.OrderByDescending(v => v).Take(3).Average() - ambient;
        string obs = $"Bis {N(peak, "0")} kPa über Umgebungsdruck ({N(ambient, "0")} kPa) bei {load.Length} Messungen unter hoher Last.";
        if (turbo != true)
            return peak >= 30
                ? new(area, FindingLevel.Normal, obs, "Der Motor ist aufgeladen und baut Ladedruck auf.", "Für eine genauere Einordnung im Profil den Motor eintragen (z. B. TDI, TFSI).")
                : new(area, turbo == false ? FindingLevel.Normal : FindingLevel.NotAssessable, obs,
                    turbo == false ? "Saugmotor: kein Ladedruck zu erwarten." : "Aus dem Profil geht nicht hervor, ob der Motor aufgeladen ist.", turbo == false ? "—" : "Motor im Fahrzeugprofil eintragen.");
        if (peak >= 60)
            return new(area, FindingLevel.Normal, obs, "Der Turbolader baut unter Last deutlich Ladedruck auf.", "—");
        return new(area, peak >= 30 ? FindingLevel.Notice : FindingLevel.Abnormal, obs,
            "Für einen aufgeladenen Motor ist das unter Volllast wenig. Typische Ursachen: undichter Ladeluftschlauch oder Ladeluftkühler, Fehler an Ladedruckregelung oder Unterdruckdose, Turbolader. Bei Leistungsmangel oder Notlauf passt das ins Bild.",
            "Ladeluftschläuche und Schellen auf Ölnebel und Risse prüfen; Fehlerspeicher lesen (z. B. P0299 Ladedruck zu niedrig). Bleibt es so, Ladedrucksystem in der Werkstatt prüfen lassen.");
    }

    private static double Median(double[] values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        int n = sorted.Length;
        return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
    }
}
