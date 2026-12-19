using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private string _dossierDefinitionPath="";
    private string _dossierDefinitionStatus="";

    public string DossierDefinitionPath
    {
        get=>_dossierDefinitionPath;
        set
        {
            string path=value??"";
            if(_dossierDefinitionPath==path)return;
            _dossierDefinitionPath=path;
            ClearDossierDefinitionResult();
            Notify();
            Notify(nameof(DossierCanCheckDefinitions));
        }
    }
    public string DossierDefinitionStatus
    {
        get=>_dossierDefinitionStatus;
        private set{_dossierDefinitionStatus=value;Notify();}
    }
    public bool DossierCanCheckDefinitions=>DossierHasReference&&!string.IsNullOrWhiteSpace(DossierDefinitionPath);
    public ICommand DossierCheckDefinitionsCommand{get;private set;}=null!;

    private void InitializeDossierDefinitionWorkbench()
    {
        DossierCheckDefinitionsCommand=new ActionCommand(_=>
        {
            if(!DossierCanCheckDefinitions||_dossierReview is not {} dossier||_acquisition is null)return;
            ClearDossierDefinitionResult();
            try
            {
                var match=DossierDefinitionMatching.Review(dossier,MeasurementDefinitions.Load(DossierDefinitionPath));
                _acquisition=_acquisition with{DefinitionCheck=match};
                Notify(nameof(AcquisitionSummary));
                int matched=match.Modules.Count(x=>x.State=="exact-unverified-match");
                DossierDefinitionStatus=$"Für {matched} von {match.Modules.Count} relevanten Modulen liegt ein exaktes, unbestätigtes Profil vor.";
            }
            catch(Exception ex){DossierDefinitionStatus="Definitionsabgleich fehlgeschlagen: "+ex.Message;}
        });
    }

    private void ResetDossierDefinitionWorkbench()
    {
        DossierDefinitionPath="";
        DossierDefinitionStatus="";
        Notify(nameof(DossierCanCheckDefinitions));
    }

    private void ClearDossierDefinitionResult()
    {
        if(_acquisition?.DefinitionCheck is not null)
        {
            _acquisition=_acquisition with{DefinitionCheck=null};
            Notify(nameof(AcquisitionSummary));
        }
        DossierDefinitionStatus="";
    }
}
