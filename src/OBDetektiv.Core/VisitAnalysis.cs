namespace OBDetektiv.Core;

// One evaluation per visit. Summary and detail views consume the same results.
internal sealed record VisitAnalysis(bool Simulated, LiveAnalysisResult? Live, ThermostatResult? Thermostat,
    IReadOnlyList<LiveFinding>? VehicleData)
{
    internal static VisitAnalysis Evaluate(VisitReportInput input)
    {
        bool simulated = input.FaultsSimulated || input.Recording?.Source is "simulation" or ElmLive.SimulationSource ||
            input.Data?.Source == ElmVehicleData.SimulationSource || input.Battery?.Source == ElmBatteryTest.SimulationSource ||
            input.History?.Rows.Any(r => r.Simulated) == true || input.FaultHistory?.Simulated == true;
        var data = input.Data is { } snapshot ? VehicleDataAnalysis.Analyze(snapshot) : null;
        if (input.Recording is not { } recording) return new(simulated, null, null, data);

        var live = LiveAnalysis.Analyze(recording, input.Engine, input.DisplacementLiters, input.Turbo);
        var codes = recording.Source == ElmLive.SimulationSource ? input.ScenarioCodes :
            input.RecordingImported || !input.FaultsMatchRecording ? null : VisitReport.CodesForRecording(recording, input.Faults, input.FaultsSimulated);
        var thermostat = ThermostatAnalysis.Analyze(recording, new(input.AmbientC, codes));
        return new(simulated, live, thermostat, data);
    }
}
