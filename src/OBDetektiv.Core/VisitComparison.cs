namespace OBDetektiv.Core;

public sealed record VisitChange(string Field, string Before, string After);

// This compares saved content, not the mechanical condition of a vehicle. No time alignment,
// diagnostic inference or merging of observations from different acquisitions.
public sealed class VisitComparison
{
    private readonly List<VisitChange> _changes = [];
    private VisitComparison() { }

    public IReadOnlyList<VisitChange> Summary => _changes;
    public VisitSeriesDetails SeriesDetails { get; } = new();

    public static IReadOnlyList<VisitChange> Compare(VisitSnapshot before, VisitSnapshot after) =>
        Inspect(before, after).Summary;

    public static VisitComparison Inspect(VisitSnapshot before, VisitSnapshot after)
    {
        if (before.Id != after.Id || before.ProfileId != after.ProfileId || before.Started != after.Started)
            throw new InvalidOperationException("Die Speicherstände gehören nicht zum selben Diagnosetermin.");

        var result = new VisitComparison();
        result.Text("Herkunft", VisitSnapshot.OriginText(before.Origin), VisitSnapshot.OriginText(after.Origin));
        result.Text("Fahrzeug", before.Vehicle, after.Vehicle);
        result.Text("Notizen", before.Notes, after.Notes);
        result.Text("Außentemperatur (°C)", before.Ambient, after.Ambient);
        result.Text("Bedingungen", before.Conditions, after.Conditions);
        result.Text("Begründung", before.Reason, after.Reason);
        result.Text("Letzter Leseversuch", before.LastAttempt, after.LastAttempt);
        result.Text("Szenario-Codes", Codes(before.ScenarioCodes), Codes(after.ScenarioCodes));
        result.Observation("Fehlerspeicher", before.Faults, after.Faults, result.Faults);
        result.Observation("Messreihe", before.Recording, after.Recording, result.Recording);
        result.Observation("Fahrzeugdaten", before.Data, after.Data, result.VehicleData);
        result.Observation("Starttest", before.Battery, after.Battery, result.Battery);
        return result;
    }

    private static string Display(string? value) => value switch
    {
        null => "Nicht erfasst",
        "" => "Keine Angabe",
        _ => VinMask.Apply(value)
    };

    private void Text(string field, string? before, string? after)
    {
        if (before == after) return;
        var left = Display(before);
        var right = Display(after);
        if (left == right) right += " (Wert geändert)";
        else if (left.Length > 240 || right.Length > 240)
        {
            // A late edit in a long note should be visible without scrolling through the unchanged text.
            int offset = Math.Max(0, left.AsSpan().CommonPrefixLength(right) - 48);
            left = Excerpt(left, offset);
            right = Excerpt(right, offset);
        }
        _changes.Add(new(field, left, right));
    }

    private static string Excerpt(string value, int start)
    {
        int end = Math.Min(value.Length, start + 240);
        if (start > 0 && char.IsHighSurrogate(value[start - 1])) start--;
        if (end < value.Length && char.IsLowSurrogate(value[end])) end--;
        return (start > 0 ? "…" : "") + value[start..end] + (end < value.Length ? "…" : "");
    }

    private void Observation<T>(string field, VisitObservation<T>? before, VisitObservation<T>? after,
        Action<T?, T?> compare) where T : class
    {
        if (before == null && after == null) return;
        if (before != null && after != null && before.Acquisition != after.Acquisition)
            Text(field + " · Erfassung", "Erfassung A", "Erfassung B");
        compare(before?.Value, after?.Value);
    }

    private static string? Codes(IReadOnlyList<string>? codes) =>
        codes == null ? null : codes.Count == 0 ? "Keine Codes" : string.Join(", ", codes);

    private static string Timestamp(DateTimeOffset time) => time.ToString("dd.MM.yyyy HH:mm:ss.FFFFFFF zzz");

    private static string? Capture(string? source, DateTimeOffset? time) =>
        source == null ? null : source + " · " + (time is { } stamp ? Timestamp(stamp) : "Messzeit unbekannt");

    private void Faults(VisitFaultReading? a, VisitFaultReading? b)
    {
        Text("Fehlerspeicher", Capture(a?.Source, a?.CapturedUtc), Capture(b?.Source, b?.CapturedUtc));
        Text("Antwortadresse", a?.Responder, b?.Responder);
        string[] labels = ["Bestätigt (Mode 03)", "Anstehend (Mode 07)", "Permanent (Mode 0A)"];
        for (int i = 0; i < 3; i++)
        {
            var left = a?.Sections[i];
            var right = b?.Sections[i];
            static string? Reading(VisitFaultSection? section) => section == null ? null :
                section.Read ? Codes(section.Codes) : "Nicht gelesen";
            string label = labels[i];
            Text(label, Reading(left), Reading(right));
            if (left != null && right != null) Text(label + " · Bezeichnung", left.Label, right.Label);
            Text(label + " · Hinweis", left?.Note ?? "", right?.Note ?? "");
        }
    }

    private void Recording(TelemetryRecording? a, TelemetryRecording? b)
    {
        Text("Messreihe", a == null ? null : $"{a.Source} · {a.Frames.Count} Messrahmen",
            b == null ? null : $"{b.Source} · {b.Frames.Count} Messrahmen");
        Text("Messfahrzeug", a?.Vehicle, b?.Vehicle);
        Text("Aufzeichnungsende", a?.Stop?.Reason, b?.Stop?.Reason);
        Text("Stoppgröße", a?.Stop?.Metric, b?.Stop?.Metric);
        var remaining = new Dictionary<string, Measurement>(StringComparer.Ordinal);
        int changed = 0;
        int leftCount = a?.Frames.Count ?? 0, rightCount = b?.Frames.Count ?? 0;
        for (int i = 0; i < Math.Max(leftCount, rightCount); i++)
        {
            var left = i < leftCount ? a!.Frames[i] : null;
            var right = i < rightCount ? b!.Frames[i] : null;
            if (left != null && right != null && left.CapturedAt.EqualsExact(right.CapturedAt) &&
                left.Values.SequenceEqual(right.Values)) continue;

            int first = SeriesDetails.Count;
            CompareFrame(i + 1, left, right, remaining);
            if (first == SeriesDetails.Count || left == null || right == null) continue;
            changed++;
            if (changed == 1) _changes.Add(SeriesDetails[first]);
        }
        if (changed > 1) Text("Weitere Messrahmen", "Ausgangsstand", $"{changed - 1} weitere geändert");
    }

    // Frame positions identify stored samples. Channel order inside a frame is immaterial.
    private void CompareFrame(int number, TelemetryFrame? left, TelemetryFrame? right,
        Dictionary<string, Measurement> remaining)
    {
        if (left != null && right != null && !left.CapturedAt.EqualsExact(right.CapturedAt))
            SeriesDetails.Add("Rahmenzeit", () => new($"Messrahmen {number} · Zeit",
                Timestamp(left.CapturedAt), Timestamp(right.CapturedAt)));

        remaining.Clear();
        if (right != null)
            foreach (var value in right.Values) remaining.Add(value.Id, value);
        if (left != null)
            foreach (var value in left.Values)
            {
                remaining.Remove(value.Id, out var other);
                if (value != other) AddMeasurement(number, left.CapturedAt, right?.CapturedAt, value, other);
            }
        foreach (var value in remaining.Values)
            AddMeasurement(number, left?.CapturedAt, right!.CapturedAt, null, value);
    }

    private void AddMeasurement(int number, DateTimeOffset? leftTime, DateTimeOffset? rightTime,
        Measurement? before, Measurement? after)
    {
        var metric = before ?? after!;
        SeriesDetails.Add(metric.Label, () => new($"Messrahmen {number} · {metric.Label} ({metric.Id})",
            Describe(before, leftTime), Describe(after, rightTime)));

        static string Describe(Measurement? value, DateTimeOffset? time)
        {
            if (time == null) return "Rahmen nicht vorhanden";
            string frame = $"Rahmen {Timestamp(time.Value)}";
            if (value == null) return $"Messgröße nicht enthalten\n{frame}";
            string reading = value.Value is { } v ? $"{v} {value.Unit}" : $"Kein Wert ({value.Unit})";
            string received = value.ReceivedUtc is { } utc ? $"\nAntwort {Timestamp(utc)}" : "";
            return Display($"{reading} · {value.Quality}\n{frame}{received}");
        }
    }

    private void Battery(VisitBattery? a, VisitBattery? b)
    {
        Text("Starttest", Capture(a?.Source, a?.CapturedUtc), Capture(b?.Source, b?.CapturedUtc));
        Text("Starttest · Status", a?.State, b?.State);
        Text("Starttest · Hinweis", a?.Message, b?.Message);
        Series("Spannungskurve", a?.Points, b?.Points, p => $"{p.Volts} V bei {p.Seconds} s");
    }

    private void VehicleData(VehicleDataSnapshot? a, VehicleDataSnapshot? b)
    {
        Text("Fahrzeugdaten", Capture(a?.Source, a?.CapturedUtc), Capture(b?.Source, b?.CapturedUtc));
        Text("Steuergerät", a?.EcuName, b?.EcuName);
        Text("Kalibrierung", Join(a?.CalibrationIds), Join(b?.CalibrationIds));
        Text("CVN", Join(a?.Cvns), Join(b?.Cvns));
        Text("Ohne Antwort", Join(a?.NotAnswered), Join(b?.NotAnswered));
        Text("Freeze-Frame-Code", a?.FreezeFrameDtc, b?.FreezeFrameDtc);
        Text("Bereitschaft", Readiness(a?.Readiness), Readiness(b?.Readiness));
        Text("Bereitschaft · Hinweise", Join(a?.Readiness?.Notes), Join(b?.Readiness?.Notes));
        Series("Monitore", a?.Readiness?.Monitors, b?.Readiness?.Monitors,
            m => $"{m.Name} ({m.Id}) · {m.State} · {(m.Supported ? "unterstützt" : "nicht unterstützt")} · Incomplete-Bit {(m.IncompleteBit ? 1 : 0)}");
        Series("Fahrzeugwerte", a?.Values, b?.Values, Value);
        Series("Freeze Frame", a?.FreezeFrame, b?.FreezeFrame, Value);
        Series("Bordtests", a?.Tests, b?.Tests, t => $"{t.Name} ({t.Mid}/{t.Tid}) · {t.Value} ({t.Min} bis {t.Max}, UASID {t.Uasid}) · " +
            (t.Passed is true ? "bestanden" : t.Passed is false ? "nicht bestanden" : "Ergebnis offen"));

        static string? Join(IReadOnlyList<string>? items) => items == null ? null : string.Join(", ", items);
        static string Value(DataValue v) => $"{v.Label} ({v.Pid}, {v.Key}) · {v.Value?.ToString() ?? "kein Zahlenwert"} {v.Unit} {v.Text} · {v.Quality}";
        static string? Readiness(ReadinessObservation? r) => r == null ? null :
            $"{r.IgnitionType} · MIL {(r.MilRequested ? "an" : "aus")} · {r.ReportedDtcCount} gemeldete Codes";
    }

    // Keep even long curves compact. Count differing positions and show the first actual difference.
    private void Series<T>(string field, IReadOnlyList<T>? before, IReadOnlyList<T>? after, Func<T, string> format)
        where T : class
    {
        int count = 0;
        int leftCount = before?.Count ?? 0, rightCount = after?.Count ?? 0;
        T? first = null, second = null;
        for (int i = 0; i < Math.Max(leftCount, rightCount); i++)
        {
            var left = i < leftCount ? before![i] : null;
            var right = i < rightCount ? after![i] : null;
            if (Equals(left, right)) continue;
            int position = i + 1;
            SeriesDetails.Add(field, () => new($"{field} · {position}",
                Display(left == null ? null : format(left)), Display(right == null ? null : format(right))));
            count++;
            if (count > 1) continue;
            first = left;
            second = right;
        }
        if (count == 0) return;
        string? Describe(IReadOnlyList<T>? items, T? item) => items == null ? null :
            item == null ? $"{items.Count} Einträge" : $"{items.Count} · {format(item)}";
        var a = Describe(before, first);
        var b = Describe(after, second);
        Text(count == 1 ? field : $"{field} · {count} Unterschiede", a, a == b ? b + " (Details geändert)" : b);
    }
}
