using System.Globalization;

namespace OBDetektiv.Core;

public enum ThermostatChange { Improved, Unchanged, Worse, NotComparable }

public sealed record ThermostatCompareRow(string Label, string Before, string After, string Change);

public sealed record ThermostatComparisonResult(ThermostatChange Change, string Headline, string Explanation,
    ThermostatResult Before, ThermostatResult After, IReadOnlyList<ThermostatCompareRow> Rows, IReadOnlyList<string> Caveats)
{
    public string ChangeText => Change switch
    {
        ThermostatChange.Improved => "Besser als vorher",
        ThermostatChange.Unchanged => "Kein deutlicher Unterschied",
        ThermostatChange.Worse => "Schlechter als vorher",
        _ => "Nicht vergleichbar"
    };
}

// Compares two thermostat tests, typically before and after a repair: warm-up times, the
// temperature the engine settles at, and the verdict of each test. Both tests are judged by the
// same ThermostatAnalysis; this class only puts them side by side and names what limits the
// comparison (different outside temperature, idle against drive, simulation).
public static class ThermostatComparison
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    public const double FasterShare = 0.2, SettleDifferenceC = 5, AmbientDifferenceC = 10;

    public static ThermostatComparisonResult Compare(TelemetryRecording before, TelemetryRecording after,
        ThermostatConditions? beforeConditions = null, ThermostatConditions? afterConditions = null)
    {
        var a = ThermostatAnalysis.Analyze(before, beforeConditions);
        var b = ThermostatAnalysis.Analyze(after, afterConditions);
        var caveats = new List<string>();
        bool sim(TelemetryRecording r) => r.Source is "simulation" or ElmLive.SimulationSource;
        if (sim(before) || sim(after)) caveats.Insert(0, "SIMULATION · mindestens eine Messung ist erfunden.");
        if (before.Frames[0].CapturedAt >= after.Frames[0].CapturedAt)
            caveats.Add("Die „Nachher“-Messung ist nicht jünger als die „Vorher“-Messung. Reihenfolge prüfen.");
        bool droveA = Drove(before), droveB = Drove(after);
        if (droveA != droveB) caveats.Add("Eine Messung ist ein Standtest, die andere eine Fahrt. Warmlaufzeiten sind dann nur grob vergleichbar.");
        double? ambA = beforeConditions?.AmbientC ?? Ambient(before), ambB = afterConditions?.AmbientC ?? Ambient(after);
        if (ambA is { } x && ambB is { } y && Math.Abs(x - y) >= AmbientDifferenceC)
            caveats.Add($"Außentemperatur unterschiedlich ({N(x)} °C gegenüber {N(y)} °C). Bei Kälte dauert der Warmlauf länger.");

        var rows = new List<ThermostatCompareRow>();
        foreach (var target in ThermostatAnalysis.Targets)
        {
            var ma = a.Milestones.FirstOrDefault(m => m.TargetC == target)?.Minutes;
            var mb = b.Milestones.FirstOrDefault(m => m.TargetC == target)?.Minutes;
            rows.Add(new($"{target:0} °C erreicht nach", Min(ma), Min(mb), Delta(ma, mb)));
        }
        double? settleA = Settled(before), settleB = Settled(after);
        rows.Add(new("Temperatur am Ende", Temp(settleA), Temp(settleB),
            settleA is { } sa && settleB is { } sb ? (sb - sa >= 0 ? "+" : "−") + N(Math.Abs(sb - sa)) + " °C" : "—"));
        rows.Add(new("Ergebnis", a.VerdictText, b.VerdictText, a.Verdict == b.Verdict ? "gleich" : "geändert"));

        var change = Decide(a, b, settleA, settleB);
        string headline = change switch
        {
            ThermostatChange.Improved => "Besser als vorher: der Motor wird jetzt schneller oder vollständig warm.",
            ThermostatChange.Worse => "Schlechter als vorher.",
            ThermostatChange.Unchanged => "Kein deutlicher Unterschied zwischen beiden Messungen.",
            _ => "Die beiden Messungen lassen sich nicht vergleichen."
        };
        string explanation = change switch
        {
            ThermostatChange.Improved when b.Verdict == ThermostatVerdict.NoFinding =>
                "Die neue Messung zeigt keinen Hinweis mehr auf einen Thermostatfehler. Nach einem Tausch ist das das erwartete Bild. Die Anzeige im Kombiinstrument sollte jetzt auch bei Fahrt bei etwa 90 stehen bleiben; ein Fahrtest bestätigt das.",
            ThermostatChange.Improved => "Der Warmlauf ist deutlich besser, aber die neue Messung ist noch nicht ganz unauffällig. Einzelbefunde unten ansehen.",
            ThermostatChange.Worse => "Die neue Messung ist ungünstiger als die alte. Bedingungen vergleichen (Außentemperatur, Heizung, Stand oder Fahrt) und Kühlmittelstand prüfen.",
            ThermostatChange.Unchanged when b.Verdict is ThermostatVerdict.StuckOpenSuspected =>
                "Der Motor wird weiterhin nicht richtig warm. War der Tausch schon, kommen falsches Thermostat (Öffnungstemperatur), Luft im Kühlsystem oder der Temperaturgeber in Frage.",
            ThermostatChange.Unchanged => "Beide Messungen zeigen dasselbe Bild.",
            _ => "Mindestens eine Messung reicht für die Thermostat-Prüfung nicht aus (Kaltstart und genügend lange Messung nötig)."
        };
        return new(change, headline, explanation, a, b, rows, caveats);
    }

    private static ThermostatChange Decide(ThermostatResult a, ThermostatResult b, double? settleA, double? settleB)
    {
        if (a.Verdict == ThermostatVerdict.NotAssessable || b.Verdict == ThermostatVerdict.NotAssessable) return ThermostatChange.NotComparable;
        int rank(ThermostatVerdict v) => v switch
        {
            ThermostatVerdict.NoFinding => 0, ThermostatVerdict.Borderline => 1, _ => 2
        };
        int ra = rank(a.Verdict), rb = rank(b.Verdict);
        if (rb < ra) return ThermostatChange.Improved;
        if (rb > ra) return ThermostatChange.Worse;
        double? warmA = a.Milestones.FirstOrDefault(m => m.TargetC == ThermostatAnalysis.WarmC)?.Minutes;
        double? warmB = b.Milestones.FirstOrDefault(m => m.TargetC == ThermostatAnalysis.WarmC)?.Minutes;
        if (warmA is null && warmB is not null) return ThermostatChange.Improved;
        if (warmA is not null && warmB is null) return ThermostatChange.Worse;
        if (warmA is { } wa && warmB is { } wb)
        {
            if (wb <= wa * (1 - FasterShare)) return ThermostatChange.Improved;
            if (wb >= wa * (1 + FasterShare)) return ThermostatChange.Worse;
        }
        if (settleA is { } sa && settleB is { } sb && Math.Abs(sb - sa) >= SettleDifferenceC && sa < ThermostatAnalysis.WarmC)
            return sb > sa ? ThermostatChange.Improved : ThermostatChange.Worse;
        return ThermostatChange.Unchanged;
    }

    private static IEnumerable<double> Coolant(TelemetryRecording r) =>
        r.Frames.Select(f => f.Values.FirstOrDefault(v => v.Id == "coolant")?.Value).OfType<double>().Where(v => v > ThermostatAnalysis.SensorOpenC);

    // Temperature the engine settles at: median of the last quarter of the coolant values.
    private static double? Settled(TelemetryRecording r)
    {
        var values = Coolant(r).ToArray();
        if (values.Length < 4) return null;
        var tail = values[(values.Length * 3 / 4)..].OrderBy(v => v).ToArray();
        return tail[tail.Length / 2];
    }

    private static bool Drove(TelemetryRecording r) => r.Frames.Any(f => f.Values.FirstOrDefault(v => v.Id == "speed")?.Value is > 30);

    private static double? Ambient(TelemetryRecording r) =>
        r.Frames.Select(f => f.Values.FirstOrDefault(v => v.Id == "ambient")?.Value).OfType<double>().DefaultIfEmpty(double.NaN).First() is var x && double.IsFinite(x) ? x : null;

    private static string N(double v) => v.ToString("0", De);
    private static string Min(double? m) => m is { } x ? x.ToString("0.0", De) + " min" : "nicht erreicht";
    private static string Temp(double? t) => t is { } x ? N(x) + " °C" : "—";
    private static string Delta(double? a, double? b) => (a, b) switch
    {
        ({ } x, { } y) => (y <= x ? "−" : "+") + Math.Abs(y - x).ToString("0.0", De) + " min",
        (null, not null) => "jetzt erreicht",
        (not null, null) => "nicht mehr erreicht",
        _ => "—"
    };
}
