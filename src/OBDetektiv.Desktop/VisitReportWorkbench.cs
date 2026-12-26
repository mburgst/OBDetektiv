using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// Per-visit HTML report from what this session holds: the last real ELM fault read, the current live
// recording with its thermostat check, and the user's notes.
public sealed partial class MainViewModel
{
    private string _visitStatus = "";

    public string VisitVehicle { get => ActiveVisit.Vehicle; set { ActiveVisit.Vehicle = (value ?? "").Length > VisitReport.MaxVehicle ? value![..VisitReport.MaxVehicle] : value ?? ""; EditVisit(); Notify(); Notify(nameof(VisitVinHint)); } }
    public string VisitNotes { get => ActiveVisit.Notes; set { ActiveVisit.Notes = value ?? ""; EditVisit(); Notify(); Notify(nameof(VisitContents)); Notify(nameof(VisitVinHint)); } }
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
            FaultSections, VisitSimulated,
            _recording, AmbientValue(out _), VehicleData, Battery, VehicleHistoryData, engine.Kind, engine.Litres, engine.Turbo,
            FaultHistoryData, ServiceDues(), RecordingImported, ActiveVisit.Context, ActiveVisit.ScenarioCodes);
    }

    private void NotifyVisit()
    {
        Notify(nameof(VisitHeading));
        Notify(nameof(VisitContents));
        _picture = null;
        NotifySteps();
        foreach (var n in new[] { nameof(PictureHeadline), nameof(PictureItems), nameof(PictureCoverage), nameof(PictureHasItems), nameof(PictureEmptyText), nameof(DtcChecks), nameof(HasDtcChecks), nameof(HasFaultResult), nameof(FaultCards), nameof(FaultHeadline) }) Notify(n);
    }

    // Checks that fit the fault codes read at this visit, with a button that sets the check up.
    public IReadOnlyList<DtcCheckRow> DtcChecks => ActiveVisit.Faults is { } f
        ? DtcGuide.ForCodes(VisitReport.AllCodes(f.Sections)).Select(x => new DtcCheckRow(x.Check.Id, x.Check.Title,
            "Zu " + string.Join(", ", x.Codes) + ": " + x.Check.Why, "Vorbereitung: " + x.Check.Setup)).ToArray()
        : [];
    public bool HasDtcChecks => DtcChecks.Count > 0;

    // Overall picture for the overview page: everything of this visit in one list, most urgent first.
    private OverallPictureResult? _picture;
    private OverallPictureResult Picture
    {
        get
        {
            if (_picture is { } cached) return cached;
            try { return _picture = OverallPicture.Build(VisitInput() with { Vehicle = "", Notes = "" }); }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
            { return _picture = new(false, [], [], [], "Gesamtbild nicht verfügbar: " + ex.Message); }
        }
    }
    public string PictureHeadline => Picture.Headline;
    // Only what needs attention; the unremarkable points are counted below instead of listed.
    public IReadOnlyList<PictureRow> PictureItems => Picture.Priorities.Take(12)
        .Select(i => new PictureRow(i.Source + " · " + i.Topic, i.Text, i.NextStep is { Length: > 1 } n ? "Nächster Schritt: " + n : "",
            Avalonia.Media.SolidColorBrush.Parse(i.Level switch { FindingLevel.Abnormal => "#D9534F", FindingLevel.Notice => "#E0A21A", _ => "#3BB273" }),
            i.Level switch { FindingLevel.Abnormal => "auffällig", FindingLevel.Notice => "beobachten", _ => "unauffällig" })).ToArray();
    public bool PictureHasItems => PictureItems.Count > 0;
    public string PictureEmptyText => PictureHasItems ? "" : Picture.Covered.Count > 0 ? "Nichts, das sofort Aufmerksamkeit braucht." : "Sobald du Fehlerspeicher, Fahrzeugdaten oder Live-Werte liest (oder ein Beispiel ohne Auto lädst), erscheint hier alles in einer Liste, das Dringendste zuerst.";
    public string PictureCoverage => (Picture.Covered.Count > 0 ? "Geprüft: " + string.Join(", ", Picture.Covered) + $". Unauffällig: {Picture.Items.Count(i => i.Level == FindingLevel.Normal)} Prüfpunkte." : "") +
        (Picture.Priorities.Count > 12 ? $" Weitere {Picture.Priorities.Count - 12} Punkte im Diagnosebericht." : "") +
        (Picture.Missing.Count > 0 ? (Picture.Covered.Count > 0 ? "\n" : "") + "Noch offen: " + string.Join("; ", Picture.Missing) + "." : "");
}

public partial class MainWindow
{
    private async void SaveVisitReport_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        try
        {
            var input = vm.VisitInput();
            var html = VisitReport.Render(input);
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Diagnosebericht speichern", SuggestedFileName = $"OBDetektiv-Bericht-{DateTime.Now:yyyy-MM-dd}.html",
                DefaultExtension = "html", FileTypeChoices = [new FilePickerFileType("HTML-Bericht") { Patterns = ["*.html"] }], ShowOverwritePrompt = true
            });
            if (file == null) return;
            var path = file.TryGetLocalPath() ?? throw new InvalidOperationException("Lokale Datei erforderlich.");
            await File.WriteAllTextAsync(path, html, new System.Text.UTF8Encoding(false));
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
    public string? WorkshopText() => FaultSections is { } s
        ? WorkshopNote.Build(s, VisitSimulated, VehicleData, DateTimeOffset.Now, ActiveVisit.Vehicle) + "\n" + ActiveVisit.Context.Summary : null;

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
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, VisitSummary.Text(vm.VisitInput()));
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
