using OBDetektiv.Core;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

// Fault-code history: every real fault-memory reading is kept locally (per vehicle profile) and
// compared with the earlier ones: new, staying, back after clearing, pending to confirmed, gone.
public sealed partial class MainViewModel
{
    private FaultHistoryResult? _faultHistory;
    private string _faultHistoryStatus = "";
    internal Func<string> FaultHistoryRoot { get; set; } = () => FaultHistoryStore.Root;
    internal FaultHistoryStore FaultHistoryStoreFactory() => FaultHistoryStore.ForProfile(FaultHistoryRoot(), HistoryVehicle?.Id);
    internal FaultHistoryResult? FaultHistoryData => _faultHistory;
    public bool HasFaultHistory => _faultHistory is { Readings: > 0 };
    public string FaultHistoryStatus { get => _faultHistoryStatus; set { _faultHistoryStatus = value; Notify(); } }
    public IReadOnlyList<FaultHistoryRow> FaultHistoryRows => _faultHistory is { } h
        ? h.Codes.Select(c => new FaultHistoryRow($"{c.Code} · {c.Title}", string.Join(" ", c.Marks), c.Text, FaultLevelBrush(c.Level))).ToArray() : [];
    public string FaultHistoryHeadline => _faultHistory is { } h
        ? (h.Simulated ? "SIMULATION · " : "") + $"{h.Readings} Lesung(en) verglichen. {FaultHistory.Legend}." +
          (h.Codes.Count == 0 ? " In den gelesenen Listen kein Code erfasst." : "") + (h.Readings == 1 ? " Für einen Vergleich ist eine zweite Lesung nötig." : "")
        : "";
    public ICommand FaultHistoryEvaluateCommand { get; private set; } = null!;
    public ICommand FaultHistorySimulateCommand { get; private set; } = null!;

    internal static Avalonia.Media.IBrush FaultLevelBrush(FindingLevel level) => level switch
    {
        FindingLevel.Abnormal => Avalonia.Media.Brushes.DarkOrange, FindingLevel.Notice => Avalonia.Media.Brushes.Goldenrod,
        FindingLevel.Normal => Avalonia.Media.Brushes.SeaGreen, _ => Avalonia.Media.Brushes.SlateGray
    };

    private void InitializeFaultHistory()
    {
        FaultHistoryEvaluateCommand = new ActionCommand(_ =>
        {
            if (HardwareBusy) return;
            PrepareVisit(VisitOrigin.Experimental);
            EvaluateFaultHistory();
        });
        FaultHistorySimulateCommand = new ActionCommand(_ =>
        {
            if (HardwareBusy) return;
            PrepareVisit(VisitOrigin.Example);
            SetFaultHistory(FaultHistory.Analyze(FaultHistoryLab.Series()));
            FaultHistoryStatus = "SIMULATION · erfundener Verlauf über vier Termine. Wird nicht gespeichert.";
        });
        FaultHistoryStatus = FaultHistoryCountText();
    }

    private string FaultHistoryCountText()
    {
        try
        {
            int n = FaultHistoryStoreFactory().Count;
            return n == 0 ? "Noch keine Fehlerspeicher-Lesung im Verlauf. Jede echte Lesung wird lokal abgelegt (ohne Fahrgestellnummer)."
                : $"{n} Fehlerspeicher-Lesung(en) im Verlauf.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return "Verlaufsordner nicht lesbar · " + ex.Message; }
    }

    internal void EvaluateFaultHistory()
    {
        try
        {
            var (readings, skipped) = FaultHistoryStoreFactory().LoadAll();
            SetFaultHistory(readings.Count == 0 ? null : FaultHistory.Analyze(readings));
            FaultHistoryStatus = readings.Count == 0 && skipped == 0 ? FaultHistoryCountText()
                : $"{readings.Count} Lesung(en) ausgewertet" + (skipped > 0 ? $", {skipped} ungeeignete Datei(en) übersprungen" : "") + ".";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            SetFaultHistory(null);
            FaultHistoryStatus = "Verlauf nicht auswertbar · " + ex.Message;
        }
    }

    // Called after every fault reading that delivered a result; simulations never enter the store.
    private void RememberFaults(ElmFaultResult result, bool simulated)
    {
        if (simulated || !VehicleHistoryAutoSave || FaultHistory.FromElm(result, false) is not { } reading) return;
        try
        {
            FaultHistoryStoreFactory().Add(reading);
            EvaluateFaultHistory();
            FaultHistoryStatus = "Lesung im Fehlercode-Verlauf abgelegt. " + FaultHistoryStatus;
            RefreshGarage();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { FaultHistoryStatus = "Nicht im Verlauf abgelegt · " + ex.Message; }
    }

    internal void FaultHistoryProfileChanged()
    {
        SetFaultHistory(null);
        FaultHistoryStatus = FaultHistoryCountText();
    }

    private void SetFaultHistory(FaultHistoryResult? r)
    {
        _faultHistory = r; Notify(nameof(FaultCards));
        foreach (var n in new[] { nameof(HasFaultHistory), nameof(FaultHistoryRows), nameof(FaultHistoryHeadline) }) Notify(n);
        NotifyVisit();
    }
}

public sealed record FaultHistoryRow(string Code, string Marks, string Text, Avalonia.Media.IBrush Accent);
