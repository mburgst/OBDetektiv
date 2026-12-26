using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// Settings panel for the local history files: what is stored, export as ZIP, delete after an explicit arm.
public sealed partial class MainViewModel
{
    private bool _localDataDeleteArmed;
    private string _localDataStatus = "";
    public string LocalDataText
    {
        get
        {
            try { return $"Batterie-Verlauf für {HistoryVehicle?.Label ?? "nicht zugeordnet"}. Fahrzeugdaten aller Profile.\n" + LocalData.Describe(LocalData.Inventory(VehicleHistoryRoot(), BatteryHistoryPath())); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "Lokale Daten nicht lesbar · " + ex.Message; }
        }
    }
    public bool LocalDataDeleteArmed { get => _localDataDeleteArmed; set { _localDataDeleteArmed = value; Notify(); } }
    public string LocalDataStatus { get => _localDataStatus; set { _localDataStatus = value; Notify(); } }
    public ICommand LocalDataRefreshCommand { get; private set; } = null!;
    public ICommand DeleteVehicleHistoryCommand { get; private set; } = null!;
    public ICommand DeleteBatteryHistoryCommand { get; private set; } = null!;

    private void InitializeLocalData()
    {
        LocalDataRefreshCommand = new ActionCommand(_ => { Notify(nameof(LocalDataText)); LocalDataStatus = ""; });
        DeleteVehicleHistoryCommand = new ActionCommand(_ => RunLocalDelete(() => $"{LocalData.DeleteVehicleHistory(VehicleHistoryRoot())} Lesung(en) gelöscht."));
        DeleteBatteryHistoryCommand = new ActionCommand(_ => RunLocalDelete(() => LocalData.DeleteBatteryHistory(BatteryHistoryPath()) ? "Batterie-Verlauf gelöscht." : "Es gab keinen Batterie-Verlauf."));
    }

    private void RunLocalDelete(Func<string> action)
    {
        if (!_localDataDeleteArmed) return;
        try
        {
            LocalDataStatus = action();
            _batteryHistory = [];
            BatteryHistoryStatus = "Noch kein Starttest gespeichert.";
            Notify(nameof(BatteryHistoryFindings));
            VehicleHistoryStatus = VehicleHistoryCountText();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LocalDataStatus = "Nicht gelöscht · " + ex.Message; }
        LocalDataDeleteArmed = false;
        Notify(nameof(LocalDataText));
    }
}

public partial class MainWindow
{
    private async void ExportLocalData_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Lokale Verläufe exportieren", SuggestedFileName = $"OBDetektiv-Verlaeufe-{DateTime.Now:yyyy-MM-dd}.zip",
                DefaultExtension = "zip", FileTypeChoices = [new FilePickerFileType("ZIP") { Patterns = ["*.zip"] }], ShowOverwritePrompt = true
            });
            if (file == null) return;
            var path = file.TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich.");
            if (File.Exists(path)) File.Delete(path); // the picker already asked before overwriting
            int n = LocalData.Export(path, vm.VehicleHistoryRoot(), vm.BatteryHistoryPath());
            vm.LocalDataStatus = $"{n} Datei(en) exportiert: {path}. Vor dem Weitergeben prüfen; die Dateien enthalten Software-Kennungen des Steuergeräts.";
        }
        catch (Exception ex) { vm.LocalDataStatus = "Nicht exportiert · " + ex.Message; }
    }
}
