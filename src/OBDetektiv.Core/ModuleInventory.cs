using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// External, manually assigned observations. Never a source of CAN addresses or live permissions.
public record ModuleObservation(string Address, string GatewayStatus, string Protocol, string IdentityStatus,
    string? PartReply = null, string? SoftwareReply = null, string? VersionReply = null);
public record InventoryCapture(string Schema, string Source, DateTimeOffset CapturedAt, string Provenance,
    IReadOnlyList<ModuleObservation> Modules);
public record InventoryRow(string Address, string Name, string GatewayStatus, string IdentityStatus, string Protocol,
    string? PartNumber, string? SoftwareNumber, string? SoftwareVersion, string NextCheck)
{
    public string GatewayLabel => GatewayStatus switch { "reported-present"=>"Als verbaut gemeldet", "reported-absent"=>"Als nicht verbaut gemeldet", _=>"Verbau unbekannt" };
    public string IdentityLabel => IdentityStatus switch { "response"=>"Identitätsantwort", "negative"=>"Abgelehnt", "no-response"=>"Keine Antwort", _=>"Nicht geprüft" };
}
public record InventoryReview(string Schema, string Source, DateTimeOffset CapturedAt, string Provenance,
    IReadOnlyList<InventoryRow> Modules, int ReportedPresent, int ReportedAbsent, int IdentityCandidates,
    int NotObserved, string Limitation);

public static class ModuleInventory
{
    public const int MaxBytes = 256_000;
    private static readonly JsonSerializerOptions Strict = new(ReportJson.Options) {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    public static InventoryCapture Parse(string text)
    {
        if (text is null || System.Text.Encoding.UTF8.GetByteCount(text) > MaxBytes)
            throw new InvalidDataException("Inventardatei zu groß oder fehlt.");
        try {
            using var doc=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=12});
            void Check(JsonElement e){if(e.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var p in e.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("Doppeltes Inventarfeld.");Check(p.Value);}}else if(e.ValueKind==JsonValueKind.Array)foreach(var x in e.EnumerateArray())Check(x);}
            var root=doc.RootElement;Check(root);
            if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("capturedAt",out var stamp)||stamp.ValueKind!=JsonValueKind.String)throw new InvalidDataException("Erfassungszeit fehlt.");
            var t=stamp.GetString();if(t is null||!(t.EndsWith('Z')||(t.Length>=6&&(t[^6] is '+' or '-')&&t[^3]==':')))throw new InvalidDataException("Explizite Zeitzone erforderlich.");
            var capture = root.Deserialize<InventoryCapture>(Strict) ?? throw new InvalidDataException("Leeres Inventar.");
            _ = Review(capture);return capture;
        }catch(JsonException ex){throw new InvalidDataException("Ungültiges Inventar-JSON.",ex);}
    }
    public static InventoryCapture Load(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>MaxBytes)throw new InvalidDataException("Inventardatei zu groß.");
        var bytes=new byte[checked((int)stream.Length)+1];int n=stream.ReadAtLeast(bytes,bytes.Length,false);
        if(n!=bytes.Length-1)throw new InvalidDataException("Dateigröße während des Lesens verändert.");
        try{return Parse(new UTF8Encoding(false,true).GetString(bytes,0,n).TrimStart('\uFEFF'));}
        catch(DecoderFallbackException ex){throw new InvalidDataException("Ungültiges UTF-8.",ex);}
    }
    public static InventoryCapture Empty() => new("autodiag.inventory.v1", "manual-unverified",
        DateTimeOffset.UtcNow, "Eigene manuelle Zuordnung; Quelle und ursprünglichen Erfassungszeitpunkt eintragen.", []);
    public static InventoryCapture DemoCapture() => new("autodiag.inventory.v1", "simulation",
        new DateTimeOffset(2026,1,1,12,0,0,TimeSpan.Zero), "Synthetische Testdaten, kein Fahrzeugscan.",
        [new("01","reported-present","uds","response", "62 F1 87 44 45 4D 4F", null,"62 F1 89 30 30 30 31"),
         new("16","reported-present","unknown","no-response"),
         new("02","reported-absent","unknown","not-tested")]);
    private static string? Field(string? hex, UdsReadOperation op)
    {
        if (hex is null) return null;
        if (hex.Length > 1024) throw new InvalidDataException("Identitätsantwort zu groß.");
        var bytes = DiagnosticHex.Parse(hex, 256);
        if (UdsRead.Classify(op, bytes).Kind != UdsReplyKind.Positive)
            throw new InvalidDataException("Identitätsfeld enthält keine passende positive Einzel-DID-Antwort.");
        return UdsEvidence.Identity(Convert.ToHexString(bytes)).PrintableAscii;
    }
    public static InventoryReview Review(InventoryCapture c)
    {
        if (c is null || c.Schema != "autodiag.inventory.v1" || c.Source is not ("simulation" or "manual-unverified") ||
            c.CapturedAt == default || c.CapturedAt > DateTimeOffset.UtcNow.AddMinutes(5) ||
            string.IsNullOrWhiteSpace(c.Provenance) || c.Provenance.Length > 500 || c.Provenance.Any(char.IsControl) ||
            c.Modules is null || c.Modules.Count > VehicleCatalog.Q5.Count)
            throw new InvalidDataException("Ungültiger Inventarkopf.");
        var byAddress = new Dictionary<string,ModuleObservation>(StringComparer.Ordinal);
        foreach (var m in c.Modules)
        {
            if (m is null || !VehicleCatalog.Q5.Any(x=>x.Address==m.Address) || !byAddress.TryAdd(m.Address,m) ||
                m.GatewayStatus is not ("unknown" or "reported-present" or "reported-absent") ||
                m.Protocol is not ("unknown" or "uds" or "kwp2000") ||
                m.IdentityStatus is not ("not-tested" or "no-response" or "negative" or "response"))
                throw new InvalidDataException("Unbekannte oder doppelte Moduladresse / Status.");
            bool hasFields = m.PartReply is not null || m.SoftwareReply is not null || m.VersionReply is not null;
            if (hasFields != (m.IdentityStatus=="response") || (hasFields && m.Protocol!="uds"))
                throw new InvalidDataException("UDS-Identitätsfelder und Status passen nicht zusammen.");
        }
        var rows = new List<InventoryRow>();
        foreach (var module in VehicleCatalog.Q5)
        {
            if (!byAddress.TryGetValue(module.Address,out var m))
            {
                rows.Add(new(module.Address,module.Name,"unknown","not-tested","unknown",null,null,null,"Verbaustatus und Identität noch nicht beobachtet."));
                continue;
            }
            var part = Field(m.PartReply,UdsReadOperation.PartNumber);
            var software = Field(m.SoftwareReply,UdsReadOperation.SoftwareNumber);
            var version = Field(m.VersionReply,UdsReadOperation.SoftwareVersion);
            var next = m.GatewayStatus=="reported-absent" && m.IdentityStatus=="response" ? "Widerspruch: externe Verbauliste und Identitätsantwort überprüfen." :
                m.IdentityStatus=="no-response" ? "Transport, Route und Protokoll prüfen; kein Nachweis eines fehlenden Steuergeräts." :
                m.IdentityStatus=="negative" ? "Unterstützung des Identitätsdienstes überprüfen." :
                !string.IsNullOrWhiteSpace(part) && !string.IsNullOrWhiteSpace(version) ? "Identitätskandidat: Kodierung, Zuordnung und Quelle unabhängig bestätigen." :
                m.GatewayStatus=="reported-absent" ? "Extern als nicht verbaut gemeldet; Ausstattung bestätigen." : "Teilenummer, Softwareversion und Modulzuordnung ergänzen.";
            rows.Add(new(m.Address,module.Name,m.GatewayStatus,m.IdentityStatus,m.Protocol,part,software,version,next));
        }
        return new("autodiag.inventory-review.v1",c.Source=="simulation"?"simulation":"offline-unverified",c.CapturedAt,c.Provenance,rows,
            rows.Count(x=>x.GatewayStatus=="reported-present"),rows.Count(x=>x.GatewayStatus=="reported-absent"),
            rows.Count(x=>!string.IsNullOrWhiteSpace(x.PartNumber)&&!string.IsNullOrWhiteSpace(x.SoftwareVersion)&&x.GatewayStatus!="reported-absent"),
            rows.Count(x=>x.GatewayStatus=="unknown"&&x.IdentityStatus=="not-tested"),
            "Manuelle Modulzuordnung und ASCII-Vorschau, keine verifizierte ECU-Identität, keine Gateway-Abfrage, keine Live-Freigabe. Unbekannt oder keine Antwort ist nicht gleich nicht verbaut.");
    }
}
