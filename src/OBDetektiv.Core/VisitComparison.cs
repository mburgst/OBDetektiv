namespace OBDetektiv.Core;

public sealed record VisitChange(string Field, string Before, string After);

// Alignment only pairs stored observations for display. It never changes or combines their evidence.
public sealed class VisitComparison
{
    private readonly List<VisitChange> _changes = [];
    private readonly List<VisitTimeAlignment> _alignments = [];
    private readonly VisitTimeBasis _basis;
    private readonly bool _sameOrigin;
    private readonly bool _sameVehicle;

    private VisitComparison(VisitTimeBasis basis, VisitSnapshot before, VisitSnapshot after)
    {
        if (!Enum.IsDefined(basis)) throw new ArgumentOutOfRangeException(nameof(basis));
        _basis = basis;
        _sameOrigin = before.Origin == after.Origin;
        _sameVehicle = before.Vehicle == after.Vehicle;
    }

    public IReadOnlyList<VisitTimeAlignment> Alignments => _alignments;
    public ManeuverComparison? Maneuvers { get; private set; }

    public IReadOnlyList<VisitChange> Summary => _changes;
    public VisitSeriesDetails SeriesDetails { get; } = new();

    public static IReadOnlyList<VisitChange> Compare(VisitSnapshot before, VisitSnapshot after) =>
        Inspect(before, after).Summary;

    public static VisitComparison Inspect(VisitSnapshot before, VisitSnapshot after, VisitTimeBasis basis = VisitTimeBasis.Elapsed)
    {
        if (before.Id != after.Id || before.ProfileId != after.ProfileId || before.Started != after.Started)
            throw new InvalidOperationException("Die Speicherstände gehören nicht zum selben Diagnosetermin.");

        var result = new VisitComparison(basis, before, after);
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
        var left = a?.Frames ?? [];
        var right = b?.Frames ?? [];
        var pairs = SamplePair.ByPosition(left.Count, right.Count);
        TimeSpan shift = TimeSpan.Zero;
        TimeSpan offsetChange = TimeSpan.Zero;
        if (a != null && b != null)
        {
            bool compatible = _sameOrigin && a.Source == b.Source && a.Vehicle == b.Vehicle;
            Maneuvers = ManeuverComparison.Compare(a, b, compatible && _sameVehicle);
            var first = left[0].CapturedAt;
            var second = right[0].CapturedAt;
            if (compatible && _basis == VisitTimeBasis.Elapsed)
            {
                shift = second - first;
                offsetChange = second.Offset - first.Offset;
                Text("Messbeginn", Timestamp(first), Timestamp(second));
            }
            pairs = Align("Messreihe", left.Select(f => f.CapturedAt.UtcTicks).ToArray(),
                right.Select(f => f.CapturedAt.UtcTicks - shift.Ticks).ToArray(), _basis, compatible);
        }

        var remaining = new Dictionary<string, Measurement>(StringComparer.Ordinal);
        int changed = 0;
        foreach (var pair in pairs)
        {
            var x = pair.Before is int i ? left[i] : null;
            var y = pair.After is int j ? right[j] : null;
            bool timeChanged = x != null && y != null &&
                (y.CapturedAt - x.CapturedAt != shift || y.CapturedAt.Offset - x.CapturedAt.Offset != offsetChange);
            if (shift == TimeSpan.Zero && !timeChanged && x != null && y != null && x.Values.SequenceEqual(y.Values)) continue;

            int start = SeriesDetails.Count;
            var earlier = new FrameTime(x, a?.Frames[0].CapturedAt);
            var later = new FrameTime(y, b?.Frames[0].CapturedAt);
            if (timeChanged)
                SeriesDetails.Add("Rahmenzeit", pair, () => new($"Messrahmen {pair.Label} · Zeit", earlier.Label, later.Label));
            CompareChannels(pair, earlier, later, shift, remaining);
            if (start == SeriesDetails.Count || a == null || b == null) continue;
            if (++changed == 1) _changes.Add(SeriesDetails[start]);
        }
        if (changed > 1) Text("Weitere Messrahmen", "Ausgangsstand", $"{changed - 1} weitere geändert");
    }

    private IReadOnlyList<SamplePair> Align(string series, long[] left, long[] right, VisitTimeBasis mode, bool compatible)
    {
        var (info, pairs) = VisitTimeMatcher.Match(series, left, right, mode, compatible);
        _alignments.Add(info);
        return pairs;
    }

    private readonly record struct FrameTime(TelemetryFrame? Frame, DateTimeOffset? Start)
    {
        public string Label => Frame?.CapturedAt is { } time && Start is { } start
            ? $"+{(time - start).TotalSeconds:0.#######} s · {Timestamp(time)}" : "Rahmen nicht vorhanden";
    }

    private void CompareChannels(SamplePair pair, FrameTime earlier, FrameTime later,
        TimeSpan shift, Dictionary<string, Measurement> remaining)
    {
        remaining.Clear();
        foreach (var value in later.Frame?.Values ?? []) remaining.Add(value.Id, value);
        foreach (var value in earlier.Frame?.Values ?? [])
        {
            remaining.Remove(value.Id, out var other);
            if (!SameReading(value, other, shift)) AddMeasurement(pair, earlier, later, value, other);
        }
        foreach (var value in remaining.Values)
            AddMeasurement(pair, earlier, later, null, value);
    }

    private static bool SameReading(Measurement value, Measurement? other, TimeSpan shift)
    {
        if (other == null) return false;
        if (shift == TimeSpan.Zero || value.ReceivedUtc == null || other.ReceivedUtc == null) return value == other;
        return other.ReceivedUtc - value.ReceivedUtc == shift && value with { ReceivedUtc = other.ReceivedUtc } == other;
    }

    private void AddMeasurement(SamplePair pair, FrameTime earlier, FrameTime later, Measurement? before, Measurement? after)
    {
        var metric = before ?? after!;
        SeriesDetails.Add(metric.Label, pair, () => new($"Messrahmen {pair.Label} · {metric.Label} ({metric.Id})",
            Describe(before, earlier), Describe(after, later)));

        static string Describe(Measurement? value, FrameTime time)
        {
            if (time.Frame == null) return time.Label;
            if (value == null) return $"Messgröße nicht enthalten\n{time.Label}";
            string reading = value.Value is { } v ? $"{v} {value.Unit}" : $"Kein Wert ({value.Unit})";
            string received = value.ReceivedUtc is { } utc ? $"\nAntwort {Timestamp(utc)}" : "";
            return Display($"{reading} · {value.Quality}\n{time.Label}{received}");
        }
    }

    private void Battery(VisitBattery? a, VisitBattery? b)
    {
        Text("Starttest", Capture(a?.Source, a?.CapturedUtc), Capture(b?.Source, b?.CapturedUtc));
        Text("Starttest · Status", a?.State, b?.State);
        Text("Starttest · Hinweis", a?.Message, b?.Message);
        // Battery offsets already refer to the start of the test, even when its first response is missing.
        static long[] Times(VisitBattery test) => test.Points.Select(p => (long)Math.Round(p.Seconds * TimeSpan.TicksPerSecond)).ToArray();
        var pairs = a == null || b == null ? null : Align("Spannungskurve", Times(a), Times(b),
            _basis == VisitTimeBasis.Position ? _basis : VisitTimeBasis.Elapsed, _sameOrigin && a.Source == b.Source);
        Series("Spannungskurve", a?.Points, b?.Points, p => $"{p.Volts} V bei {p.Seconds} s", pairs);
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
    private void Series<T>(string field, IReadOnlyList<T>? before, IReadOnlyList<T>? after, Func<T, string> format,
        IEnumerable<SamplePair>? pairs = null)
        where T : class
    {
        int count = 0;
        int leftCount = before?.Count ?? 0, rightCount = after?.Count ?? 0;
        T? first = null, second = null;
        foreach (var pair in pairs ?? SamplePair.ByPosition(leftCount, rightCount))
        {
            var left = pair.Before is int i ? before![i] : null;
            var right = pair.After is int j ? after![j] : null;
            if (Equals(left, right)) continue;
            SeriesDetails.Add(field, pair, () => new($"{field} · {pair.Label}",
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
