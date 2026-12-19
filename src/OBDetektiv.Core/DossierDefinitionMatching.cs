using System.Security.Cryptography;
using System.Text;

namespace OBDetektiv.Core;

public sealed record MatchedDefinition(string Id,string Label,string Unit,string Provenance,string Validation);
public sealed record DossierDefinitionMatch(string Address,string Module,string ReferenceState,string State,
    ReferenceIdentity? ReportedIdentity,int CatalogProfilesForModule,IReadOnlyList<MatchedDefinition> Candidates,string NextCheck);
public sealed record DossierDefinitionReview(string Schema,string Source,string Topic,string EvidenceRevision,string CatalogSha256,
    string ReferenceEntryId,DateTimeOffset ReferenceTime,string? ReferenceContext,int SyntheticProfilesExcluded,
    IReadOnlyList<DossierDefinitionMatch> Modules,string Limitation);

// Match the exact reported identity. This does not interpret, decode or authorize signal acquisition.
public static class DossierDefinitionMatching
{
    public static DossierDefinitionReview Review(DossierInput input,DefinitionCatalog catalog)=>Review(DiagnosticDossier.Review(input),catalog);

    public static DossierDefinitionReview Review(DossierReview dossier,DefinitionCatalog catalog)
    {
        var reference=dossier.ReferenceEvidence??throw new InvalidDataException("Zuerst eine historische Modulreferenz in der Akte zuordnen.");
        var profiles=MeasurementDefinitions.Profiles(catalog).Profiles;
        var manualProfiles=profiles.Where(x=>x.Source=="manual-unverified").ToArray();
        var byIdentity=manualProfiles.ToDictionary(x=>x.Ecu);
        var perModule=manualProfiles.GroupBy(x=>x.Ecu.Module,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
        var signals=catalog.Signals.ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var rows=new List<DossierDefinitionMatch>();

        foreach(var module in reference.Plan.Items.Where(x=>x.InFocus))
        {
            int count=perModule.GetValueOrDefault(module.Address);
            var identity=module.Identity;
            string state,next;
            IReadOnlyList<MatchedDefinition> candidates=[];
            if(module.State=="contradiction")
                (state,next)=("reference-contradiction",module.NextCheck);
            else if(identity is null)
                (state,next)=("identity-not-observed",module.NextCheck);
            else if(identity is not {State:"reported-complete",PartNumber:not null,SoftwareVersion:not null,Protocol:not null})
                (state,next)=("identity-incomplete",module.NextCheck);
            else
            {
                var fingerprint=new EcuFingerprint(module.Address,identity.PartNumber,identity.SoftwareVersion,identity.Protocol);
                if(byIdentity.TryGetValue(fingerprint,out var match))
                {
                    candidates=match.SignalIds.Select(id=>signals[id])
                        .Select(d=>new MatchedDefinition(d.Id,d.Label,d.Unit,d.Provenance,d.Validation)).ToArray();
                    (state,next)=("exact-unverified-match", "Herkunft und Bedeutung der einzelnen Definitionen gegen unabhängige Evidenz prüfen.");
                }
                else if(count>0)
                    (state,next)=("fingerprint-mismatch", "Teilenummer, Softwareversion und Protokoll gegen den Katalog abgleichen. Nur eine exakt passende Definition verwenden.");
                else
                    (state,next)=("module-profile-missing", "Für das gemeldete Steuergerät einen passenden unabhängigen Definitionsstand beschaffen.");
            }
            rows.Add(new(module.Address,module.Module,module.State,state,identity,count,candidates,next));
        }

        string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ReportJson.Serialize(catalog))));
        return new("autodiag.dossier-definition-match.v1","offline-unverified",dossier.Topic,dossier.EvidenceRevision,hash,
            reference.Snapshot.EntryId,reference.Plan.ReferenceTime,reference.Snapshot.Capture.CaptureContext,profiles.Count-manualProfiles.Length,rows.AsReadOnly(),
            "Der Abgleich verwendet historisch gemeldete Identitäten. Treffer sind unbestätigte Definitionskandidaten. Eignung für GRA-Signale, Live-Route und Freigabe erfordern separate Evidenz.");
    }

    public static string Summary(DossierDefinitionReview report)
    {
        var lines=new List<string>
        {
            "Lokaler Definitionsabgleich · "+report.Source,
            $"Historische Referenz {report.ReferenceTime:O} · Kontext {report.ReferenceContext??"unbekannt"}",
            $"Katalog SHA-256 {report.CatalogSha256} · {report.SyntheticProfilesExcluded} synthetische Profile ausgeschlossen"
        };
        foreach(var module in report.Modules)
        {
            string status=module.State switch
            {
                "reference-contradiction"=>"Widersprüchliche Referenz",
                "identity-not-observed"=>"Keine Identität dokumentiert",
                "identity-incomplete"=>"Unvollständige Identität",
                "exact-unverified-match"=>"Exaktes, unbestätigtes Profil",
                "fingerprint-mismatch"=>"Abweichender Fingerabdruck",
                _=>"Kein Profil für dieses Modul"
            };
            lines.Add($"\n{module.Address} · {module.Module} · {status} ({module.ReferenceState})");
            if(module.ReportedIdentity is {} identity)
                lines.Add($"Gemeldet: {identity.PartNumber??"–"} / {identity.SoftwareVersion??"–"} / {identity.Protocol??"–"}");
            foreach(var candidate in module.Candidates)
                lines.Add($"{candidate.Id} · {candidate.Label} [{candidate.Unit}] · {candidate.Validation} · {candidate.Provenance}");
            lines.Add(module.NextCheck);
        }
        lines.Add("\n"+report.Limitation);
        return string.Join("\n",lines);
    }
}
