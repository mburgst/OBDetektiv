using System.Diagnostics;
using System.Text.Json;
using OBDetektiv.Core;
namespace OBDetektiv.J2534;

// A narrow transport contract: only the existing PID-00 route operation. No arbitrary payloads.
public interface IOfflineRouteTransport { RouteEvidence ReadRoute(); }
public sealed class ScriptedRouteTransport(RouteEvidence captured) : IOfflineRouteTransport
{
    public RouteEvidence ReadRoute() => RouteTimelineReview.Replay(captured);
}
public enum RouteEventKind { WriteAccepted, EmptyRead, IgnoredEnvelope, Unrelated, Pending, FinalReply, Deadline }
public sealed record RouteEvent(long ElapsedMs, RouteEventKind Kind, int? DriverStatus = null);
public sealed record RouteTimeline(string Schema, IReadOnlyList<RouteEvent> Events, long OmittedEvents, long ElapsedMs);

// In-memory only; no extra calls to the driver, no message contents or device identifiers.
internal sealed class RouteRecorder
{
    private readonly Func<long> _elapsed;
    internal RouteRecorder(Func<long>? elapsed = null)
    {
        var clock = Stopwatch.StartNew();
        _elapsed = elapsed ?? (() => clock.ElapsedMilliseconds);
    }
    private readonly List<RouteEvent> _events = [];
    private long _omitted;
    internal void Record(RouteEventKind kind, int? status = null)
    {
        if (_events.Count < 128) _events.Add(new(_elapsed(), kind, status));
        else _omitted++;
    }
    internal RouteTimeline Finish() => new("autodiag.route-timeline.v1", _events.ToArray(), _omitted, _elapsed());
}

public sealed record RouteTraceReview(string Source, string Outcome, long? ElapsedMs, int RecordedEvents, long OmittedEvents,
    IReadOnlyDictionary<string,int> RecordedCounts, IReadOnlyList<RouteEvent> Events, IReadOnlyList<string> SupportedPids, string Limitation);
public static class RouteTimelineReview
{
    private const int MaxFile = 128 * 1024;
    public static RouteEvidence Load(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxFile) throw new InvalidDataException("Route-Datei zu groß.");
        // Bounded even if the source grows after the initial length check.
        var buffer = new byte[MaxFile + 1];
        var count = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (count > MaxFile) throw new InvalidDataException("Route-Datei zu groß.");
        var evidence = JsonSerializer.Deserialize<RouteEvidence>(buffer.AsSpan(0,count), ReportJson.Options)
            ?? throw new InvalidDataException("Leere Route-Datei.");
        return Replay(evidence);
    }
    public static void SaveNew(RouteEvidence evidence, string path)
    {
        _ = Replay(evidence);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, ReportJson.Options);
        if (bytes.Length > MaxFile) throw new InvalidDataException("Route-Datei zu groß.");
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
    }
    public static RouteEvidence Replay(RouteEvidence evidence)
    {
        if (evidence.Schema != "autodiag.route.v1" || evidence.Source is not ("obd-route-experimental" or "offline-unverified"))
            throw new InvalidDataException("Unbekannte Route oder Quelle.");
        byte[]? payload = null;
        if (evidence.ResponseHex is not null)
        {
            if (evidence.ResponseHex.Length is < 2 or > 8190 || evidence.ResponseHex.Length % 2 != 0 || !evidence.ResponseHex.All(Uri.IsHexDigit))
                throw new InvalidDataException("Ungültige Route-Nutzdaten.");
            payload = Convert.FromHexString(evidence.ResponseHex);
        }
        var result = RouteCheck.Interpret(payload, "offline-unverified");
        if (result.Route != evidence.Route || result.Outcome != evidence.Outcome || evidence.SupportedPids is null || !result.SupportedPids.SequenceEqual(evidence.SupportedPids))
            throw new InvalidDataException("Route-Befund passt nicht zur Antwort.");
        if (evidence.Timeline is {} timeline) Validate(timeline, result.Outcome);
        return result with { CapturedAt = evidence.CapturedAt, Timeline = evidence.Timeline };
    }
    public static RouteTraceReview Analyze(IOfflineRouteTransport transport)
    {
        // Treat every implementation of the contract as untrusted offline evidence.
        var evidence = Replay(transport.ReadRoute());
        var events = evidence.Timeline?.Events ?? [];
        return new("offline-unverified", evidence.Outcome, evidence.Timeline?.ElapsedMs, events.Count,
            evidence.Timeline?.OmittedEvents ?? 0, events.GroupBy(e => e.Kind.ToString()).ToDictionary(g => g.Key, g => g.Count()),
            events, evidence.SupportedPids, "Import ist kein Live-Nachweis. Zeiten sind lokale Host-Zeiten, keine CAN-Bus-Zeitstempel. Fehlende/gekürzte Ereignisse nicht rekonstruierbar; keine OEM-Zuordnung.");
    }
    public static void Validate(RouteTimeline timeline, string outcome)
    {
        if (outcome is not ("positive" or "negative" or "invalid" or "no-final-response") || timeline.Schema != "autodiag.route-timeline.v1" || timeline.Events is null || timeline.Events.Count is < 2 or > 128 ||
            timeline.ElapsedMs < 0 || timeline.ElapsedMs > 120_000 || timeline.OmittedEvents < 0 ||
            (timeline.OmittedEvents > 0 && timeline.Events.Count != 128))
            throw new InvalidDataException("Ungültige Timeline-Grenzen.");
        long previous = -1;
        for (int i=0; i<timeline.Events.Count; i++)
        {
            var e = timeline.Events[i];
            if (e is null || !Enum.IsDefined(e.Kind) || e.ElapsedMs < previous || e.ElapsedMs < 0 || e.ElapsedMs > timeline.ElapsedMs ||
                (e.Kind == RouteEventKind.WriteAccepted) != (i == 0) ||
                (e.Kind is RouteEventKind.FinalReply or RouteEventKind.Deadline) && i != timeline.Events.Count-1 ||
                (e.Kind == RouteEventKind.EmptyRead ? e.DriverStatus is not (0 or 9 or 16) : e.DriverStatus is not null))
                throw new InvalidDataException("Ungültiges Timeline-Ereignis.");
            previous = e.ElapsedMs;
        }
        var terminal = timeline.Events[^1].Kind;
        if (timeline.OmittedEvents == 0 && terminal != (outcome == "no-final-response" ? RouteEventKind.Deadline : RouteEventKind.FinalReply))
            throw new InvalidDataException("Timeline-Abschluss passt nicht zum Befund.");
        if (timeline.OmittedEvents > 0 && terminal is (RouteEventKind.Deadline or RouteEventKind.FinalReply))
            throw new InvalidDataException("Ereignisse nach Abschluss.");
    }
}
