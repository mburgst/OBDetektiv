using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private sealed record PendingSignalEdit(DossierInput Base,DossierSignalEdit Edit);
    private PendingSignalEdit? _pendingSignalEdit;
    private string _dossierSignalDraft="",_dossierDraftGearbox="unknown";
    private string _dossierSignalEditText="Änderungen zuerst prüfen.";

    public bool DossierSignalEditorAvailable=>_dossier is {Topic:"cruise",Source:"manual-unverified"};
    public string DossierSignalDraft
    {
        get=>_dossierSignalDraft;
        set
        {
            string draft=value??"";
            if(_dossierSignalDraft==draft)return;
            _dossierSignalDraft=draft;
            Notify();
            CancelSignalPreview();
        }
    }
    public string DossierDraftGearbox
    {
        get=>_dossierDraftGearbox;
        set
        {
            if(!AgentGearboxes.Contains(value)||_dossierDraftGearbox==value)return;
            _dossierDraftGearbox=value;
            Notify();
            CancelSignalPreview();
        }
    }
    public string DossierSignalEditText
    {
        get=>_dossierSignalEditText;
        private set{_dossierSignalEditText=value;Notify();}
    }
    public bool DossierCanApplySignalEdit=>_pendingSignalEdit is {} pending&&ReferenceEquals(pending.Base,_dossier);
    public ICommand DossierPreviewSignalEditCommand{get;private set;}=null!;
    public ICommand DossierApplySignalEditCommand{get;private set;}=null!;

    private void InitializeDossierSignalEditor()
    {
        DossierPreviewSignalEditCommand=new ActionCommand(_=>
        {
            if(!DossierSignalEditorAvailable)return;
            CancelSignalPreview();
            try
            {
                var current=ExportDossier();
                var edit=DossierSignalEdits.Preview(current,DossierSignalDraft,DossierDraftGearbox);
                if(edit.Review.HasChanges)_pendingSignalEdit=new(current,edit);
                DossierSignalEditText=DossierSignalEdits.Summary(edit.Review);
                Notify(nameof(DossierCanApplySignalEdit));
            }
            catch(Exception ex){DossierSignalEditText="Entwurf nicht übernehmbar. "+ex.Message;}
        });
        DossierApplySignalEditCommand=new ActionCommand(_=>
        {
            if(!DossierCanApplySignalEdit||_pendingSignalEdit is not {} pending)return;
            try
            {
                ImportDossier(pending.Edit.Updated);
                DossierSignalEditText="In die Akte übernommen.\n"+DossierSignalEdits.Summary(pending.Edit.Review);
            }
            catch(Exception ex){DossierSignalEditText="Keine Änderung an der Akte. "+ex.Message;}
        });
    }

    internal void ResetDossierSignalEditor(DossierInput current)
    {
        _dossierSignalDraft=current.Topic=="cruise"?current.Signals??"":"";
        _dossierDraftGearbox=current.Topic=="cruise"?current.Context:"unknown";
        Notify(nameof(DossierSignalEditorAvailable));
        Notify(nameof(DossierSignalDraft));
        Notify(nameof(DossierDraftGearbox));
        CancelSignalPreview();
    }

    private void CancelSignalPreview()
    {
        _pendingSignalEdit=null;
        DossierSignalEditText="Änderungen zuerst prüfen.";
        Notify(nameof(DossierCanApplySignalEdit));
    }
}
