namespace OBDetektiv.Core;

// What a vehicle profile (free text: model, engine) adds to the evaluation: the engine kind, so that
// limits that differ between diesel and petrol fit, and a check that a reading belongs to the profile.
public enum EngineKind { Unknown, Diesel, Petrol }

public static class VehicleProfileHints
{
    private static readonly string[] DieselWords = ["tdi", "diesel", "cdi", "hdi", "dci", "crdi", "tdci", "bluetec", "d-4d", "jtd", "multijet", "skyactiv-d"];
    private static readonly string[] PetrolWords = ["tfsi", "tsi", "fsi", "benzin", "petrol", "gasoline", "mpi", "ecoboost", "vtec", "turbo-benzin", "skyactiv-g"];

    public static EngineKind FromText(string? engine)
    {
        var t = (engine ?? "").ToLowerInvariant();
        bool d = DieselWords.Any(w => t.Contains(w, StringComparison.Ordinal));
        bool p = PetrolWords.Any(w => t.Contains(w, StringComparison.Ordinal));
        return d == p ? EngineKind.Unknown : d ? EngineKind.Diesel : EngineKind.Petrol;
    }

    // Engine kind as reported by the control unit: readiness ignition type, else PID 51 fuel type.
    public static EngineKind FromData(VehicleDataSnapshot data)
    {
        if (data.Readiness?.IgnitionType == "compression") return EngineKind.Diesel;
        if (data.Readiness?.IgnitionType == "spark")
        {
            var fuel = data.Values.FirstOrDefault(v => v.Key == "fuel-type")?.Value;
            return fuel is 1 ? EngineKind.Petrol : fuel is null ? EngineKind.Petrol : EngineKind.Unknown;
        }
        return EngineKind.Unknown;
    }

    // Displacement in litres from free text such as "2.0 TDI", "1,4 TSI", "3.0l" or "1968 ccm".
    // Only plausible car engine sizes (0.6–8.0 l) are accepted; anything else stays unknown.
    public static double? DisplacementLiters(string? text)
    {
        var t = (text ?? "").ToLowerInvariant();
        // Parse only invariant digits. The superscript in cm³ is not a regex word character.
        var ccm = System.Text.RegularExpressions.Regex.Match(t, @"(?<![\d.,])([0-9]{3,4})\s*(ccm|cm3|cm³|cc)(?![\w\p{N}])");
        if (ccm.Success) return Plausible(int.Parse(ccm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) / 1000.0);
        var litres = System.Text.RegularExpressions.Regex.Match(t, @"(?<![\d.,])([0-9])[.,]([0-9])(?![\d.,])\s*(l\b|liter|[a-z])?");
        if (litres.Success && (litres.Groups[3].Success || DieselWords.Concat(PetrolWords).Any(w => t.Contains(w, StringComparison.Ordinal))))
            return Plausible(double.Parse(litres.Groups[1].Value + "." + litres.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        return null;
        static double? Plausible(double l) => l is >= 0.6 and <= 8.0 ? l : null;
    }

    private static readonly string[] TurboWords = ["tdi", "tfsi", "tsi", "turbo", "cdi", "hdi", "dci", "crdi", "tdci", "bluetec", "ecoboost", "multijet", "d-4d", "jtd"];

    // A charged engine is expected for current diesel engines and for names that say so (TFSI, TSI, turbo).
    // null means: the text does not tell.
    public static bool? TurboExpected(string? text, EngineKind kind)
    {
        var t = (text ?? "").ToLowerInvariant();
        if (t.Contains("sauger") || t.Contains("naturally aspirated")) return false;
        if (TurboWords.Any(w => t.Contains(w, StringComparison.Ordinal))) return true;
        return kind == EngineKind.Diesel ? true : null;
    }

    public static string Name(EngineKind k) => k switch { EngineKind.Diesel => "Diesel", EngineKind.Petrol => "Benziner", _ => "unbekannt" };

    public static LiveFinding? ProfileMatch(string profileName, string engineText, VehicleDataSnapshot data)
    {
        var profile = FromText(engineText);
        var ecu = FromData(data);
        if (profile == EngineKind.Unknown || ecu == EngineKind.Unknown) return null;
        return profile == ecu
            ? new("Fahrzeugprofil", FindingLevel.Normal, $"Profil „{profileName}“ ({Name(profile)}) passt zum Steuergerät ({Name(ecu)}).", "—", "—")
            : new("Fahrzeugprofil", FindingLevel.Notice, $"Profil „{profileName}“ ist ein {Name(profile)}, das Steuergerät meldet einen {Name(ecu)}.",
                "Die Lesung stammt vermutlich von einem anderen Fahrzeug, oder das Profil ist falsch ausgefüllt.", "Richtiges Profil wählen, bevor die Lesung im Verlauf ausgewertet wird.");
    }
}
