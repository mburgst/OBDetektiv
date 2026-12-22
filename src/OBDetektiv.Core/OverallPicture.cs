namespace OBDetektiv.Core;

// One line of the overall picture: where it comes from, how urgent it is and what to do next.
public sealed record PictureItem(string Source, string Topic, FindingLevel Level, string Text, string NextStep);

public sealed record OverallPictureResult(bool Simulated, IReadOnlyList<PictureItem> Items, IReadOnlyList<string> Covered,
    IReadOnlyList<string> Missing, string Headline)
{
    public IReadOnlyList<PictureItem> Priorities => Items.Where(i => i.Level is FindingLevel.Abnormal or FindingLevel.Notice).ToArray();
}

// Collects the findings of everything read and measured at one visit (fault memory, vehicle data,
// live values, thermostat, battery, history) into one list ordered by urgency. It adds no judgement
// of its own: each line is the finding of the analysis that produced it. What was not done is named,
// so that an empty list never reads as "car is fine" when nothing was checked.
public static class OverallPicture
{
    public static OverallPictureResult Build(VisitReportInput input)
    {
        var items = new List<PictureItem>();
        var covered = new List<string>();
        var missing = new List<string>();
        bool recordingSimulated = input.Recording?.Source is "simulation" or ElmLive.SimulationSource;

        if (input.Faults is { } faults && faults.Any(f => f.Read))
        {
            covered.Add("Fehlerspeicher");
            // One line per code, even if it is stored as confirmed and permanent at the same time.
            var byCode = faults.Where(f => f.Read).SelectMany(f => f.Codes.Select(c => (Code: c, f.Label)))
                .GroupBy(x => x.Code, StringComparer.Ordinal);
            foreach (var group in byCode)
            {
                var info = DtcCatalog.Describe(group.Key);
                var labels = group.Select(x => x.Label).Distinct().ToArray();
                bool confirmed = labels.Any(l => l.StartsWith("Bestätigt", StringComparison.Ordinal) || l.StartsWith("Permanent", StringComparison.Ordinal));
                items.Add(new("Fehlerspeicher", group.Key, confirmed ? FindingLevel.Abnormal : FindingLevel.Notice,
                    $"{group.Key} {info.Title} ({string.Join(", ", labels)}). {DtcUrgency.For(group.Key).Label}.", (DtcUrgency.For(group.Key).Advice + " " + info.Hint + " " + DtcGuide.CheckText(group.Key)).Trim()));
            }
        }
        else missing.Add(input.Faults is null ? "Fehlerspeicher nicht gelesen" : "Fehlerspeicher konnte nicht gelesen werden");

        if (input.Data is { } data)
        {
            covered.Add("Fahrzeugdaten");
            foreach (var f in VehicleDataAnalysis.Analyze(data)) items.Add(From("Fahrzeugdaten", f));
        }
        else missing.Add("Fahrzeugdaten nicht gelesen");

        if (input.Recording is { } rec)
        {
            covered.Add("Live-Werte");
            foreach (var f in LiveAnalysis.Analyze(rec, input.Engine, input.DisplacementLiters, input.Turbo).Findings) items.Add(From("Live-Werte", f));
            var codes = input.Faults is { } fs && fs.Any(x => x.Read) && input.FaultsSimulated == recordingSimulated ? VisitReport.AllCodes(fs) : null;
            var thermo = ThermostatAnalysis.Analyze(rec, new(input.AmbientC, codes));
            if (thermo.Verdict != ThermostatVerdict.NotAssessable)
            {
                covered.Add("Thermostat");
                var level = thermo.Verdict switch
                {
                    ThermostatVerdict.NoFinding => FindingLevel.Normal,
                    ThermostatVerdict.Borderline => FindingLevel.Notice,
                    _ => FindingLevel.Abnormal
                };
                items.Add(new("Thermostat", "Thermostat-Prüfung", level, thermo.Headline + ".", thermo.Remedies.FirstOrDefault() ?? "—"));
            }
            else missing.Add("Thermostat-Prüfung: Messung reicht nicht (Kaltstart nötig)");
        }
        else missing.Add("Keine Live-Messung");

        if (input.Battery is { Findings.Count: > 0 } battery)
        {
            covered.Add("Batterie");
            foreach (var f in battery.Findings) items.Add(From("Batterie", f));
        }
        else missing.Add("Batterie- und Starttest nicht gemacht");

        if (input.History is { } history)
        {
            covered.Add("Verlauf");
            foreach (var f in history.Findings) items.Add(From("Verlauf", f));
        }
        if (input.FaultHistory is { Readings: >= 2 } faultHistory)
        {
            covered.Add("Fehlercode-Verlauf");
            foreach (var f in faultHistory.Findings) items.Add(From("Verlauf", f));
        }

        bool simulated = input.FaultsSimulated || recordingSimulated || input.Data?.Source == ElmVehicleData.SimulationSource ||
            input.Battery?.Source == ElmBatteryTest.SimulationSource || input.History?.Rows.Any(r => r.Simulated) == true || input.FaultHistory?.Simulated == true;
        var ordered = items
            .OrderBy(i => i.Level switch { FindingLevel.Abnormal => 0, FindingLevel.Notice => 1, FindingLevel.Normal => 2, _ => 3 })
            .ThenBy(i => SourceOrder(i.Source))
            .ThenBy(i => i.Source == "Fehlerspeicher" ? DtcUrgency.For(i.Topic).Level : UrgencyLevel.Unknown).ToArray();
        int bad = ordered.Count(i => i.Level == FindingLevel.Abnormal), notice = ordered.Count(i => i.Level == FindingLevel.Notice);
        string headline = covered.Count == 0 ? "Noch nichts gelesen oder gemessen."
            : bad > 0 ? $"{bad} auffällige Punkt(e)" + (notice > 0 ? $", {notice} zu beobachten." : ".")
            : notice > 0 ? $"Nichts Auffälliges, {notice} Punkt(e) zu beobachten."
            : "Keine Auffälligkeit in dem, was gelesen und gemessen wurde.";
        if (simulated) headline = "SIMULATION · " + headline;
        return new(simulated, ordered, covered, missing, headline);
    }

    private static PictureItem From(string source, LiveFinding f) =>
        new(source, f.Area, f.Level, f.Observation + (f.Level is FindingLevel.Abnormal or FindingLevel.Notice && f.Meaning != "—" ? " " + f.Meaning : ""), f.NextStep);

    private static int SourceOrder(string source) => source switch
    {
        "Fehlerspeicher" => 0, "Thermostat" => 1, "Fahrzeugdaten" => 2, "Live-Werte" => 3, "Batterie" => 4, _ => 5
    };
}
