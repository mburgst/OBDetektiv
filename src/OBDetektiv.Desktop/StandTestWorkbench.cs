using OBDetektiv.J2534;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private readonly SupplyHistory _supply = new();
    private string _supplyFileStatus = "";
    private int _standIndex;
    private string _standResult = "";
    private string? _standStop;

    public string[] StandExamples { get; } = StandTestLab.Cases.Select(s=>s.Label).ToArray();
    public int StandIndex
    {
        get => _standIndex;
        set
        {
            if(value < 0 || value >= StandExamples.Length || value == _standIndex)return;
            _standIndex = value;
            Notify();
            ResetStandDemo();
        }
    }
    public string StandResult => _standResult;
    public bool HasStandResult => _standResult.Length > 0;
    internal SupplyReview? CurrentSupply { get; private set; }
    public string SupplySummary => CurrentSupply?.Summary ?? "";
    public bool HasSupply => CurrentSupply != null;
    private bool SupplyStopped => CurrentSupply?.FirstStop!=null;
    public string SupplyFileStatus { get=>_supplyFileStatus; internal set { _supplyFileStatus=value; Notify(); } }
    public ICommand StandDemoCommand { get; private set; } = null!;
    public ICommand ClearSupplyCommand { get; private set; } = null!;

    private void InitializeStand()
    {
        InitializeArchive();
        InitializeStandLog();
        StandDemoCommand=new ActionCommand(_=>
        {
            if (!HardwareIdle) return;
            ConfirmHardware=false;
            ConfirmStationary=false;
            ElmConsent=false;
            var run=StandTestLab.Run(StandTestLab.Cases[StandIndex].Id);
            _standResult=run.Supply.Summary + "\n" + run.Advice;
            Notify(nameof(StandResult));
            Notify(nameof(HasStandResult));
        });
        ClearSupplyCommand=new ActionCommand(_=>
        {
            if (!HardwareIdle) return;
            ResetSupply();
            ClearProbePreparation();
            SetProbeResponse(null);
            InvalidateHardware();
            ResetElmSelection();
            ProbeStatus="Neue Messreihe. Treiber erneut prüfen.";
            EcuStatus="Keine aktuelle ECU-Abfrage.";
        });
    }

    private void ResetStandDemo()
    {
        _standResult="";
        Notify(nameof(StandResult));
        Notify(nameof(HasStandResult));
    }

    private void ShowSupply(SupplyReview? review)
    {
        CurrentSupply=review;
        SupplyFileStatus="";
        Notify(nameof(SupplySummary));
        Notify(nameof(HasSupply));
        if(SupplyStopped)
        {
            ConfirmHardware=false;
            ConfirmStationary=false;
            ElmConsent=false;
        }
        NotifyProbePreparation();
        NotifyElmControls();
        SeriesChanged();
    }

    private void ResetSupply()
    {
        _elmFaultStopped=false;
        _supply.Clear();
        ShowSupply(null);
        ResetStandDemo();
        _standStop=null;
        Notify(nameof(StandHint));
    }

    private bool ProbeAccepted => !ElmMode && SelectedDriver is {} driver &&
        _probePreparation is {} prepared && prepared.WorkerPath==WorkerPath &&
        prepared.Binding == _probedBinding && prepared.Binding.DriverId==driver.Id &&
        prepared.Binding.LibraryPath==driver.LibraryPath;

    public bool CanConfirmStationary => HardwareIdle && !SupplyStopped && ProbeAccepted && _lastFaultReport == null;
    public bool CanQueryRoute => CanConfirmStationary && ConfirmStationary && _routeDriverId == null;
    internal static bool MatchesProbe(ProbeDriverBinding? binding, string? driverId) =>
        binding != null && binding.DriverId == driverId;

    public bool CanQuerySnapshot => CanConfirmStationary && ConfirmStationary &&
        MatchesProbe(_probedBinding,_routeDriverId) && _snapshotDriverId == null;
    public bool CanQueryFaults => CanConfirmStationary && ConfirmStationary &&
        MatchesProbe(_probedBinding,_routeDriverId) && MatchesProbe(_probedBinding,_snapshotDriverId);

    private string NextEcuAction => _routeDriverId == null ? "PID 00 · Verbindungstest" :
        _snapshotDriverId == null ? "Mode 01 · Momentaufnahme" : "Mode 03 · Standard-DTCs";
    public string StationaryLabel => CanConfirmStationary
        ? $"Fahrzeug steht, Motor aus, Zündung an, Versorgung stabil. Ich erlaube einmal {NextEcuAction}."
        : "Keine Abfrage zur Bestätigung bereit.";

    internal static string StopHint(string? detail, int? probe) => probe is { } stop
        ? $"Stopp bei Probe {stop}. " + (detail == null ? "" : detail + " ") +
            "Ursache klären, Messreihe sichern und vor einer neuen Prüfung bewusst zurücksetzen."
        : (detail ?? "Fehlerspeicherabfrage angehalten.") + " Ursache klären und Vorbereitung zurücksetzen.";

    public string StandHint
    {
        get
        {
            if (HardwareLocked) return "Stopp · Freigabe des Adapters ungeklärt. Adapter prüfen und Anwendung neu starten.";
            if (HardwareBusy) return "Prüfung läuft · Auf Abschluss warten. Keine automatische Wiederholung.";
            if (_elmFaultStopped) return StopHint(_standStop,null);
            if (CurrentSupply?.FirstStop is {} stop) return StopHint(_standStop,stop);
            if (_standStop != null) return _standStop;
            if (ElmMode) return ElmFaultMode
                ? "ELM327 · Gespeicherte abgasbezogene Standardcodes von 7E8. Kein Audi-Komplettscan. Es wird nichts gelöscht."
                : "ELM327 · Nur Kennung und Spannung. Eine Einzelmessung bestätigt keine stabile Versorgung.";
            if (SelectedDriver == null) return "1 · Andere Diagnoseprogramme schließen. Treiber suchen und den registrierten J2534-Treiber auswählen.";
            if (_probePreparation == null) return "2 · DLL statisch prüfen. Die Datei wird dabei nicht geladen.";
            if (!ProbeAccepted) return "3 · Adapterprobe einzeln bestätigen. Nur Version und Versorgung, kein Fahrzeugkanal.";
            if (_lastFaultReport != null) return "Standard-OBD abgeschlossen. OEM-Route und Motoridentität bleiben separat zu prüfen.";
            return $"Als Nächstes {NextEcuAction}. Nur bei stabiler Versorgung und eigener Freigabe. Keine OEM-Signale.";
        }
    }

    private void NotifyStand()
    {
        foreach (var name in new[]{nameof(CanConfirmStationary),nameof(CanQueryRoute),nameof(CanQuerySnapshot),
            nameof(CanQueryFaults),nameof(StationaryLabel),nameof(StandHint)}) Notify(name);
    }
}
