using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// Assemble the selected visit without consulting transient adapter or export permissions.
public sealed partial class MainViewModel
{
    private string _visitStatus = "";

    public string VisitVehicle
    {
        get => ActiveVisit.Vehicle;
        set
        {
            value ??= "";
            if (value.Length > VisitReport.MaxVehicle) value = value[..VisitReport.MaxVehicle];
            if (value == ActiveVisit.Vehicle) return;
            ActiveVisit.Vehicle = value;
            EditVisit();
            Notify();
            Notify(nameof(VisitVinHint));
        }
    }

    public string VisitNotes
    {
        get => ActiveVisit.Notes;
        set
        {
            if (ActiveVisit.Notes == (value ?? "")) return;
            ActiveVisit.Notes = value ?? "";
            EditVisit();
            Notify();
            Notify(nameof(VisitContents));
            Notify(nameof(VisitVinHint));
        }
    }
    public const string VinHintText = "Hier steht wohl eine Fahrgestellnummer. Sie wird in Berichten und in der Fahrzeugakte als „[Fahrgestellnummer ausgeblendet]“ ersetzt.";
    public string VisitVinHint => VinMask.Contains(ActiveVisit.Vehicle) || VinMask.Contains(ActiveVisit.Notes) ? VinHintText : "";
    public string VisitStatus { get => _visitStatus; set { _visitStatus = value; Notify(); } }

    public string VisitContents
    {
        get
        {
            var parts = new List<string>
            {
                ActiveVisit.Faults is { } f
                    ? "✓ Fehlerspeicher" + (f.CapturedUtc is { } t ? $" vom {t.ToLocalTime():dd.MM.yyyy HH:mm}" : "")
                    : "– Fehlerspeicher: in diesem Termin nicht gelesen",
                _recording is { } r
                    ? $"✓ Live-Messung mit {r.Frames.Count} Messungen" + (r.Source is "simulation" or ElmLive.SimulationSource ? " (SIMULATION)" : "") + " und Thermostat-Prüfung"
                    : "– Live-Messung: keine geladen",
                VehicleData is { } vd ? "✓ Fahrzeugdaten" + (vd.Source == ElmVehicleData.SimulationSource ? " (SIMULATION)" : "") : "– Fahrzeugdaten: nicht gelesen",
                HasBatteryFindings(Battery) ? "✓ Batterie- und Starttest" : "– Batterie- und Starttest: nicht gemacht",
                VehicleHistoryData is { } hi ? $"✓ Verlauf über {hi.Rows.Count} Lesung(en)" + (hi.Rows.Any(r => r.Simulated) ? " (SIMULATION)" : "") : "– Verlauf: nicht ausgewertet (Fehlerspeicher → Verlauf)",
                ActiveVisit.Notes.Trim().Length > 0 ? "✓ Notizen" : "– Notizen: leer"
            };
            if (ActiveVisit.Notes.Length > VisitReport.MaxNotes) parts.Add($"Notizen zu lang (höchstens {VisitReport.MaxNotes} Zeichen).");
            return string.Join("\n", parts);
        }
    }

    private bool RecordingImported => _recording is not null && ActiveVisit.Origin == VisitOrigin.Import;

    internal bool IsCurrentReport(VisitReportInput input, long edits) =>
        input.Context?.Id == ActiveVisit.Id && edits == ActiveVisit.Edits;

    internal VisitReportInput VisitInput()
    {
        var engine = LiveEngine(_recording);
        return new(DateTimeOffset.Now, ActiveVisit.Vehicle.Trim(), ActiveVisit.Notes,
            ActiveVisit.Faults?.Sections, ActiveVisit.Faults?.Simulated == true,
            _recording, AmbientValue(out _), VehicleData, Battery, VehicleHistoryData, engine.Kind, engine.Litres, engine.Turbo,
            FaultHistoryData, ServiceDues(), RecordingImported, ActiveVisit.Context, ActiveVisit.ScenarioCodes,
            ActiveVisit.FaultsMatchRecording, ActiveVisit.DataMatchRecording);
    }

    private VisitAnalysisViewModel? _analysis;
    private VisitReportViewModel? _report;
    public VisitAnalysisViewModel Analysis => _analysis ??= new(VisitInput(), HistoryVehicle);
    public VisitReportViewModel Report => _report ??= new(VisitInput(), Analysis);

    private void NotifyVisit()
    {
        var input = VisitInput();
        _report = null;
        if (_analysis == null || !_analysis.Matches(input, HistoryVehicle))
        {
            _analysis = new(input, HistoryVehicle);
            Notify(nameof(Analysis));
        }
        Notify(nameof(Report));
        if (!string.IsNullOrWhiteSpace(TimelineVisit)) RefreshTimelineRows();
        Notify(nameof(VisitHeading));
        Notify(nameof(VisitContents));
        NotifySteps();
    }
}

public partial class MainWindow
{
    private async void SaveVisitReport_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        try
        {
            long edits = vm.ActiveVisit.Edits;
            var input = vm.VisitInput();
            var html = VisitReport.Render(input, vm.Analysis.Result);
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Diagnosebericht speichern", SuggestedFileName = $"OBDetektiv-Bericht-{DateTime.Now:yyyy-MM-dd}.html",
                DefaultExtension = "html", FileTypeChoices = [new FilePickerFileType("HTML-Bericht") { Patterns = ["*.html"] }], ShowOverwritePrompt = false
            });
            if (file == null) return;
            var path = file.TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich.");
            OfflineEvidenceFiles.SaveHtml(path, html);
            if (!vm.IsCurrentReport(input, edits)) return;
            vm.MarkVisitReportSaved();
            vm.VisitStatus = "Gespeichert: " + path + ". Mit Doppelklick im Browser öffnen; zum Drucken oder als PDF über das Druckmenü des Browsers.";
        }
        catch (Exception ex) { vm.VisitStatus = "Nicht gespeichert · " + ex.Message; }
    }
}

public sealed record PictureRow(string Title, string Text, string Next, Avalonia.Media.IBrush Color, string LevelText);

public sealed record DtcCheckRow(string Id, string Title, string Why, string Setup);

// Read fault codes as cards with urgency, and a plain-text note for the workshop.
public sealed partial class MainViewModel
{
    internal static bool HasBatteryFindings(IBatteryObservation? battery) => battery != null && battery.Findings.Count > 0;

    private string _workshopCopyStatus = "";
    public string WorkshopCopyStatus { get => _workshopCopyStatus; set { _workshopCopyStatus = value; Notify(); } }
    public string? WorkshopText() => FormatWorkshopText(ActiveVisit.Context, ActiveVisit.Vehicle,
        ActiveVisit.FaultsMatchData ? VehicleData : null, DateTimeOffset.Now);

    internal static string? FormatWorkshopText(VisitContext context, string vehicle, VehicleDataSnapshot? data, DateTimeOffset now) =>
        context.Reading is { Sections: { } sections } faults
            ? WorkshopNote.Build(sections, faults.Simulated, data, now, vehicle) + "\n" + context.Summary : null;

    internal async Task CopyVisitSummaryAsync(Func<string, Task>? write) =>
        VisitStatus = await CopyTextAsync(write, () => VisitSummary.Text(VisitInput(), Report.Picture),
            "Kurzbericht in die Zwischenablage kopiert. In Nachricht oder E-Mail einfügen; vorher kurz durchlesen.");

    internal async Task CopyWorkshopTextAsync(Func<string, Task>? write)
    {
        if (WorkshopText() is not { } text) return;
        WorkshopCopyStatus = await CopyTextAsync(write, () => text,
            "Text in die Zwischenablage kopiert. Vor dem Weitergeben durchlesen.");
    }

    private static async Task<string> CopyTextAsync(Func<string, Task>? write, Func<string> read, string success)
    {
        if (write == null) return "Zwischenablage nicht verfügbar.";
        try
        {
            await write(read());
            return success;
        }
        catch (Exception ex) { return "Nicht kopiert · " + ex.Message; }
    }
}

public sealed record FaultCardRow(string Title, string Status, string Urgency, string Advice, string Hint, Avalonia.Media.IBrush Accent, string History = "")
{
    public bool HasHistory => History.Length > 0;
}

public partial class MainWindow
{
    private Func<string, Task>? ClipboardWriter => WriterFor(Clipboard);
    internal static Func<string, Task>? WriterFor(Avalonia.Input.Platform.IClipboard? clipboard) => clipboard != null
        ? text => Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text)
        : null;

    private async void CopyVisitSummary_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) await vm.CopyVisitSummaryAsync(ClipboardWriter);
    }

    private async void CopyWorkshopText_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) await vm.CopyWorkshopTextAsync(ClipboardWriter);
    }
}

public partial class MainWindow
{
    // Jump bar on long pages: scrolls the named section into view.
    private void Jump_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Avalonia.Controls.Control { Tag: string name } || Pages.SelectedContent is not DeferredPage page ||
            page.Section(name) is not { } target) return;
        // Put the section at the top of its page, not just somewhere into view.
        var scroll = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<Avalonia.Controls.ScrollViewer>(target);
        ScrollToSection(scroll, target);
    }

    internal static void ScrollToSection(Avalonia.Controls.ScrollViewer? scroll, Avalonia.Controls.Control target)
    {
        if (scroll?.Content is Avalonia.Visual content &&
            Avalonia.VisualExtensions.TranslatePoint(target, new Avalonia.Point(0, 0), content) is { } p)
            scroll.Offset = new Avalonia.Vector(scroll.Offset.X, Math.Max(0, p.Y - 8));
        else Avalonia.Controls.ControlExtensions.BringIntoView(target);
    }
}
