using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

// Every process starts a fresh acquisition context, even when continuing an existing visit.
public sealed class VisitSession
{
    private readonly Guid _acquisition = Guid.NewGuid();
    private VisitObservation<VisitFaultReading>? _faults;
    private VisitObservation<TelemetryRecording>? _recording;
    private VisitObservation<VehicleDataSnapshot>? _data;
    private VisitObservation<VisitBattery>? _battery;

    internal VisitSession(VehicleProfile? profile)
    {
        ProfileId = profile?.Id;
        Vehicle = profile is null ? "" : $"{profile.Label} · {profile.Model}".Trim(' ', '·');
        if (Vehicle.Length > VisitReport.MaxVehicle) Vehicle = Vehicle[..VisitReport.MaxVehicle];
    }

    internal VisitSession(StoredVisit saved)
    {
        Persisted = saved.Index;
        var visit = saved.Snapshot;
        Id = visit.Id;
        ProfileId = visit.ProfileId;
        Started = visit.Started;
        Origin = visit.Origin;
        Vehicle = visit.Vehicle;
        Notes = visit.Notes;
        Ambient = visit.Ambient;
        Conditions = visit.Conditions;
        Reason = visit.Reason;
        _faults = visit.Faults;
        LastAttempt = visit.LastAttempt;
        _recording = visit.Recording;
        ScenarioCodes = visit.ScenarioCodes;
        _data = visit.Data;
        _battery = visit.Battery;
    }

    internal VisitSnapshot Snapshot() => new(Id, ProfileId, Started, Origin, Vehicle, Notes, Ambient,
        Conditions, Reason, _faults, LastAttempt, _recording, ScenarioCodes, _data, _battery);

    private long _savedEdits;
    internal VisitIndex? Persisted { get; private set; }
    internal long Edits { get; private set; }
    internal bool IsDirty => Edits != _savedEdits;
    internal string? SaveError { get; set; }

    internal void MarkEdited()
    {
        Edits++;
        ReportSavedAt = null;
    }

    // Edits can continue while the snapshot is written on a background thread.
    internal void MarkStored(VisitIndex index, long edits)
    {
        Persisted = index;
        _savedEdits = edits;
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
    internal DateTimeOffset? ReportSavedAt { get; set; }
    internal TelemetryRecording? Recording
    {
        get => _recording?.Value;
        set => _recording = value == null ? null : new(_acquisition, value);
    }
    internal VehicleDataSnapshot? Data
    {
        get => _data?.Value;
        set => _data = value == null ? null : new(_acquisition, value);
    }
    internal VisitBattery? Battery
    {
        get => _battery?.Value;
        set => _battery = value == null ? null : new(_acquisition, value);
    }
    internal IReadOnlyList<string>? ScenarioCodes { get; set; }
    internal VisitFaultReading? Faults => _faults?.Value;
    internal string LastAttempt { get; private set; } = "";
    internal bool FaultsMatchRecording => _recording == null || _faults == null || _recording.Acquisition == _faults.Acquisition;
    internal bool DataMatchRecording => _recording == null || _data == null || _recording.Acquisition == _data.Acquisition;
    internal bool FaultsMatchData => _data == null || _faults == null || _data.Acquisition == _faults.Acquisition;

    private string EarlierEvidence()
    {
        var earlier = new List<string>();
        if (_faults != null && _faults.Acquisition != _acquisition) earlier.Add("Fehlerspeicher");
        if (_recording != null && _recording.Acquisition != _acquisition) earlier.Add("Messung");
        if (_data != null && _data.Acquisition != _acquisition) earlier.Add("Fahrzeugdaten");
        if (_battery != null && _battery.Acquisition != _acquisition) earlier.Add("Starttest");
        return earlier.Count == 0 ? "" : " · früher erfasst: " + string.Join(", ", earlier);
    }

    internal VisitContext Context => new(Id, ProfileId, Started, VisitSnapshot.OriginText(Origin) + EarlierEvidence(), Faults, LastAttempt);

    public override string ToString() => $"{Started:dd.MM. HH:mm:ss} · {Id.ToString("N")[..8]} · {VisitSnapshot.OriginText(Origin)}";

    internal void RecordFaults(ElmFaultResult? attempt)
    {
        var reading = attempt is null ? null : VisitFaultReading.From(attempt, Origin == VisitOrigin.Example);
        if (reading is null || (!reading.Complete && Faults is { Complete: true }))
        {
            string reason = attempt is null ? "abgebrochen" : $"{attempt.Stage} · {attempt.State} · unvollständig";
            LastAttempt = $"Letzter Leseversuch {reason}. " + (Faults is null
                ? "Kein auswertbarer Befund." : "Der angezeigte Befund stammt aus der früheren Lesung.");
            return;
        }
        _faults = new(_acquisition, reading);
        LastAttempt = "";
    }
}

internal sealed class VisitWorkspace
{
    private readonly List<VisitSession> _sessions = [new(profile: null)];
    private readonly Dictionary<string, VisitSession> _last = [];
    public VisitSession Current => _sessions[0];
    public IEnumerable<VisitSession> Unsaved => _sessions.Where(s => s.IsDirty || s.SaveError != null);
    public VisitSession[] Choices => _sessions.Where(s => s.ProfileId == Current.ProfileId).ToArray();

    public VisitSession Resume(StoredVisit saved)
    {
        int index = _sessions.FindIndex(s => s.Id == saved.Index.Id);
        if (index < 0)
        {
            _sessions.Add(new VisitSession(saved));
            return _sessions[^1];
        }
        var existing = _sessions[index];
        if (!existing.IsDirty && existing.Persisted?.Revision < saved.Index.Revision)
            _sessions[index] = new VisitSession(saved);
        return _sessions[index];
    }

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
