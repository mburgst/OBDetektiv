using System.Globalization;

namespace OBDetektiv.Core;

public sealed record TripSummaryResult(double DistanceKm, double DurationMinutes, double MovingMinutes, double IdleMinutes, double AvgMovingKmh, double MaxKmh,
    double CityShare, double RuralShare, double MotorwayShare, double? FuelLitres, double? LitresPer100, double? CoolantMinWarm, double? CoolantMax, int Gaps)
{
    public FuelCoverage Total { get; init; } = new(0, 0, 0, 0);
    public FuelCoverage Driving { get; init; } = new(0, 0, 0, 0);
    public FuelCoverage Estimate { get; init; } = new(0, 0, 0, 0);
    public double? IdleLitresPerHour { get; init; }
}

public sealed record FuelCoverage(double Seconds, double DistanceKm, double Litres, int Intervals)
{
    public double? PerHundred => DistanceKm > 0 ? 100 * Litres / DistanceKm : null;
    public bool Covers(double seconds, double kilometres) =>
        Intervals >= 4 && Seconds >= 0.8 * seconds && DistanceKm >= 0.8 * kilometres && DistanceKm > 0;
}

// A trip computer for one drive recording: distance from the speed signal, time moving and idling,
// share of town, country road and motorway, and fuel used when PID 5E was recorded.
// Distance is integrated between frames; gaps longer than MaxGapSeconds are skipped, not guessed.
public static class TripSummary
{
    public const double MaxGapSeconds = 30, CityMax = 60, RuralMax = 100, WarmC = 80;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private struct Integration
    {
        private double _seconds, _km, _litres;
        private int _intervals;

        public void Add(double dt, double km, double? a, double? b)
        {
            if (a is not >= 0 || b is not >= 0) return;
            _seconds += dt;
            _km += km;
            _litres += (a.Value + b.Value) * dt / 7200;
            _intervals++;
        }

        public readonly FuelCoverage Result => new(_seconds, _km, _litres, _intervals);
    }

    private static double? EstimateRate(TelemetryFrame frame) =>
        V(frame, "maf") is > 0 and { } g ? g * 3600 / (LiveAnalysis.Stoichiometric * LiveAnalysis.PetrolDensityGramsPerLitre) : null;

    private static bool Idling(TelemetryFrame frame) => V(frame, "speed") == 0 &&
        V(frame, "rpm") is >= LiveAnalysis.IdleRpmMin and <= LiveAnalysis.IdleRpmMax;

    private static double? V(TelemetryFrame f, string key) => f.Values.FirstOrDefault(v => v.Id == key)?.Value;

    public static TripSummaryResult? Build(IReadOnlyList<TelemetryFrame> frames)
    {
        if (frames.Count < 2 || frames.Count(f => V(f, "speed") is >= 5) < 5) return null;
        double km = 0, moving = 0, idle = 0, city = 0, rural = 0, motorway = 0, movingKm = 0;
        int gaps = 0;
        Integration totalFuel = new(), driveFuel = new(), estimate = new(), idleFuel = new();
        for (int i = 1; i < frames.Count; i++)
        {
            double dt = (frames[i].CapturedAt - frames[i - 1].CapturedAt).TotalSeconds;
            if (dt <= 0) continue;
            if (dt > MaxGapSeconds) { gaps++; continue; }
            if (V(frames[i - 1], "speed") is not { } a || V(frames[i], "speed") is not { } b) continue;
            double v = (a + b) / 2, part = v * dt / 3600;
            km += part;
            var left = frames[i - 1];
            var right = frames[i];
            var r1 = V(left, "fuel-rate");
            var r2 = V(right, "fuel-rate");
            totalFuel.Add(dt, part, r1, r2);
            if (v >= 5)
            {
                moving += dt;
                movingKm += part;
                driveFuel.Add(dt, part, r1, r2);
                estimate.Add(dt, part, EstimateRate(left), EstimateRate(right));
                if (v < CityMax) city += dt;
                else if (v < RuralMax) rural += dt;
                else motorway += dt;
            }
            else
            {
                idle += dt;
                if (Idling(left) && Idling(right)) idleFuel.Add(dt, part, r1, r2);
            }
        }
        if (moving <= 0) return null;
        double total = (frames[^1].CapturedAt - frames[0].CapturedAt).TotalSeconds;
        // Fuel only when 5E covered most of the trip; a partial sum would look like a low consumption.
        var fuel = totalFuel.Result;
        bool fuelOk = fuel.Covers(total, km) && fuel.DistanceKm >= 1;
        int warmFrom = -1;
        for (int i = 0; i < frames.Count; i++) if (V(frames[i], "coolant") is >= WarmC) { warmFrom = i; break; }
        var warm = warmFrom < 0 ? [] : frames.Skip(warmFrom).Select(f => V(f, "coolant")).OfType<double>().ToArray();
        var coolant = frames.Select(f => V(f, "coolant")).OfType<double>().ToArray();
        var speeds = frames.Select(f => V(f, "speed")).OfType<double>().ToArray();
        var rest = idleFuel.Result;
        return new(km, total / 60, moving / 60, idle / 60, movingKm / (moving / 3600), speeds.Max(),
            city / moving, rural / moving, motorway / moving, fuelOk ? fuel.Litres : null, fuelOk ? fuel.PerHundred : null,
            warm.Length > 0 ? warm.Min() : null, coolant.Length > 0 ? coolant.Max() : null, gaps)
        {
            Total = fuel,
            Driving = driveFuel.Result,
            Estimate = estimate.Result,
            IdleLitresPerHour = rest.Intervals >= 2 ? rest.Litres * 3600 / rest.Seconds : null
        };
    }

    private static string N(double v, string f = "0.0") => v.ToString(f, De);
    private static string Dur(double minutes) => minutes < 1 ? N(minutes * 60, "0") + " s" : minutes < 10 ? N(minutes, "0.0") + " min" : N(minutes, "0") + " min";
    private static string P(double share) => N(share * 100, "0") + " %";

    public static LiveFinding? Finding(IReadOnlyList<TelemetryFrame> frames)
    {
        return Build(frames) is { } trip ? Finding(trip) : null;
    }

    internal static LiveFinding Finding(TripSummaryResult t)
    {
        var obs = new List<string>
        {
            $"{N(t.DistanceKm)} km in {Dur(t.DurationMinutes)}, davon {Dur(t.MovingMinutes)} in Bewegung und {Dur(t.IdleMinutes)} im Stand",
            $"Schnitt {N(t.AvgMovingKmh, "0")} km/h, höchstens {N(t.MaxKmh, "0")} km/h",
            $"Stadt {P(t.CityShare)}, Landstraße {P(t.RuralShare)}, Autobahn {P(t.MotorwayShare)} der Fahrzeit"
        };
        if (t.FuelLitres is { } l && t.LitresPer100 is { } per) obs.Add($"Mit Standzeit {N(l, "0.00")} l auf {N(t.Total.DistanceKm)} km, {N(per)} l/100 km (PID 5E)");
        obs.Add($"PID 5E und Geschwindigkeit gemeinsam über {Dur(t.Total.Seconds / 60)} und {N(t.Total.DistanceKm)} km");
        if (t.CoolantMinWarm is { } cmin && t.CoolantMax is { } cmax) obs.Add(Math.Round(cmin) == Math.Round(cmax) ? $"Kühlmittel nach dem Warmlaufen {N(cmin, "0")} °C" : $"Kühlmittel nach dem Warmlaufen {N(cmin, "0")}–{N(cmax, "0")} °C");
        string meaning = "Strecke aus dem Tachosignal des Steuergeräts berechnet; kann einige Prozent vom Kilometerzähler abweichen.";
        if (t.Gaps > 0) meaning += $" {t.Gaps} Lücke(n) über {N(MaxGapSeconds, "0")} s in der Aufzeichnung wurden nicht mitgezählt; die Strecke ist dadurch eher zu kurz.";
        return new("Fahrtübersicht", FindingLevel.Normal, string.Join(". ", obs) + ".", meaning, "—");
    }
}
