namespace OBDetektiv.Core;

// An immutable observation has no connection handle, raw trace or reusable adapter consent.
public sealed record VisitFaultReading(string Source, string Responder, DateTimeOffset? CapturedUtc,
    bool Simulated, IReadOnlyList<VisitFaultSection> Sections)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Complete => Sections.All(s => s.Read);

    public static VisitFaultReading? From(ElmFaultResult result, bool simulated) =>
        result.Report is { } report
            ? new(report.Source, report.Responder, result.CapturedUtc, simulated, VisitReport.FromElm(result))
            : null;

    public string Describe() =>
        $"{(Simulated ? "SIMULATION" : "experimentell")} · {Source} · {Responder} · " +
        (CapturedUtc is { } t ? t.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss") : "Messzeit unbekannt") +
        (Complete ? " · vollständig" : " · unvollständig");
}

public sealed record VisitContext(Guid Id, string? ProfileId, DateTimeOffset Started, string Origin,
    VisitFaultReading? Reading, string LastAttempt)
{
    // Do not publish the local profile key or the complete session identifier.
    public string Summary => $"Termin {Id.ToString("N")[..8]} vom {Started:dd.MM.yyyy HH:mm} · " +
        (ProfileId is null ? "ohne Profil" : "Profil zugeordnet") + $" · {Origin}" +
        (Reading is null ? "" : $" · Fehlerspeicher {Reading.Describe()}") +
        (LastAttempt.Length == 0 ? "" : $" · {LastAttempt}");
}
