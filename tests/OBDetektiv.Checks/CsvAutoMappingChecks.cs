using OBDetektiv.Core;

// Invented log layouts in the style of common OBD app exports (no third-party files used).
internal static class CsvAutoMappingChecks
{
    private const string English =
        "Time (s),Engine RPM (rpm),Vehicle speed (km/h),Engine Coolant Temperature (°C),Intake Manifold Absolute Pressure (kPa),Mass Air Flow Rate (g/s),Calculated engine load (%),Control module voltage (V),Boost pressure (psi),GPS Speed (km/h),Engine oil temperature (°C),Short term fuel trim Bank 1 (%),Long term fuel trim Bank 1 (%)\n" +
        "0.0,820,0,86,101,11.2,22,14.1,0.1,0,90,1.6,2.3\n" +
        "1.0,2950,64,88,215,105.3,88,14.0,16.8,63,92,-0.8,2.3\n" +
        "2.0,3020,72,89,228,110.9,91,14.0,18.2,71,93,0.0,2.3\n";

    private const string German =
        "Zeitstempel;Drehzahl 1/min;Kühlmitteltemperatur °C;Saugrohrdruck mbar;Luftmasse kg/h;Motorlast %;Spannung V;Außentemperatur °C;Leerlaufdrehzahl Soll 1/min;Ladeluftdruck mbar\n" +
        "2026-03-01T10:00:00+01:00;812;84,5;1012;40,3;21,5;14,12;6,5;800;1010\n" +
        "2026-03-01T10:00:02+01:00;815;85,0;1010;40,1;21,0;14,10;6,5;800;1008\n";

    private const string Imperial =
        "time\tengine speed\tspeed (mph)\tcoolant (°F)\tambient air temperature (°F)\tbarometric pressure (psi)\n" +
        "0\t800\t0\t190\t50\t14.5\n1\t810\t0\t191\t50\t14.5\n";

    internal static void Run(Action<bool, string> check)
    {
        var en = CsvAutoMapping.Suggest(English);
        string M(CsvSuggestion s, string metric) => s.Columns.SingleOrDefault(c => c.Metric == metric)?.Header ?? "";
        check(en.Separator == "," && en.DecimalSeparator == "." && en.TimeHeader == "Time (s)" && en.TimeFormat == "elapsed-seconds", "English log: separator, decimal point and relative time recognised");
        check(M(en, "rpm") == "Engine RPM (rpm)" && M(en, "speed") == "Vehicle speed (km/h)" && M(en, "coolant").StartsWith("Engine Coolant") &&
              M(en, "map").StartsWith("Intake Manifold") && M(en, "maf").StartsWith("Mass Air") && M(en, "load").StartsWith("Calculated") &&
              M(en, "voltage").StartsWith("Control") && M(en, "oil").StartsWith("Engine oil") && M(en, "stft1").StartsWith("Short") && M(en, "ltft1").StartsWith("Long"),
            "English log: all OBD columns mapped");
        check(en.Unmatched.Contains("Boost pressure (psi)") && en.Unmatched.Contains("GPS Speed (km/h)") && en.Columns.All(c => !c.UnitAssumed),
            "Boost and GPS speed never taken as OBD values; units read from headers");
        bool needsStart = false; try { en.ToMapping(); } catch (InvalidDataException) { needsStart = true; }
        check(needsStart, "Relative time needs a start time from the person");
        var rec = ExternalMeasurements.Parse(English, en.ToMapping(ExternalMeasurements.ExplicitStart("2026-03-01T10:00:00+01:00")));
        double V(int frame, string key) => rec.Frames[frame].Values.Single(v => v.Id == key).Value!.Value;
        check(rec.Frames.Count == 3 && V(2, "rpm") == 3020 && V(2, "oil") == 93 && V(1, "stft1") == -0.8 && rec.Frames[0].Values.Count == ObdMode01.Pids.Count + 3,
            "English log imports with extended values");
        var analysis = LiveAnalysis.Analyze(rec, EngineKind.Diesel, 2.0, true);
        check(analysis.Findings.Any(f => f.Area == "Motoröl") && analysis.Findings.Any(f => f.Area.StartsWith("Gemisch")) && analysis.Findings.Any(f => f.Area == "Ladedruck unter Last"),
            "Imported log gets the same analysis as an own recording");

        var de = CsvAutoMapping.Suggest(German);
        check(de.Separator == ";" && de.DecimalSeparator == "," && de.TimeFormat == "iso-offset" && de.TimeHeader == "Zeitstempel", "German log: semicolon, decimal comma, ISO time");
        check(de.Columns.Single(c => c.Metric == "map").Unit == "mbar-absolute" && de.Columns.Single(c => c.Metric == "maf").Unit == "kg/h" &&
              de.Columns.Single(c => c.Metric == "rpm").Header == "Drehzahl 1/min" && de.Columns.Single(c => c.Metric == "ambient").Unit == "°C" && de.Columns.Single(c => c.Metric == "voltage").Unit == "V",
            "German log: units including mbar and kg/h");
        check(de.Unmatched.Contains("Leerlaufdrehzahl Soll 1/min") && de.Unmatched.Contains("Ladeluftdruck mbar"), "Set values and charge air pressure stay unmapped");
        var deRec = ExternalMeasurements.Parse(German, de.ToMapping());
        double D(string key) => deRec.Frames[0].Values.Single(v => v.Id == key).Value!.Value;
        check(Math.Abs(D("map") - 101.2) < 0.001 && Math.Abs(D("maf") - 40.3 / 3.6) < 0.001 && D("coolant") == 84.5, "German log: values converted to OBD units");

        var im = CsvAutoMapping.Suggest(Imperial);
        check(im.Separator == "\t" && im.Columns.Single(c => c.Metric == "coolant").Unit == "°F" && im.Columns.Single(c => c.Metric == "ambient").Unit == "°F" &&
              im.Columns.Single(c => c.Metric == "speed").Unit == "mph" && im.Columns.Single(c => c.Metric == "rpm").UnitAssumed,
            "Imperial log: °F and mph recognised, missing rpm unit marked as assumed");
        check(im.Unmatched.Contains("barometric pressure (psi)") && im.Notes.Any(n => n.Contains("psi")), "Unsupported unit (psi) not converted silently");
        var imRec = ExternalMeasurements.Parse(Imperial, im.ToMapping(ExternalMeasurements.ExplicitStart("2026-03-01T10:00:00+01:00")));
        check(Math.Abs(imRec.Frames[0].Values.Single(v => v.Id == "coolant").Value!.Value - 87.78) < 0.01, "Fahrenheit converted");

        bool garbage = false; try { CsvAutoMapping.Suggest("a;b\n1;2\n").ToMapping(); } catch (InvalidDataException) { garbage = true; }
        check(garbage, "Unknown columns give no mapping");
    }
}
