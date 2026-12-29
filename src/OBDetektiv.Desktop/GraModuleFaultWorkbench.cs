using OBDetektiv.Core;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace OBDetektiv.Desktop;

public record GraFaultRowView(string Title, string Detail, string Next);
public sealed partial class MainViewModel
{
    private const string InitialGraStatus = "Noch keine Aufnahme. Für die Live-Abfrage fehlen bestätigte Diagnosewege für beide Module.";
    private string _graModuleStatus = InitialGraStatus;
    private IReadOnlyList<GraFaultRowView> _graFaultRows = [];
    public string GraModuleStatus { get => _graModuleStatus; private set { _graModuleStatus = value; Notify(); } }
    public IReadOnlyList<GraFaultRowView> GraFaultRows { get => _graFaultRows; private set { _graFaultRows = value; Notify(); } }

    public void ClearGraModules(string? message = null)
    {
        GraFaultRows = [];
        GraModuleStatus = message ?? InitialGraStatus;
    }

    private static string SourceLine(ReferenceScanCapture scan, string source) =>
        $"{source} · {scan.VehicleAlias} · {scan.CapturedAt:dd.MM.yyyy HH:mm:ss zzz} · {scan.Tool} {scan.ToolVersion}"
        + (scan.CaptureContext is null ? "" : $" · {scan.CaptureContext}");

    private static string DescribeCodes(GraModuleResult row)
    {
        var codes = row.Uds is {} uds
            ? uds.Records.Select(d => $"{d.RawCode} (Status {d.StatusHex})").ToArray()
            : row.Codes;
        return row.Detail + (codes is { Count: > 0 } ? " " + string.Join(", ", codes) : "");
    }

    public void ShowGraDirect(GraDirectReport report)
    {
        var scan = report.Reference;
        var source = scan.Source == "simulation" ? "SIMULATION" : "CAN-Aufnahme · ungeprüft";
        var module = VehicleCatalog.Q5.Single(m => m.Address == report.Address);
        GraModuleStatus = SourceLine(scan, source) + "\nOffline · Keine bestätigte Fahrzeugverbindung.";
        var identity = report.Steps.Where(s => s.Value != null).Select(s =>
            $"{s.Field} {s.Value} " + (s.Outcome switch {
                "match" => "(übereinstimmend)", "observed" => "(ohne Referenz)", _ => "(abweichend)"
            })).ToArray();
        var details = report.Faults is {} faults ? DescribeCodes(faults) : report.Detail;
        var next = report.Faults?.NextCheck ?? "Keine auswertbare Fehlerliste für dieses Modul.";
        if (report.UnusedExchanges > 0) next += " Weitere Folgeschritte wurden ausgelassen.";
        GraFaultRows = [new($"{module.Address} {module.Name} · {source}",
            (identity.Length == 0 ? "" : string.Join(" · ", identity) + "\n") + details, next)];
    }

    public void ShowGraModules(GraModuleReport report)
    {
        var scan = report.Reference;
        var source = scan.Source == "simulation" ? "SIMULATION" : "Manuelle Angabe · ungeprüft";
        var gateway = report.Gateway;
        var route = gateway.State switch {
            "contradiction" => gateway.Reason + " " + gateway.NextCheck,
            "reference-response" when gateway.Identity?.State == "reported-complete" =>
                "Identität gemeldet. Diagnosewege für 03 und 16 offen.",
            _ => gateway.NextCheck
        };
        GraModuleStatus = SourceLine(scan, source) + $"\n19 Gateway · {route}";
        GraFaultRows = report.Modules.Select(row =>
        {
            var id = row.Module.Identity;
            var identity = id == null ? "" : $" · {id.Protocol?.ToUpperInvariant() ?? "Protokoll offen"} · {id.PartNumber ?? "Teilenummer offen"} / {id.SoftwareVersion ?? "Software offen"}";
            return new GraFaultRowView($"{row.Module.Address} {row.Module.Module}{identity} · {source}", DescribeCodes(row), row.NextCheck);
        }).ToArray();
    }
}

public partial class MainWindow
{
    private async void OpenGraModules_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        try
        {
            bool direct = sender is Button { Tag: "direct" };
            var files = await StorageProvider.OpenFilePickerAsync(new() {
                Title = direct ? "OBDetektiv CAN-Aufnahme öffnen" : "GRA-Modulbefund oder Referenzscan öffnen",
                AllowMultiple = false, FileTypeFilter = [InventoryJson]
            });
            if (files.Count == 0) return;
            var path = files[0].TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich.");
            if (direct) vm.ShowGraDirect(GraDirectRead.Load(path));
            else vm.ShowGraModules(GraModuleFaults.Load(path));
        }
        catch (Exception ex) { vm.ClearGraModules("Aufnahme nicht auswertbar. " + ex.Message); }
        RevealGraModules();
    }

    private void DemoGraModules_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.ShowGraModules(GraModuleFaults.Review(GraModuleFaults.Demo()));
        RevealGraModules();
    }

    private void SimulateGraDirect_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || sender is not Button { Tag: string address }) return;
        vm.ShowGraDirect(GraDirectLab.Run(address).Report);
        RevealGraModules();
    }

    internal void RevealGraModules() =>
        Dispatcher.UIThread.Post(() => FaultsPage.Section("GraModulePanel")?.BringIntoView(), DispatcherPriority.Loaded);

    private void ClearGraModules_Click(object? sender, RoutedEventArgs e)
        => (DataContext as MainViewModel)?.ClearGraModules();
}
