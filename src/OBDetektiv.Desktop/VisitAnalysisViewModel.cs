using Avalonia.Media;
using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

public sealed class VisitAnalysisViewModel
{
    private readonly VisitReportInput _evidence;
    private readonly VehicleProfile? _profile;
    internal VisitAnalysis Result { get; }
    private ThermostatResult? Thermostat => Result.Thermostat;
    private readonly (FindingLevel Level, string Text) _verdict;

    internal VisitAnalysisViewModel(VisitReportInput input, VehicleProfile? profile)
    {
        _evidence = input;
        _profile = profile;
        Result = VisitAnalysis.Evaluate(input);
        if (input.Recording is { } recording)
            PressureQuality = ObservationCoverage.Pressure(recording, recording.Frames.Any(f => f.Values.Any(v => v.Id == "speed" && v.Value > 0))).Summary;
        if (input.Recording is { } later && input.Data is { FreezeFrameDtc: not null } snapshot && FreezeFrameStory.Read(snapshot) != null)
            FreezeCoverage = input.DataMatchRecording ? OperatingConditions.FreezeFrame(snapshot, later).Summary
                : "Vergleich offen · Freeze Frame und Messung stammen aus verschiedenen Sitzungen.";
        (VehicleDataFindings, _verdict) = VehicleSummary(Result.VehicleData, input.Data, profile);
    }

    internal static (IReadOnlyList<LiveFinding> Findings, (FindingLevel Level, string Text) Verdict) VehicleSummary(
        IReadOnlyList<LiveFinding>? findings, VehicleDataSnapshot? data, VehicleProfile? profile)
    {
        if (findings is null || data is null) return ([], default);
        var verdict = VehicleDataAnalysis.VerdictFrom(findings);
        if (profile != null && data.Source != ElmVehicleData.SimulationSource &&
            VehicleProfileHints.ProfileMatch(profile.Label, profile.Engine + " " + profile.Model, data) is { } match)
            return ([match, .. findings], verdict);
        return (findings, verdict);
    }

    // Acquisitions replace immutable snapshots. A text edit, repaint or replay tick is not new evidence.
    internal bool Matches(VisitReportInput input, VehicleProfile? profile) =>
        _profile == profile && _evidence.Context?.Id == input.Context?.Id &&
        ReferenceEquals(_evidence.Recording, input.Recording) && ReferenceEquals(_evidence.Data, input.Data) &&
        ReferenceEquals(_evidence.Faults, input.Faults) && ReferenceEquals(_evidence.ScenarioCodes, input.ScenarioCodes) &&
        ReferenceEquals(_evidence.History, input.History) && ReferenceEquals(_evidence.FaultHistory, input.FaultHistory) &&
        ReferenceEquals(_evidence.Battery, input.Battery) && _evidence.AmbientC == input.AmbientC &&
        _evidence.DataMatchRecording == input.DataMatchRecording && _evidence.FaultsMatchRecording == input.FaultsMatchRecording &&
        _evidence.RecordingImported == input.RecordingImported && _evidence.FaultsSimulated == input.FaultsSimulated &&
        _evidence.Engine == input.Engine && _evidence.DisplacementLiters == input.DisplacementLiters && _evidence.Turbo == input.Turbo;

    public string FreezeCoverage { get; } = "";
    public string PressureQuality { get; } = "";
    public IReadOnlyList<LiveFinding> LiveFindings => Result.Live?.Findings ?? [];
    public string LiveAnalysisLimits => Result.Live is { } live ? string.Join("\n", live.Limits) : "Noch keine Messung geladen.";
    public IReadOnlyList<LiveFinding> VehicleDataFindings { get; } = [];
    public string VehicleDataVerdict => _verdict.Text ?? "";
    public IBrush VehicleDataAccent => VehicleAccent(_verdict.Level);
    internal static IBrush VehicleAccent(FindingLevel level) => level switch
    {
        FindingLevel.Abnormal => Brushes.DarkOrange, FindingLevel.Notice => Brushes.Goldenrod,
        FindingLevel.Normal => Brushes.SeaGreen, _ => Brushes.SlateGray
    };

    public string ThermostatHeadline => Thermostat?.Headline ?? "Noch keine Messung";
    public string ThermostatExplanation => Thermostat is { } t ? t.Explanation
        : "Thermostat-Test einstellen, kalt starten und im Leerlauf messen. Die Bewertung erscheint hier automatisch.";
    public string ThermostatMilestones => Thermostat is { } t && t.Milestones.Count > 0 ? "Warmlauf: " + t.MilestoneText : "";
    public IReadOnlyList<LiveFinding> ThermostatFindings => Thermostat?.Findings ?? [];
    public IReadOnlyList<string> ThermostatRemedies => Thermostat?.Remedies ?? ThermostatAnalysis.Remedies(ThermostatVerdict.NotAssessable);
    public string ThermostatLimits => Thermostat is { } t ? string.Join("\n", t.Limits) : "";
    public IBrush ThermostatAccent => Thermostat?.Verdict switch
    {
        ThermostatVerdict.NoFinding => Brushes.SeaGreen,
        ThermostatVerdict.Borderline => Brushes.Goldenrod,
        ThermostatVerdict.StuckOpenSuspected or ThermostatVerdict.SensorSuspected => Brushes.DarkOrange,
        ThermostatVerdict.Overheating => Brushes.Firebrick,
        _ => Brushes.SlateGray
    };
}
