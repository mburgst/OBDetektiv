using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Human-transcribed observations only. Logical module addresses are never transport addresses.
public record ReferenceModule(string Address, string Reachability, string Installation,
    string? PartNumber = null, string? SoftwareVersion = null, string? Protocol = null);
public record ReferenceScanCapture(string Schema, string Source, string Tool, string ToolVersion,
    string VehicleAlias, DateTimeOffset CapturedAt, IReadOnlyList<ReferenceModule> Modules,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? CaptureContext = null);
public record ReferenceField(string Field, string? Reference, string? Candidate, string State);
public record ReferenceComparisonRow(string Address, string Name, string ReachabilityState,
    IReadOnlyList<ReferenceField> Fields, string NextCheck);
public record ReferenceComparison(string Schema, string Source, string ReferenceTool, string CandidateTool, string ReferenceToolVersion, string CandidateToolVersion,
    DateTimeOffset ReferenceTime, DateTimeOffset CandidateTime, IReadOnlyList<ReferenceComparisonRow> Modules,
    string Limitation);

public static class ReferenceScans
{
    public const int MaxBytes = 128 * 1024;
    private static readonly JsonSerializerOptions Strict = new(ReportJson.Options) {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, PropertyNameCaseInsensitive = false,
        MaxDepth = 12
    };
    private static bool TextOk(string? value, int max) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= max && !value.Any(char.IsControl) && value == value.Trim();
    public static string? NormalizeContext(string? value)
    {
        value=value?.Trim();
        if(string.IsNullOrEmpty(value)||value=="-"||value.Equals("unbekannt",StringComparison.OrdinalIgnoreCase)||
           value.Equals("unknown",StringComparison.OrdinalIgnoreCase))return null;
        if(!TextOk(value,120))throw new InvalidDataException("Ungültiger Erfassungskontext.");
        return value;
    }
    public static void Validate(ReferenceScanCapture c)
    {
        if (c is null || c.Schema != "autodiag.reference-scan.v1" || c.Source is not ("simulation" or "manual-unverified") ||
            c.Tool is not ("carport" or "autodiag" or "other") || !TextOk(c.ToolVersion,64) || !TextOk(c.VehicleAlias,64) ||
            c.CapturedAt == default || c.CapturedAt > DateTimeOffset.UtcNow.AddMinutes(5) || c.Modules is null || c.Modules.Count > 10)
            throw new InvalidDataException("Ungültiger Referenzscan-Kopf.");
        if(c.CaptureContext!=NormalizeContext(c.CaptureContext))throw new InvalidDataException("Erfassungskontext muss dokumentiert oder null sein.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in c.Modules)
        {
            if (m is null || !VehicleCatalog.Q5.Any(x=>x.Address==m.Address) || !seen.Add(m.Address) ||
                m.Reachability is not ("responded" or "negative" or "no-response" or "not-tested") ||
                m.Installation is not ("reported-present" or "reported-absent" or "unknown") ||
                (m.PartNumber is not null && !TextOk(m.PartNumber,80)) || (m.SoftwareVersion is not null && !TextOk(m.SoftwareVersion,80)) ||
                m.Protocol is not (null or "uds" or "kwp2000" or "unknown") ||
                (m.Reachability != "responded" && (m.PartNumber is not null || m.SoftwareVersion is not null || m.Protocol is not null)))
                throw new InvalidDataException("Ungültige, doppelte oder inkonsistente Modulbeobachtung.");
        }
    }
    internal static JsonDocument ReadDocument(string text)
    {
        if (text is null || Encoding.UTF8.GetByteCount(text)>MaxBytes) throw new InvalidDataException("Referenzscan fehlt oder ist zu groß.");
        var doc=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=12});
        try {
            void Check(JsonElement e) {
                if(e.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var p in e.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("Doppeltes Referenzscan-Feld.");Check(p.Value);}}
                else if(e.ValueKind==JsonValueKind.Array)foreach(var x in e.EnumerateArray())Check(x);
            }
            Check(doc.RootElement);
            return doc;
        }catch{doc.Dispose();throw;}
    }
    public static ReferenceScanCapture Parse(string text)
    {
        try {
            using var doc=ReadDocument(text);
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("capturedAt",out var time)||time.ValueKind!=JsonValueKind.String)throw new InvalidDataException("Erfassungszeit fehlt.");
            var t=time.GetString();if(t is null||!(t.EndsWith('Z')||(t.Length>=6&&(t[^6] is '+' or '-')&&t[^3]==':')))throw new InvalidDataException("Explizite Zeitzone erforderlich.");
            var c=root.Deserialize<ReferenceScanCapture>(Strict)??throw new InvalidDataException("Leerer Referenzscan.");Validate(c);return c;
        }catch(JsonException ex){throw new InvalidDataException("Ungültiges Referenzscan-JSON.",ex);}
    }
    public static ReferenceScanCapture Load(string path)=>Parse(ReadText(path));
    internal static string ReadText(string path)
    {
        using var s=File.OpenRead(path);if(s.Length>MaxBytes)throw new InvalidDataException("Referenzscan zu groß.");
        var b=new byte[checked((int)s.Length)+1];int n=s.ReadAtLeast(b,b.Length,false);
        if(n!=b.Length-1)throw new InvalidDataException("Dateigröße während des Lesens verändert.");
        try{return new UTF8Encoding(false,true).GetString(b,0,n).TrimStart('\uFEFF');}
        catch(DecoderFallbackException ex){throw new InvalidDataException("Ungültiges UTF-8.",ex);}
    }
    public static ReferenceScanCapture Template(string tool)=>new("autodiag.reference-scan.v1","manual-unverified",tool,"unbekannt","lokaler-q5",default,[]);
    public static bool HasObservations(ReferenceScanCapture capture)=>capture.Modules.Any(m=>m.Reachability!="not-tested"||m.Installation!="unknown");
    public static ReferenceScanCapture Demo(bool candidate)=>new("autodiag.reference-scan.v1","simulation",candidate?"autodiag":"carport","DEMO","synthetischer-q5",
        new DateTimeOffset(2026,1,1,12,candidate?5:0,0,TimeSpan.Zero),candidate?
        [new("01","responded","unknown","DEMO-A","0001","uds"),new("16","no-response","unknown"),new("03","negative","unknown")]:
        [new("01","responded","reported-present","DEMO-A","0001","uds"),new("16","responded","reported-present","DEMO-B","0002","kwp2000"),new("03","responded","unknown"),new("19","responded","reported-present")]);
    private static ReferenceField Field(string name,string? a,string? b) => new(name,a,b,
        a is null||b is null||a=="unknown"||b=="unknown"?"incomplete":string.Equals(a,b,StringComparison.Ordinal)?"match":"different");
    public static ReferenceComparison Compare(ReferenceScanCapture a,ReferenceScanCapture b)
    {
        Validate(a);Validate(b);
        if(a.Source!=b.Source||a.VehicleAlias!=b.VehicleAlias||a.Tool==b.Tool||a.CapturedAt==b.CapturedAt)
            throw new InvalidDataException("Vergleich erfordert gleiche lokale Fahrzeugkennung, gleiche Quellenklasse, unterschiedliche Werkzeuge und getrennte Erfassungszeiten.");
        var aa=a.Modules.ToDictionary(x=>x.Address,StringComparer.Ordinal);var bb=b.Modules.ToDictionary(x=>x.Address,StringComparer.Ordinal);
        var rows=new List<ReferenceComparisonRow>();
        foreach(var m in VehicleCatalog.Q5){
            aa.TryGetValue(m.Address,out var x);bb.TryGetValue(m.Address,out var y);
            var left=x?.Reachability??"not-tested";var right=y?.Reachability??"not-tested";
            string state=left=="not-tested"||right=="not-tested"?"incomplete":left==right?"same-observation":left=="responded"&&right=="no-response"?"candidate-no-response":left=="responded"&&right=="negative"?"candidate-negative":"different-observation";
            var fields=new[]{Field("reachability",left=="not-tested"?null:left,right=="not-tested"?null:right),Field("installation",x?.Installation,y?.Installation),Field("partNumber",x?.PartNumber,y?.PartNumber),Field("softwareVersion",x?.SoftwareVersion,y?.SoftwareVersion),Field("protocol",x?.Protocol,y?.Protocol)};
            bool contradiction=(x?.Installation=="reported-absent"&&x.Reachability=="responded")||(y?.Installation=="reported-absent"&&y.Reachability=="responded");
            string next=contradiction?"Verbauangabe widerspricht dokumentierter Antwort; Originalbeobachtung prüfen.":state=="candidate-no-response"?"Diagnoseweg, Treiber und Transport prüfen; kein Nachweis eines ECU-Defekts.":state=="candidate-negative"?"Unterstützung des verwendeten Diagnosedienstes prüfen.":fields.Skip(1).Any(f=>f.State=="different")?"Zuordnung und Originalangaben beider Werkzeuge prüfen.":state=="incomplete"?"Fehlende Beobachtung ergänzen; keine Aussage über Verbau oder Erreichbarkeit.":state=="different-observation"?"Betriebsbedingungen, Diagnoseumfang und Transport vergleichen.":"Übereinstimmende Beobachtung, keine unabhängige Identitäts- oder Funktionsbestätigung.";
            rows.Add(new(m.Address,m.Name,state,fields,next));
        }
        return new("autodiag.reference-comparison.v1",a.Source=="simulation"?"simulation":"offline-unverified",a.Tool,b.Tool,a.ToolVersion,b.ToolVersion,a.CapturedAt,b.CapturedAt,rows,
            "Manuell zugeordnete, zeitlich getrennte Beobachtungen. Fahrzeugkennung und Betriebsbedingungen nicht verifiziert. Kein nativer Scan, keine CAN-Routen, keine Hardwarefreigabe. Fehlende Beobachtung ist kein negatives Ergebnis.");
    }
}
