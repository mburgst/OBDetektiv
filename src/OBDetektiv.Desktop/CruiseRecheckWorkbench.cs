using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private DossierInput? _recheckBaseline;
    private CruiseRecheckReview? _cruiseRecheck;
    private string _recheckBeforeConditions="",_recheckAfterConditions="",_recheckMessage="";

    public bool DossierRecheckAvailable=>_recheckBaseline is not null;
    public string DossierRecheckBeforeConditions
    {
        get=>_recheckBeforeConditions;
        set
        {
            if(_recheckBeforeConditions==value)return;
            _recheckBeforeConditions=value;
            Notify();
            InvalidateDossierRecheck();
        }
    }
    public string DossierRecheckAfterConditions
    {
        get=>_recheckAfterConditions;
        set
        {
            if(_recheckAfterConditions==value)return;
            _recheckAfterConditions=value;
            Notify();
            InvalidateDossierRecheck();
        }
    }
    public string DossierRecheckSummary=>_cruiseRecheck is {} review?CruiseRecheckPlan.Summary(review):_recheckMessage;
    public ICommand DossierRefreshRecheckCommand{get;private set;}=null!;

    private void InitializeDossierRecheck()
    {
        DossierRefreshRecheckCommand=new ActionCommand(_=>
        {
            if(_recheckBaseline is not {} before||_dossier is not {} after)return;
            InvalidateDossierRecheck();
            try
            {
                _cruiseRecheck=CruiseRecheckPlan.Review(before,after,DossierRecheckBeforeConditions,DossierRecheckAfterConditions);
            }
            catch(Exception ex){_recheckMessage="GRA-Nachprüfplan konnte nicht aktualisiert werden: "+ex.Message;}
            Notify(nameof(DossierRecheckSummary));
        });
    }

    private void InvalidateDossierRecheck()
    {
        _cruiseRecheck=null;
        _recheckMessage="Standbedingungen geändert. Nachprüfplan aktualisieren.";
        Notify(nameof(DossierRecheckSummary));
    }

    public void ClearDossierComparison()
    {
        DossierDiff="Kein Vergleich ausgewählt.";
        _recheckBaseline=null;
        _cruiseRecheck=null;
        _recheckMessage="";
        _recheckBeforeConditions=_recheckAfterConditions="";
        foreach(var name in new[]{nameof(DossierRecheckAvailable),nameof(DossierRecheckBeforeConditions),nameof(DossierRecheckAfterConditions),nameof(DossierRecheckSummary)})Notify(name);
    }
}
