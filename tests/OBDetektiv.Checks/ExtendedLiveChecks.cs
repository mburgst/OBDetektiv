using OBDetektiv.Core;

internal static class ExtendedLiveChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(!new ElmLivePlan(10, 1, true).Valid && new ElmLivePlan(10, 2, true).Valid && new ElmLivePlan(10, 1).Valid, "Extended live set needs at least 2 s");
        var ok = ElmLiveLab.Run("extended-ok");
        var rec = ok.Result.Recording!;
        check(ok.Passed && rec.Frames[0].Values.Count == ObdMode01.Pids.Count + ObdMode01.Extra.Count, "Extended recording carries all extra values");
        check(ok.Commands.Contains("015C") && ok.Commands.Contains("0106") && !ok.Commands.Any(c => c is "0902" or "04"), "Extended set reads only allowed Mode 01 values");
        var basic = ElmLiveLab.Run("warm-idle");
        check(basic.Result.Recording!.Frames[0].Values.Count == ObdMode01.Pids.Count && !basic.Commands.Contains("0106"), "Basic plan stays at eight values");
        double V(TelemetryRecording r, string k) => r.Frames[0].Values.Single(v => v.Id == k).Value!.Value;
        check(Math.Abs(V(rec, "rail") - 300) < 0.01 && Math.Abs(V(rec, "oil") - 92) < 0.01 && Math.Abs(V(rec, "baro") - 98) < 0.01 && Math.Abs(V(rec, "ltft1") - 2.34375) < 0.001, "Extra values decoded with J1979 formulas");
        var json = ReportJson.Serialize(rec);
        check(Telemetry.Parse(json).Frames[0].Values.Count == rec.Frames[0].Values.Count, "Extended recording survives save and load");
        var foreign = rec with { Source = "simulation" };
        bool rejected = false; try { Telemetry.Validate(foreign with { Frames = foreign.Frames.Select(f => f with { Values = f.Values.Select(v => v with { Quality = "synthetic" }).ToArray() }).ToArray() }); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "Extra values only allowed in ELM live recordings");
        var missingBase = rec with { Frames = rec.Frames.Select(f => f with { Values = f.Values.Where(v => v.Id != "rpm").ToArray() }).ToArray() };
        rejected = false; try { Telemetry.Validate(missingBase); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "Basic values stay mandatory");

        bool ValidFrame(params Measurement[] values)
        {
            try { Telemetry.Validate(rec with { Frames = [rec.Frames[0] with { Values = values }] }); return true; }
            catch (InvalidDataException) { return false; }
        }
        var values = rec.Frames[0].Values.ToArray();
        check(ValidFrame(values.Reverse().ToArray()), "Telemetry accepts a different PID order");
        check(!ValidFrame([.. values[..^1], values[0]]), "Telemetry rejects a duplicate optional-slot value");
        check(!ValidFrame([.. values[..^1], values[^1] with { Id = null! }]), "Telemetry rejects a missing key as invalid data");
        check(!ValidFrame([.. values[..^1], values[^1] with { Id = "FUEL-RATE" }]), "Telemetry keys stay case sensitive");
        check(!ValidFrame([.. values[..^1], values[^1] with { Value = double.NaN }]), "Telemetry rejects non-finite optional values");

        var lean = LiveAnalysis.Analyze(ElmLiveLab.Run("mixture-lean").Result.Recording!);
        check(lean.Findings.Single(f => f.Area.StartsWith("Gemisch")).Level == FindingLevel.Abnormal && lean.Findings.Single(f => f.Area.StartsWith("Gemisch")).Meaning.Contains("Falschluft"), "Lean mixture flagged with likely causes");
        var good = LiveAnalysis.Analyze(rec);
        check(good.Findings.Single(f => f.Area.StartsWith("Gemisch")).Level == FindingLevel.Normal && good.Findings.Single(f => f.Area == "Motoröl").Level == FindingLevel.Normal && good.Findings[0].Level == FindingLevel.Normal, "Normal extended values without findings, no false gaps");
        check(LiveAnalysis.Analyze(basic.Result.Recording!).Findings.All(f => !f.Area.StartsWith("Gemisch") && f.Area != "Motoröl"), "Basic recording gets no mixture finding");

        var thermo = ThermostatAnalysis.Analyze(ElmLiveLab.Run("thermostat-open-oil").Result.Recording!);
        check(thermo.Verdict == ThermostatVerdict.StuckOpenSuspected && thermo.Findings.Single(f => f.Area == "Öl und Kühlmittel").Level == FindingLevel.Abnormal, "Oil warmer than coolant supports stuck-open thermostat");
        var thermoOk = ThermostatAnalysis.Analyze(ElmLiveLab.Run("thermostat-ok").Result.Recording!);
        check(thermoOk.Findings.All(f => f.Area != "Öl und Kühlmittel"), "No oil finding without oil values");
    }
}
