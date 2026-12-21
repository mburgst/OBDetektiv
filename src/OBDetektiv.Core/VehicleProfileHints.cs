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
