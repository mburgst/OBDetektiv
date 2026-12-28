using OBDetektiv.Core;
using OBDetektiv.J2534;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace OBDetektiv.Desktop;

public sealed record FirstIdRow(string Module,string Part,string Version,string Outcome);

public sealed partial class MainViewModel
{
    private static readonly string FirstIdIntro =
        "Diagnosewege · Vergleichsfahrzeuge, kein Befund am eigenen Q5\n" +
        string.Join("\n", Gd101Tp20.Plan().Select(t => $"{t.Address} {t.Module} · {t.Comparison} · " +
            (t.Evidence == "matching-comparison" ? "Protokoll bei gleichem Stand belegt" : "Protokoll nur bei Variante BA belegt"))) +
        "\nZieladressen und Identitätsabfrage offen. Live-Zugriff gesperrt.";
    private string _firstIdStatus = FirstIdIntro;
    private IReadOnlyList<FirstIdRow> _firstIdRows = [];
    public string FirstIdStatus { get => _firstIdStatus; private set { _firstIdStatus = value; Notify(); } }
    public IReadOnlyList<FirstIdRow> FirstIdRows { get => _firstIdRows; private set { _firstIdRows = value; Notify(); } }
    public bool HasFirstIdRows => FirstIdRows.Count > 0;

    private static FirstIdRow ToRow(Gd101IdReport report)
    {
        var fields = report.Observations;
        string outcome = report.Complete ? "Beide Felder" : report.Closed == false ? "Abschluss offen"
            : fields.Count == 1 ? "Teilbefund" : "Offen";
        return new($"{report.Address}  {report.Name}",fields.ElementAtOrDefault(0)?.Value ?? "–",
            fields.ElementAtOrDefault(1)?.Value ?? "–",outcome);
    }

    private void SetFirstId(string status, params FirstIdRow[] rows)
    {
        FirstIdStatus = status;
        FirstIdRows = rows;
        Notify(nameof(HasFirstIdRows));
    }

    public void SimulateFirstId() => SimulateFirstId(address => Gd101IdentityLab.Run(address));

    internal void SimulateFirstId(Func<string, Gd101IdReport> simulate)
    {
        var rows = new List<FirstIdRow>();
        foreach (var address in new[] { "19","03","16" })
        {
            var report = simulate(address);
            rows.Add(ToRow(report));
            if (!report.Complete)
            {
                SetFirstId("SIMULATION · Stopp bei " + address + " · " + report.Detail, rows.ToArray());
                return;
            }
        }
        SetFirstId("SIMULATION · Drei getrennte Testaufnahmen mit erfundenen UDS-Daten.\nKein Nachweis für Verbau oder Identität am Q5.",rows.ToArray());
    }

    public void OpenFirstId(string path)
    {
        try { ShowFirstId(Gd101Identity.Load(path)); }
        catch (Exception ex) { SetFirstId("Aufnahme nicht auswertbar. " + ex.Message); }
    }

    public void SimulateTp20()
    {
        var reports = Gd101Tp20.Plan().Select(t => Gd101Tp20.Review(Gd101Tp20Lab.Sample(t.Address)));
        SetFirstId("SIMULATION · Drei erfundene TP-Kanäle\n" +
            string.Join("\n",reports.Select(TpDetail)) + "\nKeine bestätigte ECU-Identität.");
    }

    internal static string TpDetail(Tp20Report r) =>
        $"{r.Address} · {r.FramesChecked} Frames · {r.Detail}" +
        (r.Closed ? "" : " Treiberabschluss offen.");

    public void SimulateCan() => SimulateCan(address => Tp20NativeLab.Run(address));

    internal void SimulateCan(Func<string, Tp20AbiResult> simulate)
    {
        try
        {
            var lines=new List<string>();
            foreach (var t in Gd101Tp20.Plan())
            {
                var test = simulate(t.Address);
                if (!test.Complete)
                {
                    SetFirstId($"SIMULATION · Stopp bei {t.Address} · {string.Join(", ",test.Errors)}");
                    return;
                }
                lines.Add($"{t.Address} · {test.Sent} gesendet, {test.Received} empfangen · Filter gewechselt und Kanal geschlossen");
            }
            SetFirstId("SIMULATION · J2534 mit lokalen Testfunktionen\n" + string.Join("\n",lines) +
                "\nKein Nachweis für Treiber, Adapter oder Fahrzeug.");
        }
        catch (Exception ex) { SetFirstId("J2534-Simulation fehlgeschlagen. " + ex.Message); }
    }

    public void OpenTp20(string path)
    {
        try
        {
            var o = Tp20Observation.Load(path);
            var source = o.Source == "simulation" ? "SIMULATION" : "Manuelle Aufnahme · ungeprüft";
            var detail = o.Dialogue is {} r ? TpDetail(r) : o.State=="destination-conflict"
                ? "Zielangabe widerspricht dem Kanalaufbau." : "Passender Kanalaufbau fehlt.";
            if (o.ObservedTarget != null)
                detail += $"\nTP-Ziel 0x{o.ObservedTarget} · Aufbauantwort 0x{o.SetupAnswer} · Anfrage {o.Service}";
            if (o.PartCandidate != null)
                detail += $"\nMögliches Kennungsmuster · {o.PartCandidate} · {o.VersionCandidate}";
            SetFirstId($"{source} · {o.VehicleAlias} · {o.CapturedAt:dd.MM.yyyy HH:mm:ss zzz}\n" +
                detail + "\n" + o.Limit);
        }
        catch (Exception ex) { SetFirstId("TP-Aufnahme nicht auswertbar. " + ex.Message); }
    }

    public void ShowFirstId(Gd101IdReport r)
    {
        var origin = r.Source == "simulation" ? "SIMULATION" : "Manuelle Aufnahme · ungeprüft";
        var volts = r.SecondVoltage ?? r.Voltage;
        var supply = volts is null ? "" : $" · {volts:0.00#} V";
        SetFirstId($"{origin} · {r.VehicleAlias} · {r.CapturedAt:dd.MM.yyyy HH:mm:ss zzz}{supply}\n{r.Detail}",ToRow(r));
    }

    public void OpenGatewayTrace(string path)
    {
        try
        {
            var r=Tp20GatewayTrace.Load(path);
            var source=r.Source switch {
                "simulation"=>"SIMULATION","published-unverified"=>"Fremdaufnahme · ungeprüft",
                _=>"Manuelle Aufnahme · ungeprüft"
            };
            var time=r.CapturedAt?.ToString("dd.MM.yyyy HH:mm:ss zzz") ?? "Aufnahmezeit unbekannt";
            var lines=new List<string> { $"{source} · {r.VehicleAlias} · {time}",
                $"{r.FramesChecked} Frames geprüft · {r.Detail}" };
            if (r.Services.Length>0)
                lines.Add(string.Join("   ·   ",r.Services.Select(s=>s.NegativeCode is int code
                    ? $"{s.Request} → NRC {code:X2}" : $"{s.Request} → {s.Bytes} Byte")));
            if (!r.TimingAvailable) lines.Add("Keine Framezeiten · T1 und T3 ungeprüft.");
            if (r.ObservedTarget!=null && r.Pairs.Length==0)
                lines.Add($"Aufbau 0x{r.ObservedTarget} / 0x{r.SetupAnswer} · Keine Liste abgefragt.");
            if (r.ObservedTarget!=null && r.Pairs.Length>0)
            {
                lines.Add($"Aufbau 0x{r.ObservedTarget} / 0x{r.SetupAnswer} · Mögliche TP-Ziele " +
                    string.Join("   ",new[]{"19","03","16"}.Select(id=>
                        id+" → "+(r.Pairs.SingleOrDefault(p=>p.Label==id)?.CandidateHex ?? "offen"))));
            }
            if (r.PartCandidate!=null)
                lines.Add($"{r.PartCandidate} · {r.VersionCandidate} · " + (r.Comparison switch {
                    "same-part-version"=>"Wie im Q5-Vergleichsscan",
                    "other-version"=>"Andere Version als im Q5-Vergleichsscan",
                    _=>"Andere Teilenummer als im Q5-Vergleichsscan"
                }));
            lines.Add(r.Limit);
            SetFirstId(string.Join("\n",lines));
        }
        catch (Exception ex) { SetFirstId("Gateway-Spur nicht auswertbar. " + ex.Message); }
    }

    public bool GatewayLabBusy { get; private set; }

    public async Task RehearseGateway()
    {
        if (!HardwareIdle) return;
        GatewayLabBusy=true;
        Notify(nameof(GatewayLabBusy));
        _statusOnly=true;
        _hardwareCancellation=new();
        HardwareBusy=true;
        try
        {
            ConfirmHardware=false;
            ConfirmStationary=false;
            ElmConsent=false;
            var arch=SelectedDriver?.Architecture??"x86";
            var path=WorkerPath;
            SetFirstId($"SIMULATION · Gateway 19 · {arch} · Worker wird geprüft …");
            HardwareOperationInfo=FirstIdStatus;
            var r=await _worker.RehearseGatewayAsync(path,arch,HardwareToken);
            if (HardwareToken.IsCancellationRequested)
            {
                SetFirstId("SIMULATION · Abgebrochen. Kein Ergebnis übernommen.");
                return;
            }
            var details=r.Complete
                ? $"\n{r.FramesChecked} Frames · {r.SupplyMv[0]/1000m:0.00} V und {r.SupplyMv[1]/1000m:0.00} V simuliert · {r.Identity!.PartCandidate}"
                : "";
            SetFirstId($"SIMULATION · Gateway 19 · {r.Architecture} · {r.ElapsedMs} ms\n{r.Detail}{details}\nKein Zugriff auf Adapter oder Fahrzeug.");
        }
        catch (Exception ex)
        {
            if (ex is WorkerTerminationException) LockHardware();
            SetFirstId("SIMULATION · Testprozess fehlgeschlagen. " + ex.Message);
        }
        finally
        {
            HardwareOperationInfo=FirstIdStatus;
            _statusOnly=false;
            GatewayLabBusy=false;
            Notify(nameof(GatewayLabBusy));
            EndHardware();
        }
    }

    public void ResetFirstId(string? error = null) => SetFirstId(error ?? FirstIdIntro);
}

public partial class MainWindow
{
    private async void SupervisedGateway_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) await vm.RehearseGateway();
    }

    private void FirstIdDemo_Click(object? sender, RoutedEventArgs e) =>
        (DataContext as MainViewModel)?.SimulateFirstId();

    private void FirstIdSupply_Click(object? sender, RoutedEventArgs e) =>
        (DataContext as MainViewModel)?.ShowFirstId(Gd101IdentityLab.Run("03","supply"));

    private void FirstIdReset_Click(object? sender, RoutedEventArgs e) =>
        (DataContext as MainViewModel)?.ResetFirstId();

    private void TpDemo_Click(object? sender, RoutedEventArgs e) =>
        (DataContext as MainViewModel)?.SimulateTp20();

    private void CanDemo_Click(object? sender, RoutedEventArgs e) =>
        (DataContext as MainViewModel)?.SimulateCan();

    private async void GatewayTrace_Click(object? sender, RoutedEventArgs e) =>
        await OpenIdFile("Gateway-Spur mit 1A 9B oder 1A 9F öffnen",(vm,path)=>vm.OpenGatewayTrace(path));
    private async void TpOpen_Click(object? sender, RoutedEventArgs e) =>
        await OpenIdFile("TP-2.0-Aufnahme öffnen",(vm,path)=>vm.OpenTp20(path));
    private async void FirstIdOpen_Click(object? sender, RoutedEventArgs e) =>
        await OpenIdFile("ELM-Identitätsaufnahme öffnen",(vm,path)=>vm.OpenFirstId(path));

    private async Task OpenIdFile(string title,Action<MainViewModel,string> open)
    {
        if (DataContext is not MainViewModel vm) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new() {
                Title = title, AllowMultiple = false, FileTypeFilter = [InventoryJson]
            });
            if (files.Count == 0) return;
            var path = files[0].TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich.");
            open(vm,path);
        }
        catch (Exception ex) { vm.ResetFirstId("Dateiauswahl fehlgeschlagen. " + ex.Message); }
    }
}
