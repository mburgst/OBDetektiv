using OBDetektiv.Core;
using Avalonia.Media;
using System.Globalization;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed record MonitorCell(string Text, IBrush Fill, IBrush Ink, IBrush Outline, string Detail);
public sealed record MonitorTrack(string Name, MonitorCell[] A, MonitorCell[] B, string Status, string Detail, bool Attention)
{
    public int FirstSpan=>B.Length==0?3:1;
    private static readonly IBrush Active = Brush.Parse("#54D9C2"), Inactive = Brush.Parse("#314A65"),
        Missing = Brush.Parse("#584873"), Difference = Brush.Parse("#FFC354"), Dark = Brush.Parse("#102337");

    public static MonitorTrack From(GraComparisonRow row)
    {
        string name = row.Module+"   "+(row.Step switch { "brake-light"=>"Bremslicht", "brake-pedal"=>"Bremspedal",
            "on"=>"EIN","off"=>"AUS", _=>row.Step.ToUpperInvariant() });
        MonitorCell[] Cells(GraTrack? track) => DigitalSignals.Phases.Select((phase,i)=>
        {
            var point=track?.Points[i];
            var active=point?.Active;
            var text=active switch {true=>"an",false=>"aus",_=>point==null?"–":"?"};
            var fill=active switch {true=>Active,false=>Inactive,_=>Missing};
            string caption=point==null?"Spur fehlt":$"{point.Milliseconds} ms · {point.Quality}";
            return new MonitorCell(text,fill,active==true?Dark:Brushes.White,
                row.ChangedPhases.Contains(phase)?Difference:fill,caption);
        }).ToArray();
        var a=Cells(row.A);
        var b=row.State=="single"?[]:Cells(row.B);
        string status=row.ComparisonState switch
        {
            "changed"=>"verschieden", "same" when row.A!.State!="expected"=>"gleich auffällig",
            "same"=>"gleich", "blocked"=>"gesperrt",
            "incomplete"=>row.ChangedPhases.Length>0?"Teildifferenz":"Lücke",
            _=>row.A?.State switch {"expected"=>"erwartet","unchanged"=>"konstant","missing"=>"Lücke",_=>"abweichend"}
        };
        static string Pattern(string state)=>state switch {"expected"=>"erwartet","unchanged"=>"konstant","missing"=>"Lücke",_=>"abweichend"};
        static string Detail(string slot,GraTrack? track,MonitorCell[] cells) => track==null?$"{slot} · Spur fehlt":
            $"{slot} · {track.Binding.DefinitionId} · aktiv bei {(track.Binding.ActiveHigh?1:0)} · {Pattern(track.State)}   |   "+
            string.Join("   /   ",cells.Select(c=>c.Detail));
        string detail=(row.Reason==null?"":row.Reason+"\n")+Detail("A",row.A,a);
        if(b.Length>0)detail+="\n"+Detail("B",row.B,b);
        return new(name,a,b,status,detail,row.ComparisonState is "changed" or "blocked" or "incomplete" ||
            row.A?.State!="expected" || row.B is { State:not "expected" });
    }
}

public sealed partial class MainViewModel
{
    private MonitorTrack[] _monitorTracks=[];
    private MonitorTrack? _selectedTrack;
    private (GraCapture Capture, DefinitionCatalog Catalog)? _singleInput;
    private int _cycleDemo, _cycleReport;
    private bool _attentionOnly;
    // Each confirmation belongs to just one draft, even if a later edit is confirmed again.
    internal object? CycleConfirmation { get; private set; }
    private string _cycleA="",_cycleB="",_cycleId="",_cycleVoltage="",_cycleFileStatus="";
    public string[] CycleExamples { get; }=GraCycleLab.Cases.Select(c=>c.Label).ToArray();
    public string[] CycleReports { get; }=["GRA unbekannt","GRA funktionierte","GRA ausgefallen"];
    public int CycleDemo { get=>_cycleDemo; set { if(value>=0 && value<CycleExamples.Length && value!=_cycleDemo){_cycleDemo=value; Notify(); ClearMonitor();} } }
    public string CycleA { get=>_cycleA; set { if(value!=_cycleA){_cycleA=value; Notify(); ClearMonitor();} } }
    public string CycleB { get=>_cycleB; set { if(value!=_cycleB){_cycleB=value; Notify(); ClearMonitor();} } }
    public int CycleReport { get=>_cycleReport; set { _cycleReport=value; Notify(); ConfirmCycle=false; } }
    public string CycleId { get=>_cycleId; set { _cycleId=value; Notify(); ConfirmCycle=false; } }
    public string CycleVoltage { get=>_cycleVoltage; set { _cycleVoltage=value; Notify(); ConfirmCycle=false; } }
    public bool ConfirmCycle
    {
        get => CycleConfirmation != null;
        set
        {
            CycleConfirmation = value ? CycleConfirmation ?? new object() : null;
            Notify();
            CycleFileStatus="";
        }
    }
    public string CycleFileStatus { get=>_cycleFileStatus; set { _cycleFileStatus=value; Notify(); } }
    public bool CanPackCycle=>_singleInput!=null;
    public string CycleTarget=>_singleInput?.Capture.Source=="simulation"?"Simulation ohne Profil":HistoryReferenceTarget;
    public string MonitorStatus { get; private set; }="Offline · Beispiel simulieren oder gespeicherte Zündzyklen öffnen.";
    public string MonitorContext { get; private set; }="";
    public string MonitorNext { get; private set; }="";
    public string MonitorEvidence { get; private set; }="";
    public bool HasMonitor=>_monitorTracks.Length>0;
    public bool MonitorPair { get; private set; }
    public GraCycleComparison? MonitorComparison { get; private set; }
    public string MonitorPlan=>MonitorComparison?.Plan is {} plan
        ? $"{plan.Complete} von {plan.Planned} geplanten Spuren vergleichbar · "+plan.FunctionContext : "";
    public string MonitorOpen=>MonitorComparison?.Plan is {} plan
        ? string.Join("\n",plan.Contrasts.Select(c=>c.Finding).Concat(plan.Open.Select(p=>"• "+p))) : "";
    public int MonitorFirstSpan=>MonitorPair?1:3;
    public MonitorTrack[] MonitorRows=>AttentionOnly?_monitorTracks.Where(t=>t.Attention).ToArray():_monitorTracks;
    public bool AttentionOnly { get=>_attentionOnly; set { _attentionOnly=value; Notify(); RefreshMonitorRows(); } }
    public MonitorTrack? SelectedTrack { get=>_selectedTrack; set { _selectedTrack=value; Notify(); Notify(nameof(MonitorDetail)); } }
    public string MonitorDetail=>SelectedTrack?.Detail??(MonitorRows.Length==0?"Keine auffälligen Spuren.":"Spur für Phasenzeiten und Qualität auswählen.");
    public ICommand ShowGraCommand { get; private set; }=null!;
    public ICommand SimulateCyclesCommand { get; private set; }=null!;
    public ICommand LoadCyclesCommand { get; private set; }=null!;

    private void InitializeMonitor()
    {
        ShowGraCommand=new ActionCommand(_=>
        {
            if(_gra is not { } review || review.Tracks.Length==0)return;
            ShowSingle(review,"Einzelaufnahme aus UDS · "+(review.CapturedUtc??"Zeit unbekannt"),GraEcus,_graInput);
            Page=8;
        });
        SimulateCyclesCommand=new ActionCommand(_=>ShowPair(GraCycleLab.Run(GraCycleLab.Cases[CycleDemo].Id)));
        LoadCyclesCommand=new ActionCommand(_=>
        {
            try
            {
                var a=GraCycles.Load(CycleA);
                if (a.Context.VehicleProfileId is { } profile && profile != HistoryVehicle?.Id)
                    throw new InvalidDataException("Das passende Fahrzeugprofil auswählen.");
                if(string.IsNullOrWhiteSpace(CycleB))
                {
                    var review=GraCycles.Review(a);
                    ShowSingle(review,Describe("A",a.Context,a.Capture.CapturedUtc),
                        ReportJson.Serialize(new{a.Context,review.Identities,review.BrakeComparison,review.BrakeDifferences}),null);
                }
                else ShowPair(GraCycles.Compare(a,GraCycles.Load(CycleB)));
            }
            catch(Exception ex){ClearMonitor("Keine Auswertung · "+ex.Message);}
        });
    }

    private static string Describe(string slot,GraCycleContext ctx,string? utc)
    {
        string reported=ctx.ReportedCruise switch {"working"=>"funktionierte","failed"=>"ausgefallen",_=>"unbekannt"};
        string supply=ctx.SupplyVolts is decimal value?value+" V":"Spannung offen";
        return $"{slot}   {ctx.CycleId}   ·   {utc??"Zeit unbekannt"}   ·   {supply}   ·   GRA {reported}";
    }

    public string SeriesSummary { get; private set; } = "";
    public bool HasSeries => SeriesSummary.Length > 0;
    internal void ShowCycleSeries(string[] paths)
    {
        ClearMonitor("Zyklusserie · erster vollständiger, zugeordneter Zyklus je Signal als Vergleichsbasis.");
        var series = GraCycleSeries.Load(paths);
        if (series.ProfileId != null && series.ProfileId != HistoryVehicle?.Id)
            throw new InvalidDataException("Das passende Fahrzeugprofil auswählen.");
        SeriesSummary = series.Summary;
        Notify(nameof(SeriesSummary));
        Notify(nameof(HasSeries));
    }

    private void ShowPair(GraCycleComparison result)
    {
        var a=result.A;
        var b=result.B;
        string context=Describe("A",a.Context,a.CapturedUtc)+"\n"+Describe("B",b.Context,b.CapturedUtc);
        string status=$"{result.Changed} verschieden   ·   {result.Same} gleich   ·   {result.Incomplete} lückenhaft   ·   {result.Blocked} gesperrt";
        SetMonitor(result.Source,status,context,result.NextCheck,ReportJson.Serialize(new{a,b,result.Limit}),result.Rows,result,null);
    }

    private void ShowSingle(GraReview review,string context,string evidence,(GraCapture,DefinitionCatalog)? input)
    {
        var rows=review.Tracks.OrderBy(t=>t.State=="expected").Select(t=>
            new GraComparisonRow(t.Signal.Channel,t.Signal.Step,t,null,"single",null,[],[]));
        SetMonitor(review.Source,"Einzelaufnahme",context,review.NextCheck,evidence,rows,null,input);
    }

    private void ClearMonitor(string message="Eingabe geändert · erneut auswerten.") =>
        SetMonitor("",message,"","","",[],null,null);

    private void SetMonitor(string source,string status,string context,string next,string evidence,
        IEnumerable<GraComparisonRow> rows,GraCycleComparison? comparison,(GraCapture,DefinitionCatalog)? input)
    {
        SeriesSummary = "";
        Notify(nameof(SeriesSummary));
        Notify(nameof(HasSeries));
        SetNextInvestigation(comparison?.Investigation);
        _singleInput=input;
        CycleId=""; CycleVoltage=""; CycleReport=0;
        MonitorComparison=comparison;
        MonitorPair=comparison!=null;
        MonitorStatus=(source switch {"simulation"=>"SIMULATION   ·   ","offline-unverified"=>"OFFLINE · ungeprüft   ·   ",_=>""})+status;
        MonitorContext=context;
        MonitorNext=next;
        MonitorEvidence=evidence;
        _monitorTracks=rows.Select(MonitorTrack.From).ToArray();
        AttentionOnly=false;
        foreach(var n in new[]{nameof(MonitorPair),nameof(MonitorFirstSpan),nameof(MonitorStatus),nameof(MonitorNext),nameof(MonitorContext),
            nameof(MonitorPlan),nameof(MonitorOpen),nameof(MonitorEvidence),nameof(HasMonitor),nameof(CanPackCycle),nameof(CycleTarget)})Notify(n);
    }

    private void RefreshMonitorRows()
    {
        Notify(nameof(MonitorRows));
        SelectedTrack=MonitorRows.FirstOrDefault();
    }

    public GraCycle PrepareCycle()
    {
        if(!ConfirmCycle || _singleInput is not {} input)throw new InvalidOperationException("Aufnahme und Standbedingungen bestätigen.");
        decimal? volts=null;
        if(!string.IsNullOrWhiteSpace(CycleVoltage))
        {
            if(!decimal.TryParse(CycleVoltage.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var parsed))
                throw new InvalidDataException("Spannung als Dezimalzahl eingeben oder leer lassen.");
            volts=parsed;
        }
        var reported=CycleReport switch {1=>"working",2=>"failed",_=>"unknown"};
        return GraCycles.Create(input.Capture,input.Catalog,input.Capture.Source=="simulation"?null:VehicleId(),CycleId,reported,volts);
    }
}
