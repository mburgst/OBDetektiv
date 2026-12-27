using System.ComponentModel;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed record ManeuverRow(string Field, string Before, string After, string Difference);

public sealed class VisitManeuversViewModel : INotifyPropertyChanged
{
    private readonly IReadOnlyList<ManeuverMatch> _sections;
    private int _selected;

    internal VisitManeuversViewModel(ManeuverComparison comparison, string leftHeading, string rightHeading)
    {
        LeftHeading = leftHeading;
        RightHeading = rightHeading;
        _sections = comparison.Sections;
        Choices = _sections.Select((s, i) => $"{i + 1} · {Describe(s)}").ToArray();
        Heading = comparison.Matched switch
        {
            0 => "Fahrmanöver und Betriebszustände · keine passenden Paare",
            1 => "Fahrmanöver und Betriebszustände · 1 Paar",
            _ => $"Fahrmanöver und Betriebszustände · {comparison.Matched} Paare"
        };
        Coverage = DescribeCoverage(comparison);
        if (HasSections) Rows = DescribeRows(_sections[0]);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Heading { get; }
    public string LeftHeading { get; }
    public string RightHeading { get; }
    public string Coverage { get; }
    public bool HasSections => _sections.Count > 0;
    public IReadOnlyList<string> Choices { get; }
    public IReadOnlyList<ManeuverRow> Rows { get; private set; } = [];
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            if (value < 0 || value >= _sections.Count || value == _selected) return;
            _selected = value;
            Rows = DescribeRows(_sections[value]);
            PropertyChanged?.Invoke(this, new(nameof(SelectedIndex)));
            PropertyChanged?.Invoke(this, new(nameof(Rows)));
        }
    }

    private static string DescribeCoverage(ManeuverComparison report)
    {
        if (!report.Compatible)
            return "Herkunft, Quelle oder Fahrzeugangabe unterschiedlich. Die Abschnitte werden nicht zugeordnet.";
        string coverage = report.Sections.Count == 0 ? "Kein ausreichend langer Abschnitt erkannt."
            : report.OnlyBefore + report.OnlyAfter == 0 ? "Alle erkannten Abschnitte sind zugeordnet."
            : $"Abschnitte ohne Gegenstück · links {report.OnlyBefore} · rechts {report.OnlyAfter}";
        if (report.UnknownBefore + report.UnknownAfter > 0)
            coverage += $"\nRahmen ohne verwertbare Betriebsdaten · links {report.UnknownBefore} · rechts {report.UnknownAfter}";
        return coverage;
    }

    private static string Describe(ManeuverMatch match)
    {
        var section = match.Before ?? match.After!;
        string motion = section.Motion switch
        {
            DrivingMotion.Stationary => "Stand bei 0 1/min",
            DrivingMotion.Idle => "Leerlauf",
            DrivingMotion.RaisedRpm => "Erhöhte Drehzahl im Stand",
            DrivingMotion.Steady => "Gleichmäßige Fahrt",
            DrivingMotion.Accelerating => "Beschleunigung",
            DrivingMotion.Slowing => "Verzögerung",
            _ => throw new ArgumentOutOfRangeException(nameof(match))
        };
        string load = section.LoadBand switch
        {
            OperatingState.LowLoad => "wenig Last",
            OperatingState.HighLoad => "hohe Last",
            _ => "mittlere Last"
        };
        string temperature = section.Temperature switch
        {
            EngineTemperatureState.Cold => "kalt",
            EngineTemperatureState.WarmingUp => "Warmlauf",
            EngineTemperatureState.Warm => "warm",
            EngineTemperatureState.Hot => "heiß",
            _ => "Temperatur offen"
        };
        string side = match.Paired ? "" : match.Before == null ? "nur rechts · " : "nur links · ";
        return $"{side}{motion} · {load} · {temperature} · Rahmen {Range(match.Before)} ↔ {Range(match.After)}";
    }

    private static string Range(ManeuverSection? s) => s == null ? "–" : $"{s.FirstFrame}–{s.LastFrame}";

    private static IReadOnlyList<ManeuverRow> DescribeRows(ManeuverMatch match)
    {
        static string Start(ManeuverSection? s) => s?.Start.ToString("dd.MM.yyyy HH:mm:ss.FFFFFFF zzz") ?? "–";
        static string Span(ManeuverSection? s) => s == null ? "–" : $"{s.Seconds:0.###} s · {s.FrameCount} Rahmen";
        static string Speed(ManeuverSection? s) => s == null ? "–" : $"{s.StartSpeed:0.#} → {s.EndSpeed:0.#} km/h";
        var a = match.Before;
        var b = match.After;
        var rows = new List<ManeuverRow>
        {
            new("Beginn", Start(a), Start(b), ""),
            new("Dauer", Span(a), Span(b), Delta(b?.Seconds - a?.Seconds, "s")),
            new("Tempo von → bis", Speed(a), Speed(b), "")
        };
        foreach (var m in match.Metrics.OrderByDescending(m => m.Difference is not null and not 0))
            rows.Add(new(m.Label, Reading(m.Before, m.Unit), Reading(m.After, m.Unit), Delta(m.Difference, m.Unit)));
        return rows;
    }

    private static string Reading(ManeuverValue? value, string unit)
    {
        if (value == null) return "–";
        if (value.Mean is double mean) return $"{mean:0.###} {unit}";
        if (value.Absent == value.Total) return "Nicht enthalten";
        string absent = value.Absent > 0 ? $" · {value.Absent} nicht enthalten" : "";
        return $"{value.Valid}/{value.Total} Werte · {string.Join(", ", value.Qualities)}{absent}";
    }

    private static string Delta(double? difference, string unit)
    {
        if (difference is not double value) return "–";
        if (unit == "%") unit = "%-Pkt.";
        string number = Math.Abs(value) is > 0 and < 0.001 ? value.ToString("G3") : value.ToString("0.###");
        return $"{(value > 0 ? "+" : "")}{number} {unit}";
    }
}
