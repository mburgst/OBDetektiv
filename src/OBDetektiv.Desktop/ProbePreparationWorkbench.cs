using OBDetektiv.J2534;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private sealed record ProbePreparation(ProbeDriverBinding Binding,string WorkerPath);
    private ProbePreparation? _probePreparation;

    public bool CanConfirmProbe=>HardwareIdle&&!SupplyStopped&&!ElmMode&&_probePreparation is not null;
    public bool CanStartProbe=>CanConfirmProbe&&ConfirmHardware;
    public string ProbePreparationStatus=>SupplyStopped?"Stopp in der aktuellen Messreihe. Keine weitere Adapterprobe.":_probePreparation is null
        ?"Für die Adapterprobe zuerst die ausgewählte registrierte DLL statisch prüfen."
        :"Treiber und SHA-256 sind für diese Auswahl vorgemerkt. Die Adapterprobe braucht deine Bestätigung.";

    private void ApplyProbePreparation(Driver selected,string workerPath,DriverInspectionResult inspection)
    {
        if(SelectedDriver!=selected||WorkerPath!=workerPath)
            throw new InvalidOperationException("Treiber oder Worker geändert.");
        _probePreparation=new(ProbeDriverBinding.FromInspection(selected,inspection),workerPath);
        NotifyProbePreparation();
    }

    private void ClearProbePreparation()
    {
        _probePreparation=null;
        RecordNextProbe=false;
        ConfirmHardware=false;
        NotifyProbePreparation();
    }

    private void NotifyProbePreparation()
    {
        NotifyStand();
        Notify(nameof(CanConfirmProbe));
        Notify(nameof(CanStartProbe));
        Notify(nameof(ProbePreparationStatus));
        Notify(nameof(HardwareChecklist));
    }
}
