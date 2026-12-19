using OBDetektiv.Core;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed record GraDisplayRow(string Name, string Before, string During, string After, string State);

public sealed partial class MainViewModel
{
    private GraReview? _gra;
    private (GraCapture Capture, DefinitionCatalog Catalog)? _graInput;
    private string _graStatus = "Offline · Szenario wählen oder vorhandene Antworten prüfen.";
    private int _graIndex;
    private string _graPath = "", _graDefinitions = "", _graResponder = "", _graPart = "", _graVersion = "", _graSoftware = "";

    public string[] GraScenarios { get; } = GraLab.Scenarios.Select(s => s.Label).ToArray();
    public int GraIndex
    {
        get => _graIndex;
        set { if (value >= 0 && value < GraScenarios.Length && value != _graIndex) { _graIndex = value; Notify(); ResetGra(); } }
    }
    public string GraPath { get => _graPath; set { _graPath = value; Notify(); ResetGra(); } }
    public string GraDefinitions { get => _graDefinitions; set { _graDefinitions = value; Notify(); ResetGra(); } }
    public string GraResponder { get => _graResponder; set { _graResponder = value; Notify(); ResetGra(); } }
    public string GraPart { get => _graPart; set { _graPart = value; Notify(); ResetGra(); } }
    public string GraSoftware { get => _graSoftware; set { _graSoftware = value; Notify(); ResetGra(); } }
    public string GraVersion { get => _graVersion; set { _graVersion = value; Notify(); ResetGra(); } }
    public string GraStatus => _graStatus;
    public bool HasGra => _gra != null;
    public bool HasGraTracks => _gra?.Tracks.Length > 0;
    public string GraDetails => _gra == null ? "" : ReportJson.Serialize(_gra);
    public string GraNext => _gra?.NextCheck ?? "";
    public string GraEcus => _gra == null ? "" : string.Join("\n", _gra.Identities.Select(m =>
        $"{(m.Module == "01" ? "Motor 01" : "Lenksäule 16")} · {m.Responder}   |   Teil {m.Part.Text ?? "?"}   |   " +
        (m.Software.Quality=="missing" ? "" : $"SW-Nr. {m.Software.Text ?? "?"}   |   ") +
        $"SW-Stand {m.Version.Text ?? "?"}   |   " +
        (m.Match switch { "exact-candidate" => "Profil passt formal", "incomplete" => "Kennung offen",
            "identity-mismatch" => "Profil passt nicht", _ => "ohne Katalog" })));

    public GraDisplayRow[] GraRows => _gra?.Tracks.Select(r =>
    {
        static string Phase(GraPoint p) => p.Active switch { true => "aktiv", false => "aus",
            null => p.Quality switch { "timeout" => "Timeout", "unsupported" => "n. unterst.", "pending" => "ausstehend", _ => "?" } };
        string step = r.Signal.Step switch { "brake-light" => "Bremslicht", "brake-pedal" => "Bremspedal",
            "on" => "EIN", "off" => "AUS", _ => r.Signal.Step.ToUpperInvariant() };
        return new GraDisplayRow($"{r.Signal.Channel}  {step}",Phase(r.Points[0]),Phase(r.Points[1]),Phase(r.Points[2]),
            r.State switch { "expected" => "wie erwartet", "missing" => "unvollständig", "unchanged" => "unverändert", _ => "abweichend" });
    }).ToArray() ?? [];

    public ICommand GraSimulateCommand { get; private set; } = null!;
    public ICommand GraImportCommand { get; private set; } = null!;
    public ICommand GraIdentifyCommand { get; private set; } = null!;

    private void InitializeGra()
    {
        InitializeMonitor();
        GraSimulateCommand = new ActionCommand(_ => EvaluateGra(() => GraLab.Run(GraLab.Scenarios[GraIndex].Id)));
        GraImportCommand = new ActionCommand(_ => EvaluateGra(() =>
        {
            var capture=GraRecording.ReadCapture(GraPath);
            var catalog=GraRecording.LoadCatalog(GraDefinitions);
            var review=GraRecording.Review(capture,catalog);
            if(catalog!=null)_graInput=(capture,catalog);
            return review;
        }));
        GraIdentifyCommand = new ActionCommand(_ => EvaluateGra(() =>
            GraRecording.MotorPreview(GraResponder,GraPart,GraSoftware,GraVersion,GraDefinitions)));
    }

    private void ResetGra()
    {
        _graInput=null;
        SetGra(null, "Eingabe geändert · erneut auswerten.");
    }
    private void EvaluateGra(Func<GraReview> evaluate)
    {
        _graInput=null;
        try
        {
            var review = evaluate();
            var source = review.Source == "simulation" ? "SIMULATION" : "OFFLINE · ungeprüft";
            var brake = review.BrakeComparison switch { "agree" => "beide Bremskanäle gleich",
                "incomplete" when review.BrakeDifferences.Length > 0 => "Bremskanäle weichen ab · Phasen fehlen",
                "disagree" => "Bremskanäle weichen ab", "incomplete" => "Bremsphasen lückenhaft", _ => "kein Bremspaar" };
            SetGra(review, $"{source} · {brake} · keine Live-Freigabe");
        }
        catch (Exception ex) { SetGra(null, "Keine Auswertung · " + ex.Message); }
    }

    private void SetGra(GraReview? review, string status)
    {
        _gra = review;
        _graStatus = status;
        foreach (var name in new[]{nameof(GraStatus),nameof(GraNext),nameof(GraEcus),nameof(GraRows),
            nameof(HasGra),nameof(HasGraTracks),nameof(GraDetails)}) Notify(name);
    }
}
