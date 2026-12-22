using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// Per-visit HTML report from what this session holds: the last real ELM fault read, the current live
// recording with its thermostat check, and the user's notes.
public sealed partial class MainViewModel
{
    private string _visitVehicle = "Audi Q5 8R", _visitNotes = "", _visitStatus = "";

    public string VisitVehicle { get => _visitVehicle; set { _visitVehicle = (value ?? "").Length > VisitReport.MaxVehicle ? value![..VisitReport.MaxVehicle] : value ?? ""; Notify(); } }
    public string VisitNotes { get => _visitNotes; set { _visitNotes = value ?? ""; Notify(); Notify(nameof(VisitContents)); } }
    public string VisitStatus { get => _visitStatus; set { _visitStatus = value; Notify(); } }

    public string VisitContents
    {
        get
        {
            var parts = new List<string>
            {
                ElmFaultSnapshot is { } f
                    ? "✓ Fehlerspeicher" + (f.CapturedUtc is { } t ? $" vom {t.ToLocalTime():dd.MM.yyyy HH:mm}" : "")
                    : "– Fehlerspeicher: in dieser Sitzung nicht gelesen",
                _recording is { } r
                    ? $"✓ Live-Messung mit {r.Frames.Count} Messungen" + (r.Source is "simulation" or ElmLive.SimulationSource ? " (SIMULATION)" : "") + " und Thermostat-Prüfung"
                    : "– Live-Messung: keine geladen",
                VehicleData is { } vd ? "✓ Fahrzeugdaten" + (vd.Source == ElmVehicleData.SimulationSource ? " (SIMULATION)" : "") : "– Fahrzeugdaten: nicht gelesen",
                Battery is { Findings.Count: > 0 } ? "✓ Batterie- und Starttest" : "– Batterie- und Starttest: nicht gemacht",
                VehicleHistoryData is { } hi ? $"✓ Verlauf über {hi.Rows.Count} Lesung(en)" + (hi.Rows.Any(r => r.Simulated) ? " (SIMULATION)" : "") : "– Verlauf: nicht ausgewertet (Fehlerspeicher → Verlauf)",
                _visitNotes.Trim().Length > 0 ? "✓ Notizen" : "– Notizen: leer"
            };
            if (_visitNotes.Length > VisitReport.MaxNotes) parts.Add($"Notizen zu lang (höchstens {VisitReport.MaxNotes} Zeichen).");
            return string.Join("\n", parts);
        }
    }

    internal VisitReportInput VisitInput() => new(DateTimeOffset.Now, _visitVehicle.Trim(), _visitNotes,
        ElmFaultSnapshot is { } f ? VisitReport.FromElm(f) : null, ElmFaultSimulated, _recording, AmbientValue(out _), VehicleData, Battery, VehicleHistoryData, LiveEngine(_recording).Kind, LiveEngine(_recording).Litres, LiveEngine(_recording).Turbo, FaultHistoryData);

    private void NotifyVisit()
    {
        Notify(nameof(VisitContents));
        _picture = null;
        foreach (var n in new[] { nameof(PictureHeadline), nameof(PictureItems), nameof(PictureCoverage), nameof(PictureHasItems), nameof(PictureEmptyText), nameof(DtcChecks), nameof(HasDtcChecks) }) Notify(n);
    }

    // Checks that fit the fault codes read at this visit, with a button that sets the check up.
    public IReadOnlyList<DtcCheckRow> DtcChecks => ElmFaultSnapshot is { } f
        ? DtcGuide.ForCodes(VisitReport.AllCodes(VisitReport.FromElm(f))).Select(x => new DtcCheckRow(x.Check.Id, x.Check.Title,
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
            vm.VisitStatus = "Gespeichert: " + path + ". Mit Doppelklick im Browser öffnen; zum Drucken oder als PDF über das Druckmenü des Browsers.";
        }
        catch (Exception ex) { vm.VisitStatus = "Nicht gespeichert · " + ex.Message; }
    }
}

public sealed record PictureRow(string Title, string Text, string Next, Avalonia.Media.IBrush Color, string LevelText);

public sealed record DtcCheckRow(string Id, string Title, string Why, string Setup);
