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

    public static LiveAnalysisResult Analyze(TelemetryRecording recording, EngineKind engine = EngineKind.Unknown)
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
            Manifold(frames, engine)
        };
        // Extended ELM set only: mixture adaptation, oil temperature, EGR.
        if (frames.Any(f => f.Values.Any(v => v.Id is "stft1" or "ltft1"))) findings.Add(Mixture(frames));
        if (frames.Any(f => f.Values.Any(v => v.Id == "oil" && v.Value is not null))) findings.Add(Oil(frames));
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
        double peakAfterWarm = 0;
        for (int i = 0; i < points.Length; i++)
            for (int j = i + 1; j < points.Length; j++)
                if (points[i].c >= 80) peakAfterWarm = Math.Max(peakAfterWarm, points[i].c - points[j].c);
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
        var idle = frames.Where(f => Value(f, "rpm") is >= IdleRpmMin and <= IdleRpmMax && Value(f, "speed") is null or 0)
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

    private static LiveFinding Manifold(IReadOnlyList<TelemetryFrame> frames, EngineKind engine)
    {
        const string area = "Saugrohrdruck / Ladedruck";
        var idle = frames.Where(f => Value(f, "rpm") is >= IdleRpmMin and <= IdleRpmMax && Value(f, "speed") is null or 0).Select(f => Value(f, "map")).OfType<double>().ToArray();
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
            return new(area, FindingLevel.NotAssessable, "Keine Werte im Leerlauf.", "Ohne Leerlaufwerte keine Einordnung.", "Ladedruck lässt sich nur unter Last bewerten, nicht im Stand.");
        double mean = idle.Average();
        string obs = $"Leerlauf: Mittel {N(mean, "0")} kPa.";
        const string load = "Der Ladedruck unter Last lässt sich nur bei einer Fahrt prüfen. Das ist bewusst nicht Teil der Standprüfung.";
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
}
