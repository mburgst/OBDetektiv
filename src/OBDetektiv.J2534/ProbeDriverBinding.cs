namespace OBDetektiv.J2534;

public sealed record ProbeDriverBinding(string DriverId,string LibraryPath,string Sha256)
{
    public string[] Options() => ["--sha256", Sha256, "--dll-path", LibraryPath];

    public static ProbeDriverBinding ForEcu(string driverId, string[] options)
    {
        if (string.IsNullOrWhiteSpace(driverId) ||
            options is not ["--sha256", { } hash, "--dll-path", { } path])
            throw new ArgumentException("Fahrzeugabfrage benötigt --sha256 HASH --dll-path PATH aus der geprüften Adaptervorbereitung.");
        ValidateExpectation(hash, path);
        return new(driverId, path, hash);
    }

    public void RequireRegistration(Driver driver)
    {
        if (string.IsNullOrWhiteSpace(DriverId) || !IsSha256(Sha256) ||
            string.IsNullOrWhiteSpace(LibraryPath) || !Path.IsPathFullyQualified(LibraryPath) ||
            driver.Id != DriverId || !SamePath(driver.LibraryPath, LibraryPath))
            throw new InvalidOperationException("Treiberzuordnung weicht von der Adapterprobe ab. Erneut statisch prüfen.");
    }

    public void RequireInspection(Driver selected, DriverInspectionResult report)
    {
        RequireRegistration(selected);
        FromInspection(selected,report).RequireExpected(Sha256,LibraryPath);
        if (report.ProbeExports?.Entries.Any(e => e.Name == "PassThruIoctl" && e.State == "missing") == true)
            throw new InvalidOperationException("Keine Spannungsprüfung verfügbar. Fahrzeugabfrage gestoppt.");
    }
    public static bool IsSha256(string? value)=>value is {Length:64}&&value.All(Uri.IsHexDigit);

    public static void ValidateExpectation(string? expectedHash,string? expectedPath)
    {
        if(expectedHash is not null&&!IsSha256(expectedHash))
            throw new ArgumentException("SHA-256 muss aus genau 64 Hexzeichen bestehen.");
        if(expectedPath is not null&&(expectedHash is null||!Path.IsPathFullyQualified(expectedPath)))
            throw new ArgumentException("Der erwartete DLL-Pfad muss absolut sein und benötigt einen SHA-256-Wert.");
    }

    public static ProbeDriverBinding FromInspection(Driver selected,DriverInspectionResult inspected)
    {
        if(inspected.Source!="offline-driver-inspection"||inspected.DriverId!=selected.Id||
            !Path.IsPathFullyQualified(selected.LibraryPath)||!SamePath(inspected.RegisteredLibraryPath,selected.LibraryPath)||
            inspected.Api!="04.04"||inspected.Api!=selected.Api||inspected.PeArchitecture!=selected.Architecture)
            throw new InvalidDataException("Statische Prüfung gehört nicht zum ausgewählten registrierten Treiber.");
        if(!inspected.ProbeCandidate||!IsSha256(inspected.Sha256))
            throw new InvalidOperationException("Statische DLL-Prüfung für die Adapterprobe nicht bestanden.");
        return new(selected.Id,selected.LibraryPath,inspected.Sha256!);
    }

    public void RequireExpected(string? expectedHash,string? expectedPath)
    {
        ValidateExpectation(expectedHash,expectedPath);
        if(expectedPath is not null&&!SamePath(LibraryPath,expectedPath))
            throw new InvalidOperationException("Registrierter DLL-Pfad hat sich geändert. Treiber erneut statisch prüfen.");
        if(expectedHash is not null&&!MatchesHash(Sha256,expectedHash))
            throw new InvalidOperationException("DLL-Fingerabdruck hat sich geändert. Treiber erneut statisch prüfen.");
    }

    public static bool MatchesHash(string? observed,string expected)=>IsSha256(observed)&&IsSha256(expected)&&
        string.Equals(observed,expected,StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string? left,string right)=>string.Equals(left,right,StringComparison.Ordinal);
}
