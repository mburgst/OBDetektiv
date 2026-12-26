using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

internal enum VisitOrigin { Empty, Example, Experimental, Import }

// Local, in-memory visits. A profile change can reopen evidence, never a hardware operation.
public sealed class VisitSession
{
    internal VisitSession(VehicleProfile? profile)
    {
        ProfileId = profile?.Id;
        Vehicle = profile is null ? "" : $"{profile.Label} · {profile.Model}".Trim(' ', '·');
        if (Vehicle.Length > VisitReport.MaxVehicle) Vehicle = Vehicle[..VisitReport.MaxVehicle];
    }

    public Guid Id { get; } = Guid.NewGuid();
    public string? ProfileId { get; }
    public DateTimeOffset Started { get; } = DateTimeOffset.Now;
    internal VisitOrigin Origin { get; set; }
    internal string Vehicle { get; set; }
    internal string Notes { get; set; } = "";
    internal string Conditions { get; set; } = "";
    internal string Reason { get; set; } = "";
    internal string ReferenceStatus { get; set; } = "";
    internal string Ambient { get; set; } = "";
    internal DateTimeOffset? Saved { get; set; }
    internal TelemetryRecording? Recording { get; set; }
    internal VehicleDataSnapshot? Data { get; set; }
    internal ElmBatteryResult? Battery { get; set; }
    internal IReadOnlyList<string>? ScenarioCodes { get; set; }
    internal VisitFaultReading? Faults { get; private set; }
    internal string LastAttempt { get; private set; } = "";
    internal VisitContext Context => new(Id, ProfileId, Started, Origin switch
    {
        VisitOrigin.Example => "SIMULATION",
        VisitOrigin.Import => "Import · Zuordnung ungeprüft",
        VisitOrigin.Experimental => "experimentell · Fahrzeugidentität ungeprüft",
        _ => "ohne Messung"
    }, Faults, LastAttempt);

    public override string ToString() => $"{Started:dd.MM. HH:mm:ss} · {Id.ToString("N")[..8]} · {Context.Origin}";

    internal void RecordFaults(ElmFaultResult? attempt)
    {
        Saved = null;
        var reading = attempt is null ? null : VisitFaultReading.From(attempt, Origin == VisitOrigin.Example);
        if (reading is null || (!reading.Complete && Faults is { Complete: true }))
        {
            string reason = attempt is null ? "abgebrochen" : $"{attempt.Stage} · {attempt.State} · unvollständig";
            LastAttempt = $"Letzter Leseversuch {reason}. " + (Faults is null
                ? "Kein auswertbarer Befund." : "Der angezeigte Befund stammt aus der früheren Lesung.");
            return;
        }
        Faults = reading;
        LastAttempt = "";
    }
}

internal sealed class VisitWorkspace
{
    private readonly List<VisitSession> _sessions = [new(null)];
    private readonly Dictionary<string, VisitSession> _last = [];
    public VisitSession Current => _sessions[0];
    public VisitSession[] Choices => _sessions.Where(s => s.ProfileId == Current.ProfileId).ToArray();

    public void Open(VehicleProfile? profile, VisitSession? choice = null, bool create = false)
    {
        if (choice != null && (choice.ProfileId != profile?.Id || !_sessions.Contains(choice)))
            throw new InvalidOperationException("Termin gehört nicht zu diesem Profil.");
        _last[Current.ProfileId ?? ""] = Current;
        var next = choice ?? (create ? null : _last.GetValueOrDefault(profile?.Id ?? "")) ?? new VisitSession(profile);
        _sessions.Remove(next);
        _sessions.Insert(0, next);
    }
}
