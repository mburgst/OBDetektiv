using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Ordered for planning only. Even a matching signal and answer are not a verified diagnosis.
[JsonConverter(typeof(JsonStringEnumConverter<GraReliability>))]
public enum GraReliability { Manual, ManualWithRepeat, Signal, SignalWithAnswer }

[JsonConverter(typeof(JsonStringEnumConverter<GraRecency>))]
public enum GraRecency { Future, Historical, Unknown, Aging, Recent }

public sealed record GraPastResult(string Pair, DateTimeOffset? TimeA, DateTimeOffset? TimeB,
    GraReliability Reliability, GraRecency Recency, int? AgeDays)
{
    public bool Eligible => Recency is GraRecency.Recent or GraRecency.Aging or GraRecency.Unknown;

    internal static GraPastResult Assess(string pair, DateTimeOffset? a, DateTimeOffset? b,
        GraReliability reliability, DateTimeOffset asOf)
    {
        // Never date an undated start from its partner. One known old start still rules out freshness.
        var oldest = a < b ? a : b ?? a;
        bool future = a > asOf || b > asOf;
        int? days = oldest is { } time && !future ? (asOf - time).Days : null;
        var recency = (a, b) switch
        {
            _ when future => GraRecency.Future,
            _ when days >= MeasurementObservation.WindowDays => GraRecency.Historical,
            (null, _) or (_, null) => GraRecency.Unknown,
            _ when days >= MeasurementObservation.RecentDays => GraRecency.Aging,
            _ => GraRecency.Recent
        };
        return new(pair, a, b, reliability, recency, a == null || b == null ? null : days);
    }

    internal string QualityLabel => Reliability switch
    {
        GraReliability.SignalWithAnswer => "Signalbefund mit manuellem Abgleich",
        GraReliability.Signal => "Signalbefund",
        GraReliability.ManualWithRepeat => "Manuelle Angabe mit Gegenprobe",
        _ => "Manuelle Angabe"
    };

    internal string AgeLabel => Recency switch
    {
        GraRecency.Future => "Zeit in der Zukunft · ohne Gewicht",
        GraRecency.Historical => "mindestens 90 Tage alt · ohne Gewicht",
        GraRecency.Aging => "30 bis 89 Tage alt",
        GraRecency.Recent => "unter 30 Tage alt",
        _ => "Zeit unvollständig · geringes Gewicht"
    };

    internal string Detail => $"{Pair} · {QualityLabel} · {AgeLabel}\n" +
        (Reliability >= GraReliability.Signal ? "Aufnahmen" : "Zündzeiten") +
        $" (UTC) · A {Time(TimeA)} · B {Time(TimeB)}";

    private static string Time(DateTimeOffset? value) => value?.UtcDateTime.ToString("dd.MM.yyyy HH:mm:ss") ?? "unbekannt";
}
