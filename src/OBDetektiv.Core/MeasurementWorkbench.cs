namespace OBDetektiv.Core;

public record MeasurementMarker(int Frame,string Label);
public record MeasurementSelection(int First,int Last,int CursorA,int CursorB,
    IReadOnlyList<string> Metrics,double? ManualReference=null,IReadOnlyList<MeasurementMarker>? Markers=null);
public record CursorReading(int Frame,DateTimeOffset CapturedAt,double? Value,string Quality,DateTimeOffset? ReceivedUtc = null);
public record MeasurementTrack(string Id,string Label,string Unit,SeriesStatistics Statistics,
    CursorReading A,CursorReading B,double? Delta,double? ManualReference,double? ReferenceDeviationA,double? ReferenceDeviationB);
public record MeasurementReview(string Schema,string Source,int TotalFrames,int First,int Last,
    DateTimeOffset Start,DateTimeOffset End,double CursorDeltaSeconds,IReadOnlyList<MeasurementTrack> Tracks,
    IReadOnlyList<MeasurementMarker> Markers,string Limitation);

/// <summary>Offline-only, index-addressed analysis; duplicate timestamps do not merge observations.</summary>
public static class MeasurementWorkbench
{
    public const int MaxTracks=4, MaxMarkers=100;
    // Defensive visualization limit, not a physical plausibility threshold.
    public const double MaxMagnitude=1e9;
    public static void ValidateRecording(TelemetryRecording recording)
    {
        Telemetry.Validate(recording);
        if(recording.Frames.Any(f=>f.Values.Any(v=>v.Value is double n&&Math.Abs(n)>MaxMagnitude)))
            throw new InvalidDataException("Messwert außerhalb des unterstützten Darstellungsbereichs.");
    }
    public static (int First,int Last) Window(int count,int zoom,double pan)
    {
        if(count<1||count>Telemetry.MaxFrames||zoom is not (1 or 2 or 5 or 10)||!double.IsFinite(pan)||pan<0||pan>100)
            throw new InvalidDataException("Ungültiges Zeitfenster.");
        int size=Math.Min(count,Math.Max(2,(count+zoom-1)/zoom));
        int first=(int)Math.Round((count-size)*pan/100,MidpointRounding.AwayFromZero);
        return(first,first+size-1);
    }
    public static int CursorIndex(int first,int last,double position)
    {
        if(first<0||last<first||last>=Telemetry.MaxFrames||!double.IsFinite(position)||position<0||position>100)
            throw new InvalidDataException("Ungültige Cursorposition.");
        return first+(int)Math.Round((last-first)*position/100,MidpointRounding.AwayFromZero);
    }
    public static MeasurementSelection LoadSelection(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>64*1024)throw new InvalidDataException("Auswahl zu groß.");
        using var document=System.Text.Json.JsonDocument.Parse(stream);
        var root=document.RootElement;
        if(root.ValueKind!=System.Text.Json.JsonValueKind.Object)throw new InvalidDataException("Auswahl muss ein JSON-Objekt sein.");
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var property in root.EnumerateObject())
            if(!names.Add(property.Name)||property.Name is not ("first" or "last" or "cursorA" or "cursorB" or "metrics" or "manualReference" or "markers"))
                throw new InvalidDataException("Unbekanntes oder doppeltes Auswahlfeld.");
        if(!new[]{"first","last","cursorA","cursorB","metrics"}.All(names.Contains))throw new InvalidDataException("Pflichtfelder der Auswahl fehlen.");
        return System.Text.Json.JsonSerializer.Deserialize<MeasurementSelection>(root.GetRawText(),ReportJson.Options)??throw new InvalidDataException("Leere Auswahl.");
    }
    public static MeasurementReview Review(TelemetryRecording recording,MeasurementSelection selection)
    {
        ValidateRecording(recording);
        var n=recording.Frames.Count;
        if(selection.First<0||selection.Last>=n||selection.First>selection.Last||selection.CursorA<selection.First||selection.CursorA>selection.Last||selection.CursorB<selection.First||selection.CursorB>selection.Last)
            throw new InvalidDataException("Auswahl außerhalb der Aufzeichnung.");
        if(selection.Metrics is null||selection.Metrics.Count<1||selection.Metrics.Count>MaxTracks||selection.Metrics.Distinct(StringComparer.Ordinal).Count()!=selection.Metrics.Count||selection.Metrics.Any(id=>!ObdMode01.Pids.Any(p=>p.Key==id)))
            throw new InvalidDataException("Ein bis vier verschiedene bekannte Messgrößen erforderlich.");
        if(selection.ManualReference is double target&&(!double.IsFinite(target)||Math.Abs(target)>MaxMagnitude))throw new InvalidDataException("Ungültiger manueller Referenzwert.");
        var markers=selection.Markers?.ToArray()??[];
        if(markers.Length>MaxMarkers||markers.Any(m=>m is null||m.Frame<0||m.Frame>=n||string.IsNullOrWhiteSpace(m.Label)||m.Label.Length>100||m.Label.Any(char.IsControl)))
            throw new InvalidDataException("Ungültige Ereignismarkierung.");
        var window=recording.Frames.Skip(selection.First).Take(selection.Last-selection.First+1).ToArray();
        CursorReading Read(int i,string id){var frame=recording.Frames[i];var v=frame.Values.Single(v=>v.Id==id);return new(i,frame.CapturedAt,v.Value,v.Quality,v.ReceivedUtc);}
        var tracks=new List<MeasurementTrack>(selection.Metrics.Count);
        foreach(var id in selection.Metrics)
        {
            var p=ObdMode01.Pids.Single(p=>p.Key==id);
            var a=Read(selection.CursorA,id);var b=Read(selection.CursorB,id);
            var reference=id==selection.Metrics[0]?selection.ManualReference:null;
            tracks.Add(new(id,p.Label,p.Unit,TelemetryComparison.Describe(window,id),a,b,b.Value-a.Value,reference,a.Value-reference,b.Value-reference));
        }
        return new("autodiag.measurement-review.v1",recording.Source,n,selection.First,selection.Last,window[0].CapturedAt,window[^1].CapturedAt,
            (recording.Frames[selection.CursorB].CapturedAt-recording.Frames[selection.CursorA].CapturedAt).TotalSeconds,tracks,
            markers.OrderBy(m=>m.Frame).ToArray(),"Offline-Auswertung; Herkunft nicht unabhängig geprüft. Zeitstempel sind Messrahmenzeiten, keine garantierte simultane Abtastung. Keine Interpolation. Referenz ist manuell, kein ECU-Sollwert oder Grenzwert. Keine Bauteildiagnose.");
    }
}
