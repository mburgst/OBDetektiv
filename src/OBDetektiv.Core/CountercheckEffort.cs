namespace OBDetektiv.Core;

[Flags]
public enum CountercheckSource
{
    None = 0, Basic = 1, Extended = 2, Pressure = 4, Target = 8, Independent = 16, Context = 32,
    All = Basic | Extended | Pressure | Target | Independent | Context
}

// An allowed source does not establish that the data exists or is valid.
public sealed record CountercheckResources(int? Minutes = null, CountercheckSource Available = CountercheckSource.All)
{
    public const int MaxMinutes = 1440;

    public void Validate()
    {
        if (Minutes is < 1 or > MaxMinutes || (Available & ~CountercheckSource.All) != 0)
            throw new InvalidDataException("Ungültiges Zeitbudget oder unbekannte Messquellen.");
    }

    internal string? Defer(CountercheckEffort effort)
    {
        if (effort.Source == CountercheckSource.None) return "Keine passende Erfassung verfügbar.";
        bool unavailable = !Available.HasFlag(effort.Source);
        bool tooLong = effort.Minutes > Minutes;
        return (unavailable, tooLong) switch
        {
            (true, true) => "Messquelle abgewählt und Zeitbudget überschritten.",
            (true, false) => "Messquelle abgewählt.",
            (false, true) => "Zeitbudget überschritten.",
            _ => null
        };
    }
}

public sealed record CountercheckEffort(CountercheckSource Source, int? Minutes)
{
    public string Requirement => Describe(Source);

    public static string Describe(CountercheckSource source) => source switch
    {
        CountercheckSource.Basic => "Aufnahme mit Basiswerten",
        CountercheckSource.Extended => "Aufnahme mit Zusatzwerten",
        CountercheckSource.Pressure => "Zeitgleiches Druckpaar bei Motorstillstand",
        CountercheckSource.Target => "Dokumentierte Soll- und Istwerte",
        CountercheckSource.Independent => "Unabhängige Vergleichsmessung",
        CountercheckSource.Context => "Angaben zu den Messbedingungen",
        _ => "Keine Erfassung"
    };

    // Rough working time for checking existing data. Excludes acquiring a recording or waiting for conditions.
    internal static CountercheckEffort Estimate(ManeuverCapturePlan? capture) => capture switch
    {
        { Kind: ManeuverCaptureKind.Recording } => new(
            capture.Extended ? CountercheckSource.Extended : CountercheckSource.Basic,
            capture.CauseId is "air-path" or "fuel-demand" ? 15 : capture.Extended ? 10 : 5),
        { Kind: ManeuverCaptureKind.Context, Channels.Count: 0 } => new(CountercheckSource.Context, 3),
        { Kind: ManeuverCaptureKind.Pair, CauseId: "boost-control" or "rail-control" } => new(CountercheckSource.Target, 10),
        { Kind: ManeuverCaptureKind.Pair, CauseId: "pressure-reference" } or
            { Kind: ManeuverCaptureKind.Pair, CauseId: "measurement", PairCheck.Metric: "map" }
            => new(CountercheckSource.Pressure, 5),
        // A recording downgraded to manual entry still requires independent readings, not just context.
        { Kind: ManeuverCaptureKind.Context or ManeuverCaptureKind.Pair } => new(CountercheckSource.Independent, 5),
        _ => new(CountercheckSource.None, null)
    };
}
