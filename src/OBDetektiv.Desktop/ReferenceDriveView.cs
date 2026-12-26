using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public partial class MainWindow
{
    private static readonly FilePickerFileType ReferenceJson = new("Private Vergleichsfahrt") { Patterns = ["*.json"] };

    private async void SaveReferenceDrive(object? sender, RoutedEventArgs e) => await ReferenceFile(true);
    private async void CompareReferenceDrive(object? sender, RoutedEventArgs e) => await ReferenceFile(false);

    private async Task ReferenceFile(bool save)
    {
        if (DataContext is not MainViewModel vm) return;
        var visit = vm.ActiveVisit;
        try
        {
            var recording = visit.Recording ?? throw new InvalidOperationException("Zuerst eine Messung laden.");
            string profile = recording.Source is "simulation" or ElmLive.SimulationSource ? "-" :
                visit.ProfileId ?? throw new InvalidOperationException("Zuerst ein Fahrzeugprofil wählen.");
            if (save)
            {
                var reference = ReferenceDrive.Create(recording, profile, vm.ReferenceConditionsText, vm.ReferenceReasonText);
                var file = await StorageProvider.SaveFilePickerAsync(new()
                {
                    Title = "Eigene Referenz als neue Datei", DefaultExtension = "json", FileTypeChoices = [ReferenceJson],
                    SuggestedFileName = $"OBDetektiv-Referenz-{DateTime.Today:yyyy-MM-dd}.json"
                });
                if (file == null || vm.ActiveVisit != visit || recording != visit.Recording) return;
                reference.SaveNew(file.TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich."));
                vm.ReferenceStatus = "Private Referenz gespeichert. Diese Einschätzung ist nicht unabhängig geprüft.";
            }
            else
            {
                var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "Eigene frühere Referenz", FileTypeFilter = [ReferenceJson] });
                if (files.Count == 0 || vm.ActiveVisit != visit || recording != visit.Recording) return;
                var reference = ReferenceDrive.Load(files[0].TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich."));
                vm.ReferenceStatus = reference.Compare(recording, profile).Summary;
            }
        }
        catch (Exception ex) { if (vm.ActiveVisit == visit) vm.ReferenceStatus = ex.Message; }
    }
}

public sealed partial class MainViewModel
{
    public string ReferenceStatus { get => ActiveVisit.ReferenceStatus; set { ActiveVisit.ReferenceStatus = value; Notify(); } }
    public string ReferenceConditionsText
    {
        get => ActiveVisit.Conditions;
        set
        {
            value ??= "";
            if (value == ActiveVisit.Conditions) return;
            ActiveVisit.Conditions = value;
            EditVisit();
            Notify();
        }
    }
    public string ReferenceReasonText
    {
        get => ActiveVisit.Reason;
        set
        {
            value ??= "";
            if (value == ActiveVisit.Reason) return;
            ActiveVisit.Reason = value;
            EditVisit();
            Notify();
        }
    }
}
