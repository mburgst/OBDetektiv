using OBDetektiv.Core;
using OBDetektiv.J2534;
using Avalonia.Media;
using System.Globalization;
using System.Text.Json;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private int _connectionIndex = 1; // GD101 answers as ELM327; J2534 stays selectable.
    private ElmPort? _elmPort;
    private ElmReading? _elmResult;
    private ElmScenario _elmExample = ElmLab.Scenarios[0];
    private bool _elmConsent;
    private bool _elmFaultMode, _elmFaultConsent, _elmFaultStopped;
    private const string ElmStart = "Noch kein Anschluss gewählt. Mit „Anschlüsse suchen“ beginnen.";
    private string _elmStatus = ElmStart;

    public int ConnectionIndex
    {
        get => _connectionIndex;
        set
        {
            if (!HardwareIdle || value is not (0 or 1) || value == _connectionIndex) return;
            _connectionIndex = value;
            if(value==0)ElmFaultMode=false;
            ResetStartup();
            ResetSupply();
            ClearProbePreparation();
            SetProbeResponse(null);
            InvalidateHardware();
            ProbeStatus = "Verbindungsweg geändert. J2534 erneut prüfen.";
            EcuStatus = "Keine aktuelle ECU-Abfrage.";
            ResetElmSelection();
            Notify();
            Notify(nameof(ElmMode));
        }
    }

    public bool ElmMode => ConnectionIndex == 1;
    public IReadOnlyList<ElmPort> ElmPorts { get; private set; } = [];
    public ElmPort? SelectedElmPort
    {
        get => _elmPort;
        set
        {
            if (!HardwareIdle || _elmPort == value || (value != null && !ElmPorts.Contains(value))) return;
            _elmPort = value;
            // Each consent belongs to the exact selected binding, even after deselection.
            NotifyElmLive();
            ClearElmFaults();
            ElmConsent = false;
            ShowElm(null, value == null ? "Anschluss auswählen." : $"{value.Port} ausgewählt. Der Port ist noch geschlossen. Zum Lesen einmalig bestätigen.");
            Notify();
            NotifyElmControls();
        }
    }

    public bool ElmFaultMode
    {
        get=>_elmFaultMode;
        set
        {
            if(HardwareBusy || _elmFaultMode==value)return;
            ElmConsent=false;
            _elmFaultMode=value;
            Notify();
            NotifyElmControls();
            Notify(nameof(StandHint));
        }
    }
    private bool ElmSelected=>ElmMode && HardwareIdle && !SupplyStopped && !_elmFaultStopped &&
        _elmPort!=null && ElmPorts.Contains(_elmPort);
    public bool CanConfirmElm=>!ElmFaultMode && ElmSelected;
    public bool CanConfirmElmFaults=>ElmFaultMode && ElmSelected;
    public bool ElmFaultConsent
    {
        get=>_elmFaultConsent;
        set { _elmFaultConsent=value && CanConfirmElmFaults; Notify(); Notify(nameof(CanReadElmFaults)); }
    }
    public bool CanReadElmFaults=>CanConfirmElmFaults && ElmFaultConsent;
    public bool CanFindElm=>HardwareIdle && !_elmFaultStopped;
    public bool ElmNeedsReset=>_elmFaultStopped && !HasSupply && HardwareIdle;
    public bool ElmConsent
    {
        get => _elmConsent;
        set { ElmFaultConsent=false; _elmConsent = value && CanConfirmElm; Notify(); Notify(nameof(CanReadElm)); }
    }
    public bool CanReadElm => CanConfirmElm && ElmConsent;
    public IReadOnlyList<ElmScenario> ElmExamples => ElmLab.Scenarios;
    public ElmScenario ElmExample
    {
        get => _elmExample;
        set
        {
            if (value == null || !HardwareIdle || !ElmExamples.Contains(value) || value == _elmExample) return;
            _elmExample = value;
            ElmConsent = false;
            if (_elmResult?.Source == "simulation") ShowElm(null, "Szenario geändert. Simulation erneut starten.");
            Notify();
        }
    }

    public string ElmIdentity => _elmResult?.Identity ?? "—";
    internal ElmFaultResult? ElmFaultSnapshot {get;private set;}
    public bool CanSaveElmFaults=>!HardwareBusy && ElmFaultSnapshot!=null;
    public string ElmVoltage => (ElmFaultSnapshot?.SecondVoltage??_elmResult?.Voltage) is decimal v ? v.ToString("0.00#", German) + " V" : "—";
    public string ElmStatus => _elmStatus;
    public string ElmSource => ElmFaultSnapshot is {} fault
        ? fault.Trace.Adapter.Source == "simulation"
            ? $"SIMULATION · ELM327 · FEHLERSPEICHER · {fault.Stage}"
            : $"ELM327 · FEHLERSPEICHER · experimentell · {fault.Trace.Adapter.Port} · {fault.Stage}"
        : _elmResult switch
    {
        null => "KEINE MESSUNG",
        { Source: "simulation" } => "SIMULATION · synthetische Daten",
        var r => $"ADAPTERTEST · experimentell · {r.Port}" +
            ((r.VoltageUtc ?? r.IdentityUtc) is { } time ? $" · {time.UtcDateTime:dd.MM.yyyy HH:mm:ss} UTC" : "")
    };
    public IBrush ElmAccent => ElmFaultSnapshot is {Report:null}?Brushes.Orange:_elmResult switch
    {
        null => Brushes.LightSteelBlue,
        { Stop: true } => Brushes.Orange,
        _ => Brushes.Turquoise
    };

    public ICommand ElmDiscoverCommand { get; private set; } = null!;
    public ICommand ElmReadCommand { get; private set; } = null!;
    public ICommand ElmFaultCommand { get; private set; } = null!;
    public ICommand ElmSimulateCommand { get; private set; } = null!;

    private void InitializeElm()
    {
        InitializeElmEvidence();
        ElmDiscoverCommand = new ActionCommand(async _ => await RunElm(false));
        ElmReadCommand = new ActionCommand(async _ => await RunElm(true));
        ElmFaultCommand = new ActionCommand(async _=>await RunElm(true,true));
        ElmFaultsSimulateCommand = new ActionCommand(_ => ShowElmFaultExample());
        ElmSimulateCommand = new ActionCommand(_ =>
        {
            if (!ElmMode || !HardwareIdle) return;
            ElmConsent = false;
            ClearElmFaults();
            var result = ElmLab.Run(ElmExample.Id).Result;
            ShowElm(result, result.Advice);
        });
    }

    internal void RecordVisitFaults(ElmFaultResult? attempt)
    {
        ActiveVisit.RecordFaults(attempt);
        EditVisit();
        NotifyThermostat();
    }

    private void ShowElm(ElmReading? reading, string message,ElmFaultResult? fault=null)
    {
        if (fault != null) RecordVisitFaults(fault);
        ElmFaultSnapshot=fault;
        Notify(nameof(CanSaveElmFaults));
        Avalonia.Threading.Dispatcher.UIThread.Post(NotifySteps);
        _elmResult = reading;
        _elmStatus = message;
        Notify(nameof(ElmIdentity));
        Notify(nameof(ElmVoltage));
        Notify(nameof(ElmSource));
        Notify(nameof(ElmAccent));
        Notify(nameof(ElmStatus));
        ElmFileStatus="";
        Notify(nameof(CanSaveElm));
    }

    private void NotifyElmControls()
    {
        Notify(nameof(CanSaveElmFaults));
        Notify(nameof(CanSaveElm));
        Notify(nameof(CanConfirmElm));
        Notify(nameof(CanReadElm));
        Notify(nameof(CanConfirmElmFaults));
        Notify(nameof(CanReadElmFaults));
        Notify(nameof(CanFindElm));
        Notify(nameof(ElmNeedsReset));
        Notify(nameof(CanConfirmElmLive));
        Notify(nameof(CanReadElmLive));
    }

    private void ClearElmFaults()
    {
        if(_lastFaultReport?.Source!="elm-mode03-experimental")return;
        _lastFaultReport=null;
        RealFaultText="Kein aktueller gültiger Mode-03-Befund.";
    }

    private void ResetElmSelection()
    {
        ElmConsent = false;
        _elmPort = null;
        ElmPorts = [];
        Notify(nameof(SelectedElmPort));
        Notify(nameof(ElmPorts));
        NotifyElmControls();
        NotifyElmLive();
        ShowElm(null, ElmStart);
    }

    private async Task RunElm(bool read,bool faults=false)
    {
        if (!ElmMode || !CanFindElm || (read && !(faults?CanReadElmFaults:CanReadElm))) return;
        var selected = SelectedElmPort;
        if (faults) PrepareVisit(VisitOrigin.Experimental);
        ClearElmFaults();
        ResetElmSelection(); // Each live attempt consumes both the binding and consent.
        BeginHardware();
        ShowElm(null, faults?"Adapter, Versorgung und Motorroute werden geprüft …":read ? "Adapter wird geprüft …" : "Windows-Anschlüsse werden geprüft …");
        bool awaitingClose=false;
        try
        {
            var arch = ElmArchitecture(WorkerRoot);
            if (!OperatingSystem.IsWindows() || arch == null)
                throw new IOException("Windows-Worker fehlt. Bitte das vollständige Windows-Paket verwenden.");
            var path = Path.Combine(WorkerRoot, "probe-" + arch, "OBDetektiv.Cli.exe");
            await _worker.CheckAsync(path, arch, HardwareToken, requireElm: true,requireElmFaults:faults);
            if(faults)
            {
                string[] request=["_elm-faults-worker",selected!.Port,"--internal-worker",selected.Binding,
                    "--confirm-stationary-stable","--confirm-0100-03"];
                awaitingClose=true;
                var response=await RunHardwareWorker(path,request,TimeSpan.FromSeconds(ElmFaults.WorkerSeconds));
                HardwareToken.ThrowIfCancellationRequested();
                if(response.ExitCode!=0)throw new IOException(response.Error.Trim());
                var finding=ElmFaults.ParseWorker(response.Output,selected);
                awaitingClose=false;
                ShowElmFaults(selected,finding);
                return;
            }
            string[] args = read ? ["_elm-worker", selected!.Port, "--internal-worker", selected.Binding] : ["elm-ports"];
            var worker = await RunHardwareWorker(path, args, TimeSpan.FromSeconds(20));
            HardwareToken.ThrowIfCancellationRequested();
            if (worker.ExitCode != 0) throw new IOException(worker.Error.Trim());
            if (!read)
            {
                var ports = JsonSerializer.Deserialize<ElmPort[]>(worker.Output, ReportJson.Options);
                if (ports == null || ports.Any(p => p == null || !p.Valid()) ||
                    ports.DistinctBy(p => p.Port).Count() != ports.Length)
                    throw new InvalidDataException("Ungültige Windows-Portliste.");
                ElmPorts = ports;
                Notify(nameof(ElmPorts));
                ShowElm(null, ports.Length == 0 ? "Kein passender GD101 gefunden. USB-Anschluss und Windows-Treiber prüfen."
                    : "GD101 gefunden. Bitte den Anschluss auswählen.");
                return;
            }
            ElmReading result;
            try { result=ElmEvidence.ParseWorker(worker.Output,selected!); }
            catch(InvalidDataException)
            {
                // A contradictory response also cannot confirm a clean release.
                LockHardware();
                throw;
            }
            ShowSupply(_supply.Append(selected!,result));
            if(result.Stop)_standStop=result.Advice.StartsWith("Stopp",StringComparison.Ordinal) ? result.Advice : "Stopp · "+result.Advice;
            ShowElm(result, result.Advice);
            if (result.Opened && !result.Closed) LockHardware();
        }
        catch (Exception ex)
        {
            if(awaitingClose)LockHardware();
            if (faults) { _elmFaultStopped = true; RecordVisitFaults(null); }
            HandleHardwareFailure(ex);
            ShowElm(null, HardwareOperationInfo);
        }
        finally { EndHardware(); }
    }

    public ICommand ElmFaultsSimulateCommand { get; private set; } = null!;

    private void ShowElmFaultExample()
    {
        if (!HardwareIdle) return;
        var result = ElmFaultLab.Run("multi").Result;
        PrepareVisit(VisitOrigin.Example);
        RealFaultText = "SIMULATION · erfundene Antwort mit vier gespeicherten Codes, nur zum Ausprobieren der Anzeige." +
            CodeDetails(result.Report!);
        ShowElm(result.Trace.Adapter, RealFaultText, result);
    }

    private static string CodeDetails(ObdFaultReport report) =>
        string.Concat(report.Codes.Select(c => "\n" + DtcCatalog.Text(c) + " – " + DtcCatalog.Describe(c).Hint));

    internal static string FaultDetails(string message, ObdFaultReport report, ElmFaultMode[]? additional) =>
        message + CodeDetails(report) + string.Concat((additional ?? []).Select(m => "\n" + ElmFaults.Describe(m)));

    private void ShowElmFaults(ElmPort selected,ElmFaultResult result)
    {
        var adapter=result.Trace.Adapter;
        ShowSupply(_supply.Append(selected,adapter));
        if(result.SecondVoltage is {} volts)
        {
            var sample=result.Trace.Exchanges.Single(e=>e.Command=="ATRV");
            ShowSupply(_supply.AppendElmVoltage(selected,volts,sample.ReceivedUtc!.Value));
        }
        if(adapter.Opened && !adapter.Closed)LockHardware();
        if(result.Report==null)
        {
            _elmFaultStopped=true;
            string measured=result.SecondVoltage is {} second?$" {SupplyReplay.Voltage(second)} vor Mode 03.":
                adapter.Voltage is {} first?$" Erste Probe {SupplyReplay.Voltage(first)}.":"";
            _standStop=$"Stopp bei {result.Stage} · {result.Message}{measured} Keine Aussage über Fehlerfreiheit.";
            RealFaultText=_standStop;
            ShowElm(adapter,_standStop,result);
            return;
        }
        _lastFaultReport=result.Report;
        _lastFaultCaptured=result.CapturedUtc!.Value;
        FaultQuery="";
        RealFaultText=FaultDetails(result.Message, result.Report, result.Additional);
        ShowElm(adapter,RealFaultText+" Kein vollständiger Fahrzeugscan.",result);
        RememberFaults(result,false);
        if(Page==4)Page=3;
    }
}
