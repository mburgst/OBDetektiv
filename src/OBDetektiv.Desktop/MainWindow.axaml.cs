using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OBDetektiv.Core;
namespace OBDetektiv.Desktop;
public partial class MainWindow:Window
{
    public MainWindow()
    {
        InitializeComponent();
        var vm = new MainViewModel();
        Width = vm.Preferences.Width;
        Height = vm.Preferences.Height;
        DataContext = vm;
        Opened += (_, _) => vm.StartVisitRecovery();
        Loaded += OnFirstLayout;
        Closing += OnWindowClosing;
        Closed += (_, _) => vm.EndVisitRecovery();
    }

    private void OnFirstLayout(object? sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLayout;
        // Give input a chance between image decoding and the diagnostic overview.
        Dispatcher.UIThread.Post(LoadBranding, DispatcherPriority.Background);
        Dispatcher.UIThread.Post(ShowOverviewDetails, DispatcherPriority.ApplicationIdle);
    }

    private void LoadBranding()
    {
        if (!IsLoaded) return;
        using var icon = AssetLoader.Open(new Uri("avares://OBDetektiv.Desktop/Assets/OBDetektiv.ico"));
        Icon = new WindowIcon(icon);
        BrandMark.IsVisible = true;
    }

    private void ShowOverviewDetails()
    {
        if (IsLoaded) OverviewDetails.IsVisible = true;
    }

    private bool _finishingClose;
    private bool _closeConfirmed;

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        if (vm.HardwareBusy)
        {
            e.Cancel = true;
            vm.RequestHardwareCancellation();
            return;
        }
        if (_closeConfirmed || (!_finishingClose && !vm.HasPendingVisitChanges)) return;
        e.Cancel = true;
        if (_finishingClose) return;
        _finishingClose = true;
        var content = (Control)Content!;
        content.IsEnabled = false;
        try
        {
            // Let Avalonia cancel the original close before requesting another one.
            await Task.Yield();
            await vm.FlushVisitsForCloseAsync();
            if (vm.VisitSaveWarning.Length > 0 && !await ConfirmDiscardAsync(vm.VisitSaveWarning)) return;
            _closeConfirmed = true;
            Close();
        }
        finally
        {
            _finishingClose = false;
            content.IsEnabled = true;
        }
    }

    private Task<bool> ConfirmDiscardAsync(string warning)
    {
        var back = new Button { Content = "Zurück", IsCancel = true };
        var discard = new Button { Content = "Ohne Speichern schließen" };
        var dialog = new Window
        {
            Title = "Ungespeicherte Diagnosetermine",
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = warning, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new TextBlock { Text = "Beim Schließen gehen alle noch ungespeicherten Änderungen verloren.",
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12, Children = { back, discard } }
                }
            }
        };
        back.Click += (_, _) => dialog.Close(false);
        discard.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(this);
    }

    private void OpenAdapter_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        vm.OpenAdapter();
        vm.ElmFaultMode=false;
        if (HardwarePage.Child is ScrollViewer scroll) scroll.Offset = default;
    }
    private void OpenElmFaults_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || vm.HardwareBusy)return;
        vm.OpenAdapter();
        vm.ElmConsent=false;
        vm.ElmFaultMode=true;
        if (HardwarePage.Child is ScrollViewer scroll) scroll.Offset = default;
    }
    private void SavePreferences_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is MainViewModel vm)
        {
            var size=ClientSize;
            vm.SavePreferences(WindowState==WindowState.Normal?size.Width:vm.Preferences.Width,WindowState==WindowState.Normal?size.Height:vm.Preferences.Height);
        }
    }
    private static readonly FilePickerFileType InventoryJson = new("OBDetektiv JSON") {Patterns=["*.json"]};
    private async void SaveSupply_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm || vm.HardwareBusy || vm.CurrentSupply is not {} snapshot)return;
        try
        {
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Private Spannungsreihe als neue Datei speichern",
                SuggestedFileName="OBDetektiv-Spannung.json",DefaultExtension="json",FileTypeChoices=[InventoryJson]});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>snapshot.SaveNew(path));
            if(ReferenceEquals(vm.CurrentSupply,snapshot))vm.SupplyFileStatus="Private Spannungsreihe gespeichert.";
        }
        catch(Exception ex){if(ReferenceEquals(vm.CurrentSupply,snapshot))vm.SupplyFileStatus="Speichern fehlgeschlagen · "+ex.Message;}
    }

    private async void SaveProbeResponse_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm||vm.LastProbeResponse is not {} response)return;
        try
        {
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Private Adapterantwort als neue Datei speichern",
                SuggestedFileName="OBDetektiv-adapter-probe.json",DefaultExtension="json",FileTypeChoices=[InventoryJson]});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>DiagnosticDossier.SaveNewText(path,ReportJson.Serialize(response)));
            vm.SetProbeResponseFileStatus("Private Adapterantwort gespeichert.");
        }
        catch(Exception ex){vm.SetProbeResponseFileStatus("Speichern fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenWorkerJournal_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Privates Worker-Journal öffnen",AllowMultiple=false,FileTypeFilter=[new FilePickerFileType("Worker JSONL"){Patterns=["*.jsonl"]}]});
            if(files.Count!=0)vm.OpenJournalReview(files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich."));
        }catch(Exception ex){vm.JournalFileStatus("Journal nicht geöffnet: "+ex.Message);}
    }
    private async void OpenReferenceScan_Click(object? sender,RoutedEventArgs e)=>await OpenReferenceScan(false);
    private async void OpenCandidateScan_Click(object? sender,RoutedEventArgs e)=>await OpenReferenceScan(true);
    private async Task OpenReferenceScan(bool candidate)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Lokalen Referenzscan öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            var capture=await Task.Run(()=>ReferenceScans.Load(path));
            if(candidate)vm.CandidateScanInput=ReportJson.Serialize(capture);else vm.ReferenceScanInput=ReportJson.Serialize(capture);
        }catch(Exception ex){vm.ReferenceFileStatus("Referenzscan nicht geöffnet: "+ex.Message);}
    }
    private async void SaveReferenceComparison_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var result=vm.CurrentReferenceResult??throw new InvalidOperationException("Zuerst einen gültigen Vergleich erstellen.");
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Privaten Vergleich als neue Datei speichern",SuggestedFileName="OBDetektiv-reference-comparison.json",DefaultExtension="json",FileTypeChoices=[InventoryJson],ShowOverwritePrompt=true});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            if(!ReferenceEquals(result,vm.CurrentReferenceResult))throw new InvalidOperationException("Vergleich wurde geändert; erneut prüfen.");
            await Task.Run(()=>DiagnosticDossier.SaveNewText(path,ReportJson.Serialize(result)));
            vm.ReferenceFileStatus("Vergleich lokal gespeichert. Vor Weitergabe private Angaben prüfen.");
        }catch(Exception ex){vm.ReferenceFileStatus("Speichern fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenInventory_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try
        {
            if(!StorageProvider.CanOpen)throw new InvalidOperationException("Dateiauswahl nicht verfügbar; JSON direkt einfügen.");
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Lokales ECU-Inventar öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            var capture=await Task.Run(()=>ModuleInventory.Load(path));
            vm.ImportInventory(capture);
        }
        catch(Exception ex){vm.InventoryFileStatus("Import fehlgeschlagen; bisherige Ansicht unverändert: "+ex.Message);}
    }
    private async void SaveInventory_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try
        {
            var capture=ModuleInventory.Parse(vm.InventoryInput);
            if(!StorageProvider.CanSave)throw new InvalidOperationException("Dateiauswahl nicht verfügbar.");
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Privates ECU-Inventar speichern",SuggestedFileName="OBDetektiv-inventory.json",DefaultExtension="json",FileTypeChoices=[InventoryJson],ShowOverwritePrompt=true});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>DiagnosticDossier.SaveNewText(path,ReportJson.Serialize(capture)));
            vm.InventoryFileStatus("Inventar als neue Datei lokal gespeichert. Vor Weitergabe Herkunft und private Angaben prüfen.");
        }
        catch(Exception ex){vm.InventoryFileStatus("Speichern fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenDigital_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm||!vm.DigitalIdle)return;
        try
        {
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Lokale Signalaufzeichnung öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            vm.ImportDigital(await Task.Run(()=>DigitalSignals.Load(path)));
        }catch(Exception ex){vm.DigitalFileStatus("Import fehlgeschlagen: "+ex.Message);}
    }
    private async void SaveDigital_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm||!vm.DigitalIdle)return;
        try
        {
            var capture=vm.ExportDigital();DigitalSignals.Validate(capture);
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Signalaufzeichnung lokal speichern",SuggestedFileName="OBDetektiv-digital.json",DefaultExtension="json",FileTypeChoices=[InventoryJson],ShowOverwritePrompt=true});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>DigitalSignals.SaveNew(capture,path));
            vm.DigitalFileStatus("Neue Aufzeichnung lokal gespeichert; vorhandene Dateien werden nicht überschrieben.");
        }catch(Exception ex){vm.DigitalFileStatus("Speichern fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenMeasurement_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try {
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Lokale Messwertaufzeichnung öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Bitte eine lokale Datei wählen.");
            vm.ImportMeasurement(Telemetry.Load(path));
        }catch(Exception ex){vm.MeasurementFileStatus("Import fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenCsvWizard_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        if(sender is Button button)button.IsEnabled=false;
        try{
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Externe CSV-Aufzeichnung wählen",AllowMultiple=false,FileTypeFilter=[new FilePickerFileType("CSV / TSV"){Patterns=["*.csv","*.tsv"]}]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale CSV-Datei erforderlich.");
            var csv=await Task.Run(()=>ExternalMeasurements.ReadSnapshot(path));
            var recording=await new CsvImportDialog(csv).ShowDialog<TelemetryRecording?>(this);
            if(recording is not null)vm.ImportMeasurement(recording);
        }catch(Exception ex){vm.MeasurementFileStatus("CSV-Import fehlgeschlagen: "+ex.Message);}
        finally{if(sender is Button b)b.IsEnabled=true;}
    }
    private async void OpenExternalCsv_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Externe CSV-Aufzeichnung wählen",AllowMultiple=false,FileTypeFilter=[new FilePickerFileType("CSV / TSV"){Patterns=["*.csv","*.tsv"]}]});
            if(files.Count==0)return;
            var mapping=await StorageProvider.OpenFilePickerAsync(new(){Title="JSON-Spaltenzuordnung wählen (Beispiel unter examples)",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(mapping.Count==0)return;
            var csvPath=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale CSV-Datei erforderlich.");
            var mappingPath=mapping[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Zuordnungsdatei erforderlich.");
            var rec=await Task.Run(()=>ExternalMeasurements.Load(csvPath,ExternalMeasurements.LoadMapping(mappingPath)));
            vm.ImportMeasurement(rec);
        }catch(Exception ex){vm.MeasurementFileStatus("CSV-Import fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenWorkspace_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Privaten Messwert-Workspace öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            var workspace=await Task.Run(()=>MeasurementWorkspaces.Load(path));vm.ImportWorkspace(workspace);
        }catch(Exception ex){vm.MeasurementFileStatus("Workspace-Import fehlgeschlagen: "+ex.Message);}
    }
    private async void SaveWorkspace_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var workspace=vm.ExportWorkspace();
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Neuen privaten Workspace speichern (kein Überschreiben)",SuggestedFileName="OBDetektiv-workspace.json",DefaultExtension="json",FileTypeChoices=[InventoryJson],ShowOverwritePrompt=true});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>MeasurementWorkspaces.SaveNew(workspace,path));vm.MeasurementFileStatus("Workspace gespeichert; private Messwerte und Notizen vor Weitergabe prüfen.");
        }catch(Exception ex){vm.MeasurementFileStatus("Workspace-Export fehlgeschlagen: "+ex.Message);}
    }
    private async void SaveMeasurement_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try {
            var report=vm.ExportMeasurement();
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Private Analyse speichern (neue Datei)",SuggestedFileName="OBDetektiv-measurement-review.json",DefaultExtension="json",FileTypeChoices=[InventoryJson],ShowOverwritePrompt=true});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>DiagnosticDossier.SaveNewText(path,ReportJson.Serialize(report)));
            vm.MeasurementFileStatus("Analyse lokal gespeichert. Zeitstempel und Notizen vor Weitergabe prüfen.");
        }catch(Exception ex){vm.MeasurementFileStatus("Export fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenFaultCase_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Befunddatei öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            vm.ImportFaultCase(FaultCases.Load(path));
        }catch(Exception ex){vm.FaultCaseFileStatus("Import fehlgeschlagen; bisheriger Befund unverändert: "+ex.Message);}
    }
    private async void SaveFaultCase_Click(object? sender, RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var report=vm.ExportFaultCase();
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Privaten Werkstattbericht speichern (neue Datei)",SuggestedFileName="OBDetektiv-Befund.html",DefaultExtension="html",FileTypeChoices=[new FilePickerFileType("HTML-Bericht"){Patterns=["*.html"]}],ShowOverwritePrompt=true});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>DiagnosticDossier.SaveNewText(path,FaultCases.Html(report)));
            vm.FaultCaseFileStatus("HTML lokal gespeichert. Vor Weitergabe prüfen.");
        }catch(Exception ex){vm.FaultCaseFileStatus("Export fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenWorkflow_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Lokales Workflow-Paket öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            vm.ImportWorkflow(DeclarativeWorkflow.Load(path));
        }catch(Exception ex){vm.DossierFileStatus("Workflow nicht übernommen: "+ex.Message);}
    }
    private void ResetWorkflow_Click(object? sender,RoutedEventArgs e){if(DataContext is MainViewModel vm)vm.ResetWorkflow();}
    private void RemoveWorkflow_Click(object? sender,RoutedEventArgs e){if(DataContext is MainViewModel vm)vm.RemoveWorkflow();}
    private async void ArchiveDossier_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Frühere private Tempomatakte zuordnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            vm.ArchiveSignals(DiagnosticDossier.Load(files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.")));
        }catch(Exception ex){vm.DossierFileStatus("Archiv nicht geändert: "+ex.Message);}
    }
    private async void OpenDossier_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Private Diagnoseakte öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});if(files.Count==0)return;vm.ImportDossier(DiagnosticDossier.Load(files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.")));}
        catch(Exception ex){vm.DossierFileStatus("Öffnen fehlgeschlagen: "+ex.Message);}
    }
    private async void SaveDossier_Click(object? sender,RoutedEventArgs e)=>await SaveDossierFile(false);
    private async void SaveDossierHtml_Click(object? sender,RoutedEventArgs e)=>await SaveDossierFile(true);
    private async Task SaveDossierFile(bool html)
    {
        if(DataContext is not MainViewModel vm)return;
        try{
            var input=vm.ExportDossier();
            var content=html?vm.DossierHtml():null;
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Private Diagnoseakte als neue Datei speichern",SuggestedFileName=html?"OBDetektiv-Akte.html":"OBDetektiv-Akte.json",DefaultExtension=html?"html":"json",FileTypeChoices=[html?new FilePickerFileType("HTML-Bericht"){Patterns=["*.html"]}:InventoryJson],ShowOverwritePrompt=true});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            await Task.Run(()=>{if(html)DiagnosticDossier.SaveNewText(path,content!);else DiagnosticDossier.SaveNew(path,input);});
            vm.DossierFileStatus("Neue private Datei gespeichert. Vor Weitergabe prüfen.");
        }catch(Exception ex){vm.DossierFileStatus("Speichern fehlgeschlagen: "+ex.Message);}
    }
    private async void CompareDossier_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try{var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Frühere private Diagnoseakte zum Vergleich",AllowMultiple=false,FileTypeFilter=[InventoryJson]});if(files.Count==0)return;vm.CompareDossier(DiagnosticDossier.Load(files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.")));}
        catch(Exception ex){vm.ClearDossierComparison();vm.DossierFileStatus("Vergleich fehlgeschlagen: "+ex.Message);}
    }
    private async void OpenEventPackage_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try
        {
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Lokales Offline-Diagnosepaket öffnen",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            var package=await Task.Run(()=>OfflineDiagnosticPackages.Load(path));
            vm.SetEventPackage(package);
        }
        catch(Exception ex){vm.EventFileStatus("Paket nicht übernommen; bisherige Auswahl bleibt: "+ex.Message);}
    }
    private void AnalyzeEvents_Click(object? sender,RoutedEventArgs e)
    {if(DataContext is MainViewModel vm)vm.AnalyzeMeasurementEvents();}
    private void AttachEvents_Click(object? sender,RoutedEventArgs e)
    {if(DataContext is MainViewModel vm)vm.AttachMeasurementEvents();}
    private async void CompareEvents_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try
        {
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Frühere Messwertaufnahme (JSON)",AllowMultiple=false,FileTypeFilter=[InventoryJson]});
            if(files.Count==0)return;
            var before=Telemetry.Load(files[0].TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich."));
            vm.CompareMeasurementEvents(before);
        }
        catch(Exception ex){vm.EventFileStatus("Vergleich fehlgeschlagen: "+ex.Message);}
    }
    private void MarkEvents_Click(object? sender,RoutedEventArgs e)
    {if(DataContext is MainViewModel vm)vm.AddMeasurementEventMarkers();}
    private async void SaveEventReview_Click(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainViewModel vm)return;
        try
        {
            var review=vm.ExportEventReview();
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Private Ereignisanalyse speichern (neue Datei)",SuggestedFileName="OBDetektiv-events.json",DefaultExtension="json",FileTypeChoices=[InventoryJson]});
            if(file is null)return;
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");
            using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
            await System.Text.Json.JsonSerializer.SerializeAsync(stream,review,ReportJson.Options);
            vm.EventFileStatus("Private Ereignisanalyse gespeichert. Zeitstempel und Paketmetadaten vor Weitergabe prüfen.");
        }
        catch(Exception ex){vm.EventFileStatus("Export fehlgeschlagen: "+ex.Message);}
    }
}
