using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

// Read-only presentation of a single evidence revision. No adapter, file picker or navigation.
public sealed class VisitReportViewModel
{
    private readonly VisitReportInput _input;
    internal VisitReportViewModel(VisitReportInput input, VisitAnalysisViewModel analysis)
    {
        _input = input;
        Picture = OverallPicture.Build(input, analysis.Result);
    }

    internal OverallPictureResult Picture { get; }

    // Checks that fit the fault codes read at this visit, with a button that sets the check up.
    public IReadOnlyList<DtcCheckRow> DtcChecks => _input.Context?.Reading is { } f
        ? DtcGuide.ForCodes(VisitReport.AllCodes(f.Sections)).Select(x => new DtcCheckRow(x.Check.Id, x.Check.Title,
            "Zu " + string.Join(", ", x.Codes) + ": " + x.Check.Why, "Vorbereitung: " + x.Check.Setup)).ToArray()
        : [];
    public bool HasDtcChecks => DtcChecks.Count > 0;

    public string PictureHeadline => Picture.Headline;
    // Only what needs attention; the unremarkable points are counted below instead of listed.
    private PictureRow[]? _items;
    public IReadOnlyList<PictureRow> PictureItems => _items ??= Picture.Priorities.Take(12).Select(PictureLine).ToArray();

    internal static PictureRow PictureLine(PictureItem item)
    {
        var (color, label) = item.Level switch
        {
            FindingLevel.Abnormal => ("#D9534F", "auffällig"),
            FindingLevel.Notice => ("#E0A21A", "beobachten"),
            _ => ("#3BB273", "unauffällig")
        };
        return new(item.Source + " · " + item.Topic, item.Text,
            item.NextStep is { Length: > 1 } next ? "Nächster Schritt: " + next : "",
            Avalonia.Media.SolidColorBrush.Parse(color), label);
    }
    public bool PictureHasItems => PictureItems.Count > 0;
    public string PictureEmptyText => PictureHasItems ? "" : Picture.Covered.Count > 0 ? "Nichts, das sofort Aufmerksamkeit braucht." : "Sobald du Fehlerspeicher, Fahrzeugdaten oder Live-Werte liest (oder ein Beispiel ohne Auto lädst), erscheint hier alles in einer Liste, das Dringendste zuerst.";
    public string PictureCoverage => (Picture.Covered.Count > 0 ? "Geprüft: " + string.Join(", ", Picture.Covered) + $". Unauffällig: {Picture.Items.Count(i => i.Level == FindingLevel.Normal)} Prüfpunkte." : "") +
        (Picture.Priorities.Count switch
        {
            13 => " Ein weiterer Punkt im Diagnosebericht.",
            var count when count > 13 => $" Weitere {count - 12} Punkte im Diagnosebericht.",
            _ => ""
        }) +
        (Picture.Missing.Count > 0 ? (Picture.Covered.Count > 0 ? "\n" : "") + "Noch offen: " + string.Join("; ", Picture.Missing) + "." : "");

    private IReadOnlyList<VisitFaultSection>? FaultSections => _input.Faults;
    private bool VisitSimulated => _input.FaultsSimulated;
    public bool HasFaultResult => FaultSections != null;
    public IReadOnlyList<FaultCardRow> FaultCards => FaultSections is { } s
        ? WorkshopNote.Cards(s).Select(c => new FaultCardRow(c.Code + " · " + c.Title, c.Status, c.Urgency.Label, c.Urgency.Advice, c.Hint,
            UrgencyBrush(c.Urgency.Level), _input.FaultHistory?.Simulated == VisitSimulated ? FaultHistory.CardText(_input.FaultHistory, c.Code) : "")).ToArray() : [];
    public string FaultHeadline
    {
        get
        {
            if (FaultSections is not { } sections) return "";
            int count = VisitReport.AllCodes(sections).Count;
            return (VisitSimulated ? "SIMULATION · erfundene Antwort, nur zum Ausprobieren der Anzeige. " : "") +
                (count == 0 ? "In den gelesenen Listen kein Code." : $"{count} Code(s) gelesen, dringendste zuerst.") +
                (sections.Any(s => !s.Read) ? " Fehlerspeicher unvollständig." : "") +
                (_input.Context?.Reading?.CapturedUtc is { } t ? $" Gelesen {t.ToLocalTime():dd.MM.yyyy HH:mm}." : "") +
                " Nur Motorsteuergerät, kein vollständiger Fahrzeugscan. " + _input.Context?.LastAttempt;
        }
    }
    private static Avalonia.Media.IBrush UrgencyBrush(UrgencyLevel level) => level switch
    {
        UrgencyLevel.Stop => Avalonia.Media.Brushes.Crimson, UrgencyLevel.Soon => Avalonia.Media.Brushes.DarkOrange,
        UrgencyLevel.Emission => Avalonia.Media.Brushes.Goldenrod, UrgencyLevel.Plan => Avalonia.Media.Brushes.SeaGreen,
        _ => Avalonia.Media.Brushes.SlateGray
    };
}
