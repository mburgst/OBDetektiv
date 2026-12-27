using System.Globalization;

namespace OBDetektiv.Core;

// A separate observation for the operator's review, never a patch to a historical recording.
public sealed record ManeuverCaptureReview(bool Complete, string Summary, string? Note = null)
{
    public static ManeuverCaptureReview Manual(ManeuverCapturePlan plan, string first, string second, string context)
    {
        if (plan.Kind == ManeuverCaptureKind.Recording)
            return new(false, "Für diese Prüfung wird eine Messreihe benötigt.");
        if (new[] { first, second, context }.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 90 || s.Any(char.IsControl)))
            return new(false, "Beide Angaben sowie Quelle und Zeitbezug einzeilig ausfüllen. Je Feld sind bis zu 90 Zeichen möglich.");

        first = first.Trim();
        second = second.Trim();
        if (plan.Kind == ManeuverCaptureKind.Pair)
        {
            if (first.Length > 20 || second.Length > 20 || !TryValue(first, out var a) || !TryValue(second, out var b))
                return new(false, $"Beide Werte als Zahlen in {plan.Unit} ohne Einheit eingeben.");
            if (plan.Unit is "bar" or "kPa" or "V" or "g/s" or "1/min" or "l/h" && (a < 0 || b < 0))
                return new(false, $"Für dieses Wertepaar in {plan.Unit} sind negative Angaben nicht zulässig.");
            first = $"{a} {plan.Unit}";
            second = $"{b} {plan.Unit}";
        }
        string note = $"Manuell · ungeprüft · {plan.FirstLabel} {first} · {plan.SecondLabel} {second} · {context.Trim()}";
        return new(true, note, note);
    }

    private static bool TryValue(string text, out decimal value) => decimal.TryParse(text.Replace(',', '.'),
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    public static ManeuverCaptureReview Inspect(ManeuverRecurrence report, int number, TelemetryRecording recording)
    {
        if (number < 1 || number > report.Findings.Count) throw new ArgumentOutOfRangeException(nameof(number));
        var finding = report.Findings[number - 1];
        if (finding.Plan.Capture is not { Kind: ManeuverCaptureKind.Recording } plan)
            throw new InvalidOperationException("Der aktuelle Prüfschritt erwartet keine Messreihe.");

        Telemetry.Validate(recording);
        if (recording.Source != report.Source || recording.Vehicle != report.RecordedVehicle)
            return new(false, "Messquelle oder Fahrzeugangabe passt nicht zum Vergleich.");
        if (recording.Stop is { } stop)
            return new(false, $"Aufzeichnung abgebrochen · {stop.Reason}. Ursache vor einer weiteren Messung klären.");
        var start = recording.Frames[0].CapturedAt;
        var end = recording.Frames[^1].CapturedAt;
        if (report.Recordings.Any(r => start <= r.End && end >= r.Start))
            return new(false, "Der Zeitraum überschneidet sich mit einer bereits verwendeten Aufnahme.");

        var sections = ManeuverDetector.Find(recording, out _);
        var target = finding.Reference;
        var tasks = new List<(string Label, ManeuverSection? Section)>();
        if (plan.CauseId == "fuel-demand")
        {
            var warm = sections.Where(s => s.Temperature == EngineTemperatureState.Warm);
            tasks.Add(("Warmer Leerlauf", warm.FirstOrDefault(s => s.Motion == DrivingMotion.Idle)));
            tasks.Add(("Warme Fahrt unter Last", warm.FirstOrDefault(ManeuverSample.WarmLoadedDrive)));
        }
        else
        {
            var matched = sections.Where(s => ManeuverComparison.Comparable(target, s))
                .MinBy(s => ManeuverComparison.Distance(target, s));
            tasks.Add(("Referenzmanöver", matched));
            if (plan.CauseId == "air-path")
                tasks.Add(("Geringere Last", sections.FirstOrDefault(s => s.Motion == target.Motion &&
                    s.Temperature == target.Temperature && ManeuverSample.LowerDrive(s))));
        }

        string source = $"{VisitSnapshot.OriginText(report.Origin)} · {recording.Source}";
        var lines = new List<string> { source };
        var notes = new List<string> { $"Gegenprobe · {source}" };
        bool complete = true;
        foreach (var (label, section) in tasks)
        {
            if (section == null)
            {
                lines.Add($"{label} · kein passender Abschnitt. Bewegung, Dauer, Temperatur und Last prüfen.");
                complete = false;
                continue;
            }

            var means = new List<string>();
            var compact = new List<string>();
            var gaps = new List<string>();
            foreach (var channel in plan.Channels)
            {
                var m = ManeuverComparison.Measure(recording, section, channel.Id)!;
                if (m.Median == null)
                {
                    string reason = !m.Present ? "fehlt" : m.Mean != null ? "außerhalb des Messbereichs"
                        : $"{m.Valid}/{m.Total} gültig · {string.Join(", ", m.Qualities)}";
                    gaps.Add($"{channel.Label} {reason}");
                }
                else
                {
                    means.Add($"{channel.Label} {m.Mean:0.###} {channel.Unit}");
                    compact.Add($"{channel.Id}={m.Mean:0.###}{channel.Unit}");
                }
            }
            lines.Add($"{label} · Rahmen {section.FirstFrame}–{section.LastFrame} · {section.Start:dd.MM.yyyy HH:mm:ss zzz}");
            if (gaps.Count > 0)
            {
                lines.Add(string.Join(" · ", gaps));
                complete = false;
                continue;
            }
            lines.Add("Mittelwerte · " + string.Join(", ", means));
            notes.Add($"{label} {section.Start:yyyy-MM-dd HH:mm:ss zzz} · Ø {string.Join(" ", compact)}");
        }
        return new(complete, string.Join("\n", lines), complete ? string.Join(" · ", notes) : null);
    }
}
