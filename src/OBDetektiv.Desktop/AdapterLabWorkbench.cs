using System.Windows.Input;
using OBDetektiv.J2534;
namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public IReadOnlyList<string> AdapterScenarios { get; } = VirtualAdapterLab.Scenarios.Select(s => s.Id).ToArray();
    private string _selectedAdapterScenario = "positive";
    public string SelectedAdapterScenario
    {
        get => _selectedAdapterScenario;
        set { if (value is null || !AdapterScenarios.Contains(value) || value == _selectedAdapterScenario) return;
            _selectedAdapterScenario = value; Notify(); AdapterLabText = "Auswahl geändert. Offline-Test erneut ausführen."; }
    }
    private string _adapterLabText = "Noch kein virtueller Adaptertest ausgeführt.";
    public string AdapterLabText { get => _adapterLabText; private set { _adapterLabText = value; Notify(); } }
    public ICommand AdapterLabRunCommand { get; private set; } = null!;
    public ICommand AdapterLabSuiteCommand { get; private set; } = null!;
    public IReadOnlyList<ProbeLabScenario> ProbeLabScenarios=>VirtualProbeLab.Scenarios;
    private ProbeLabScenario _selectedProbeLabScenario=VirtualProbeLab.Scenarios[0];
    private string _probeLabText="Noch keine Adapterprobe simuliert.";
    public ProbeLabScenario SelectedProbeLabScenario
    {
        get=>_selectedProbeLabScenario;
        set
        {
            if(value is null||value==_selectedProbeLabScenario||!ProbeLabScenarios.Contains(value))return;
            _selectedProbeLabScenario=value;
            Notify();
            ProbeLabText="Szenario geändert. Adapterprobe erneut simulieren.";
        }
    }
    public string ProbeLabText{get=>_probeLabText;private set{_probeLabText=value;Notify();}}
    public ICommand ProbeLabRunCommand{get;private set;}=null!;
    public ICommand ProbeLabSuiteCommand{get;private set;}=null!;
    public string HardwareChecklist
    {
        get
        {
            var id = SelectedDriver?.Id;
            var state = HardwareBusy ? "Hardwareprüfung läuft." : "Keine Hardwareprüfung läuft.";
            return "1. Installierte Treiber suchen und auswählen · " + (id ?? "offen") + "\n" +
                "2. Passender Worker · " + (File.Exists(WorkerPath) ? "Datei vorhanden" : "Datei fehlt") + "\n" +
                "3. DLL statisch prüfen · " + (_probePreparation is null ? "offen" : "Treiber und SHA-256 vorgemerkt") + "\n" +
                "4. Adapterprobe · " + (ProbeAccepted ? "Probe in dieser Sitzung akzeptiert" : "offen") + "\n" +
                "5. Einzelne PID-00-Abfrage im Stand: " + (id is not null && _routeDriverId == id ? "positive Antwort in dieser Sitzung" : "offen") + "\n" +
                "6. Standard-Messwertaufnahme: " + (id is not null && _snapshotDriverId == id ? "akzeptierter Snapshot in dieser Sitzung" : "offen") + "\n" +
                "7. OEM-GRA-Signale: verifizierte Route und Definitionen fehlen.\n" + state;
        }
    }
    private void InitializeAdapterLab()
    {
        InitializeStand();
        ProbeLabRunCommand=new ActionCommand(_=>ProbeLabText=VirtualProbeLab.Summary(VirtualProbeLab.Run(SelectedProbeLabScenario.Id)));
        ProbeLabSuiteCommand=new ActionCommand(_=>
        {
            var suite=VirtualProbeLab.Suite();
            ProbeLabText=$"SIMULATION · {suite.Count(r=>r.MatchesExpectation)} / {suite.Count} Szenarien bestanden\n"+
                string.Join("\n",suite.Select(r=>$"{(r.MatchesExpectation?"OK":"Abweichung")} · {r.Scenario} · {r.Outcome}"));
        });
        AdapterLabRunCommand = new ActionCommand(_ =>
        {
            try
            {
                var r = VirtualAdapterLab.Run(SelectedAdapterScenario);
                AdapterLabText = $"SIMULATION · {r.Scenario}\nErwartet: {r.ExpectedOutcome} · Erhalten: {r.Outcome}\n" +
                    $"{(r.MatchesExpectation ? "Erwartung erfüllt" : "Abweichung")} · {r.Writes} Schreibversuch(e), {r.Reads} Leseaufrufe, {r.ElapsedMs} virtuelle ms\n" +
                    string.Join("\n", r.Timeline.Events.Select(e => $"{e.ElapsedMs} ms · {e.Kind}")) +
                    $"\nNicht gespeicherte Ereignisse: {r.Timeline.OmittedEvents}\n{r.Error}\nKeine reale Verbindung oder Freigabe.";
            }
            catch (Exception ex) { AdapterLabText = "Virtueller Test fehlgeschlagen: " + ex.Message; }
        });
        AdapterLabSuiteCommand = new ActionCommand(_ =>
        {
            try
            {
                var suite = VirtualAdapterLab.Suite();
                AdapterLabText = $"SIMULATION · {suite.Count(r => r.MatchesExpectation)} / {suite.Count}\n" +
                    string.Join("\n", suite.Select(r => $"{(r.MatchesExpectation ? "OK" : "FAIL")} · {r.Scenario} · {r.Outcome}")) + "\nKeine Hardwarevalidierung.";
            }
            catch (Exception ex) { AdapterLabText = "Virtuelle Suite fehlgeschlagen: " + ex.Message; }
        });
    }
}
