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
                    : "– Fehlerspeicher: in dieser Sitzung nicht gelesen",
                _recording is { } r
                    ? $"✓ Live-Messung mit {r.Frames.Count} Messungen" + (r.Source is "simulation" or ElmLive.SimulationSource ? " (SIMULATION)" : "") + " und Thermostat-Prüfung"
                    : "– Live-Messung: keine geladen",
                VehicleData is { } vd ? "✓ Fahrzeugdaten" + (vd.Source == ElmVehicleData.SimulationSource ? " (SIMULATION)" : "") : "– Fahrzeugdaten: nicht gelesen",
                Battery is { Findings.Count: > 0 } ? "✓ Batterie- und Starttest" : "– Batterie- und Starttest: nicht gemacht",
                VehicleHistoryData is { } hi ? $"✓ Verlauf über {hi.Rows.Count} Lesung(en)" + (hi.Rows.Any(r => r.Simulated) ? " (SIMULATION)" : "") : "– Verlauf: nicht ausgewertet (Fehlerspeicher → Verlauf)",
                ActiveVisit.Notes.Trim().Length > 0 ? "✓ Notizen" : "– Notizen: leer"
            };
            if (ActiveVisit.Notes.Length > VisitReport.MaxNotes) parts.Add($"Notizen zu lang (höchstens {VisitReport.MaxNotes} Zeichen).");
            return string.Join("\n", parts);
        }
    }

    private bool RecordingImported => _recording is not null && ActiveVisit.Origin == VisitOrigin.Import;

    internal VisitReportInput VisitInput()
    {
        var engine = LiveEngine(_recording);
        return new(DateTimeOffset.Now, ActiveVisit.Vehicle.Trim(), ActiveVisit.Notes,
            ActiveVisit.Faults?.Sections, ActiveVisit.Faults?.Simulated == true,
            _recording, AmbientValue(out _), VehicleData, Battery, VehicleHistoryData, engine.Kind, engine.Litres, engine.Turbo,
            FaultHistoryData, ServiceDues(), RecordingImported, ActiveVisit.Context, ActiveVisit.ScenarioCodes);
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
            if (input.Context?.Id != vm.ActiveVisit.Id) return;
            vm.MarkVisitSaved();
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
    private string _workshopCopyStatus = "";
    private IReadOnlyList<VisitFaultSection>? FaultSections => ActiveVisit.Faults?.Sections;
    private bool VisitSimulated => ActiveVisit.Faults?.Simulated == true;
    public bool HasFaultResult => FaultSections != null;
    public IReadOnlyList<FaultCardRow> FaultCards => FaultSections is { } s
        ? WorkshopNote.Cards(s).Select(c => new FaultCardRow(c.Code + " · " + c.Title, c.Status, c.Urgency.Label, c.Urgency.Advice, c.Hint,
            UrgencyBrush(c.Urgency.Level), FaultHistoryData?.Simulated == VisitSimulated ? FaultHistory.CardText(FaultHistoryData, c.Code) : "")).ToArray() : [];
    public string FaultHeadline
    {
        get
        {
            if (FaultSections is not { } sections) return "";
            int count = VisitReport.AllCodes(sections).Count;
            return (VisitSimulated ? "SIMULATION · erfundene Antwort, nur zum Ausprobieren der Anzeige. " : "") +
                (count == 0 ? "In den gelesenen Listen kein Code." : $"{count} Code(s) gelesen, dringendste zuerst.") +
                (sections.Any(s => !s.Read) ? " Fehlerspeicher unvollständig." : "") +
                (ActiveVisit.Faults?.CapturedUtc is { } t ? $" Gelesen {t.ToLocalTime():dd.MM.yyyy HH:mm}." : "") +
                " Nur Motorsteuergerät, kein vollständiger Fahrzeugscan. " + ActiveVisit.LastAttempt;
        }
    }
    public string WorkshopCopyStatus { get => _workshopCopyStatus; set { _workshopCopyStatus = value; Notify(); } }
    public string? WorkshopText() => ActiveVisit.Faults?.Sections is { } s
        ? WorkshopNote.Build(s, ActiveVisit.Faults?.Simulated == true, VehicleData, DateTimeOffset.Now, ActiveVisit.Vehicle) + "\n" + ActiveVisit.Context.Summary : null;

    private static Avalonia.Media.IBrush UrgencyBrush(UrgencyLevel level) => level switch
    {
        UrgencyLevel.Stop => Avalonia.Media.Brushes.Crimson, UrgencyLevel.Soon => Avalonia.Media.Brushes.DarkOrange,
        UrgencyLevel.Emission => Avalonia.Media.Brushes.Goldenrod, UrgencyLevel.Plan => Avalonia.Media.Brushes.SeaGreen,
        _ => Avalonia.Media.Brushes.SlateGray
    };
}

public sealed record FaultCardRow(string Title, string Status, string Urgency, string Advice, string Hint, Avalonia.Media.IBrush Accent, string History = "")
{
    public bool HasHistory => History.Length > 0;
}

public partial class MainWindow
{
    private async void CopyVisitSummary_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || Clipboard is not { } clipboard) return;
        try
        {
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, VisitSummary.Text(vm.VisitInput(), vm.Report.Picture));
            vm.VisitStatus = "Kurzbericht in die Zwischenablage kopiert. In Nachricht oder E-Mail einfügen; vorher kurz durchlesen.";
        }
        catch (Exception ex) { vm.VisitStatus = "Nicht kopiert · " + ex.Message; }
    }

    private async void CopyWorkshopText_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.WorkshopText() is not { } text) return;
        try
        {
            if (Clipboard is not { } clipboard) { vm.WorkshopCopyStatus = "Zwischenablage nicht verfügbar."; return; }
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text);
            vm.WorkshopCopyStatus = "Text in die Zwischenablage kopiert. Vor dem Weitergeben durchlesen.";
        }
        catch (Exception ex) { vm.WorkshopCopyStatus = "Nicht kopiert · " + ex.Message; }
    }
}

public partial class MainWindow
{
    // Jump bar on long pages: scrolls the named section into view.
    private void Jump_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Avalonia.Controls.Control { Tag: string name } || Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Control>(this, name) is not { } target) return;
        // Put the section at the top of its page, not just somewhere into view.
        var scroll = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<Avalonia.Controls.ScrollViewer>(target);
        if (scroll?.Content is Avalonia.Visual content && Avalonia.VisualExtensions.TranslatePoint(target, new Avalonia.Point(0, 0), content) is { } p)
            scroll.Offset = new Avalonia.Vector(scroll.Offset.X, Math.Max(0, p.Y - 8));
        else Avalonia.Controls.ControlExtensions.BringIntoView(target);
    }
}
