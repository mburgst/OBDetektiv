using System.Text.Json;
using System.Text.Json.Serialization;
namespace OBDetektiv.Core;

public sealed record SavedMeasurementWorkspace([property:JsonRequired] string Schema,[property:JsonRequired] TelemetryRecording Recording,
    [property:JsonRequired] IReadOnlyList<string> Metrics,[property:JsonRequired] int Zoom,[property:JsonRequired] double Pan,
    [property:JsonRequired] double CursorA,[property:JsonRequired] double CursorB,double? ManualReference,IReadOnlyList<MeasurementMarker>? Markers);
public static class MeasurementWorkspaces
{
    public static MeasurementReview Review(SavedMeasurementWorkspace w)
    {
        if(w is null||w.Schema!="autodiag.measurement-workspace.v1"||w.Recording is null)throw new InvalidDataException("Ungültiger Workspace.");
        MeasurementWorkbench.ValidateRecording(w.Recording);
        var (first,last)=MeasurementWorkbench.Window(w.Recording.Frames.Count,w.Zoom,w.Pan);
        return MeasurementWorkbench.Review(w.Recording,new(first,last,MeasurementWorkbench.CursorIndex(first,last,w.CursorA),MeasurementWorkbench.CursorIndex(first,last,w.CursorB),w.Metrics,w.ManualReference,w.Markers));
    }
    public static SavedMeasurementWorkspace Load(string path)
    {
        using var stream=File.OpenRead(path);if(stream.Length>16*1024*1024)throw new InvalidDataException("Workspace zu groß.");
        using var doc=JsonDocument.Parse(stream);ExternalMeasurements.CheckJson(doc.RootElement);
        var w=doc.RootElement.Deserialize<SavedMeasurementWorkspace>(new JsonSerializerOptions(ReportJson.Options){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,PropertyNameCaseInsensitive=false})??throw new InvalidDataException("Workspace fehlt.");_=Review(w);return w;
    }
    public static void SaveNew(SavedMeasurementWorkspace w,string path)
    {
        _=Review(w);var bytes=JsonSerializer.SerializeToUtf8Bytes(w,ReportJson.Options);if(bytes.Length>16*1024*1024)throw new InvalidDataException("Workspace zu groß.");
        using var s=new FileStream(path,FileMode.CreateNew,FileAccess.Write);s.Write(bytes);
    }
}
