using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private string _logName="",_logIgnition="",_logNote="",_logSupply="",_logSignals="",_logA="",_logB="",_logStatus="";
    private int _logLever,_logFunction,_logStop;
    private bool _logConfirmed,_logExpanded,_logEditing;
    private SupplyReplay? _logSnapshot;
    private bool _seriesChanged;
    private static readonly string[] LeverValues=["unknown","on","off"];
    private static readonly string[] FunctionValues=["unknown","working","failed"];
    private static readonly string[] StopValues=["none","supply","open-timeout","communication","release"];
    public string[] LogLeverLabels { get; }=["unbekannt","EIN","AUS"];
    public string[] LogStopLabels { get; }=["Kein Stopp eingetragen","Versorgung unklar","Timeout beim Öffnen","Kommunikationsabbruch","Freigabe ungeklärt"];

    public string LogName {get=>_logName;set=>LogInput(ref _logName,value);}
    public string LogIgnition {get=>_logIgnition;set=>LogInput(ref _logIgnition,value);}
    public string LogNote {get=>_logNote;set=>LogInput(ref _logNote,value);}
    public string LogSupply {get=>_logSupply;set{LogInput(ref _logSupply,value);Notify(nameof(CanCopySeries));}}
    public bool HasLogSnapshot=>_logSnapshot!=null;
    public bool CanCopySeries=>!HardwareBusy && HasSupply && !HasLogSnapshot && string.IsNullOrWhiteSpace(LogSupply);
    public string LogSnapshotSummary => _logSnapshot is not { } s ? "" : SnapshotSummary(s, _seriesChanged);
    internal static string SnapshotSummary(SupplyReplay s, bool seriesChanged) =>
        $"Momentaufnahme · {s.Label} · {s.Summary}\nLetzte Probe · {s.Points[^1].Utc?.ToString("O") ?? "Zeit unbekannt"} · {s.NextCheck}" +
        (seriesChanged ? "\nDie Messreihe wurde danach geändert oder geleert. Diese Kopie bleibt unverändert." : "");
    public ICommand CopySeriesCommand {get;private set;}=null!;
    public ICommand RemoveSeriesCommand {get;private set;}=null!;
    public string LogSignals {get=>_logSignals;set=>LogInput(ref _logSignals,value);}
    public string LogA {get=>_logA;set=>LogInput(ref _logA,value);}
    public string LogB {get=>_logB;set=>LogInput(ref _logB,value);}
    public int LogLever {get=>_logLever;set {if(value>=0 && value<LeverValues.Length)LogInput(ref _logLever,value);}}
    public int LogFunction {get=>_logFunction;set {if(value>=0 && value<FunctionValues.Length)LogInput(ref _logFunction,value);}}
    public int LogStop {get=>_logStop;set {if(value>=0 && value<StopValues.Length)LogInput(ref _logStop,value);}}
    public bool LogEditing {get=>_logEditing;set=>LogInput(ref _logEditing,value);}
    public bool LogExpanded {get=>_logExpanded;set {_logExpanded=value;Notify();if(!value)LogConfirmed=false;}}
    public bool LogConfirmed {get=>_logConfirmed;set {_logConfirmed=value && LogDraft!=null;Notify();}}
    public string LogStatus {get=>_logStatus;internal set {_logStatus=value;Notify();}}
    public StandSessionReview? LogReview {get;private set;}
    private StandSession[]? _reviewedPair;
    public bool CanGuidePair => _reviewedPair != null;
    internal StandSession? LogDraft {get;private set;}
    public bool HasLogDraft=>LogDraft!=null;
    public bool HasLogReview=>LogReview!=null;
    public bool CanShowLogSignals=>LogReview?.Signals!=null;
    public string LogContext=>LogReview is {} r?r.Label+(r.VehicleProfileId==null?"":" · Profil "+r.VehicleProfileId):"";
    public string LogSummary=>LogReview is {} r?"A   "+r.A.Summary+(r.B==null?"":"\n\nB   "+r.B.Summary):"";
    public string LogOverview
    {
        get
        {
            if(LogReview is not {} r)return "";
            static string Line(StandObservation entry)
            {
                string values=entry.Supply switch
                {
                    null=>"Spannung offen",
                    {Min:null}=>"kein Messwert",
                    var s when s.Min==s.Max=>SupplyReplay.Voltage(s.Min),
                    var s=>SupplyReplay.Voltage(s.Min)+" – "+SupplyReplay.Voltage(s.Max)
                };
                return $"{entry.CycleId}   ·   Hebel {entry.Lever}   ·   GRA {entry.Function}   ·   {values}"+
                    (entry.HasStop?"   ·   Stopp":"");
            }
            return "A   "+Line(r.A)+(r.B==null?"":"\nB   "+Line(r.B));
        }
    }
    public string LogFindings=>LogReview is {} r
        ? string.Join("\n",r.StopChecks.Skip(1).Select(c=>c.Summary).Concat(r.Findings).Prepend(r.NextCheck)):"";

    public ICommand LogNowCommand {get;private set;}=null!;
    public ICommand LogPreviewCommand {get;private set;}=null!;
    public ICommand LogDemoCommand {get;private set;}=null!;
    public ICommand LogReadCommand {get;private set;}=null!;
    public ICommand LogMonitorCommand {get;private set;}=null!;
    public ICommand LogResetCommand {get;private set;}=null!;
    public ICommand OpenStandLogCommand {get;private set;}=null!;

    private void LogInput<T>(ref T field,T value,[CallerMemberName] string? name=null)
    {
        if(EqualityComparer<T>.Default.Equals(field,value))return;
        field=value;
        Notify(name);
        ResetLogResult();
    }

    private void InitializeStandLog()
    {
        CopySeriesCommand=new ActionCommand(_=>
        {
            if(!CanCopySeries || CurrentSupply is not {} series)return;
            try
            {
                if(HistoryVehicle==null)throw new InvalidOperationException("Zuerst das Fahrzeugprofil in der Historie wählen.");
                SetLogSnapshot(SupplyReplay.FromSeries(series));
            }
            catch(Exception ex){ResetLogResult("Keine Übernahme · "+ex.Message);}
        });
        RemoveSeriesCommand=new ActionCommand(_=>SetLogSnapshot(null));
        OpenStandLogCommand=new ActionCommand(_=>{LogExpanded=true;Page=5;});
        LogNowCommand=new ActionCommand(_=>LogIgnition=DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",System.Globalization.CultureInfo.InvariantCulture));
        LogResetCommand=new ActionCommand(_=>
        {
            SetLogSnapshot(null);
            LogName=LogIgnition=LogNote=LogSupply=LogSignals=LogA=LogB="";
            LogLever=LogFunction=LogStop=0;
            ResetLogResult();
        });
        LogDemoCommand=new ActionCommand(_=>
        {
            LogEditing=false;
            LogA=LogB="";
            ReviewLog(StandSessions.Example("A"),StandSessions.Example("B"));
        });
        LogReadCommand=new ActionCommand(_=>
        {
            try
            {
                var a=StandSessions.Load(LogA);
                var b=string.IsNullOrWhiteSpace(LogB)?null:StandSessions.Load(LogB);
                ReviewLog(a,b);
            }
            catch(Exception ex){ResetLogResult("Keine Auswertung · "+ex.Message);}
        });
        LogPreviewCommand=new ActionCommand(_=>
        {
            try
            {
                if(HasLogSnapshot && !string.IsNullOrWhiteSpace(LogSupply))
                    throw new InvalidOperationException("Nur eine Spannungsquelle zuordnen.");
                var session=StandSessions.Create(VehicleId(),LogName,string.IsNullOrWhiteSpace(LogIgnition)?null:LogIgnition,
                    LeverValues[LogLever],FunctionValues[LogFunction],StopValues[LogStop],LogNote,
                    string.IsNullOrWhiteSpace(LogSupply)?_logSnapshot:SupplyReplay.Load(LogSupply),
                    string.IsNullOrWhiteSpace(LogSignals)?null:GraCycles.Load(LogSignals));
                SetLog(StandSessions.Review(session),session);
            }
            catch(Exception ex){ResetLogResult("Keine Vorschau · "+ex.Message);}
        });
        LogMonitorCommand=new ActionCommand(_=>
        {
            if(LogReview?.Signals is not {} comparison)return;
            ShowPair(comparison);
            Page=8;
        });
    }

    private void SetLogSnapshot(SupplyReplay? snapshot)
    {
        _logSnapshot=snapshot;
        _seriesChanged=false;
        Notify(nameof(HasLogSnapshot));
        Notify(nameof(CanCopySeries));
        Notify(nameof(LogSnapshotSummary));
        ResetLogResult();
    }

    private void SeriesChanged()
    {
        Notify(nameof(CanCopySeries));
        if(!HasLogSnapshot)return;
        _seriesChanged=true;
        Notify(nameof(LogSnapshotSummary));
        if(HasLogDraft)ResetLogResult("Messreihe geändert. Momentaufnahme erneut prüfen.");
    }

    internal void ResetLogResult(string message="")=>SetLog(null,null,message);
    private void ReviewLog(StandSession a, StandSession? b) =>
        SetLog(StandSessions.Review(a, b), pair: b == null ? null : [a, b]);

    internal void GuideLogPair()
    {
        // Use the reviewed snapshots even if either file changed on disk.
        if (_reviewedPair == null) return;
        try
        {
            _ = StandHistory.ShowForProfile(StandSeries.Review(_reviewedPair), HistoryVehicle?.Id);
            Page = 2;
        }
        catch (InvalidDataException ex) { LogStatus = ex.Message; }
    }

    private void SetLog(StandSessionReview? result,StandSession? draft=null,string status="", StandSession[]? pair=null)
    {
        LogReview=result;
        _reviewedPair=pair;
        Notify(nameof(CanGuidePair));
        LogDraft=draft;
        LogConfirmed=false;
        LogStatus=status;
        foreach(var name in new[]{nameof(LogReview),nameof(HasLogReview),nameof(HasLogDraft),nameof(CanShowLogSignals),
            nameof(LogContext),nameof(LogOverview),nameof(LogSummary),nameof(LogFindings)})Notify(name);
    }

    public StandSession ConfirmedLog() => RequireConfirmedLog(LogConfirmed,LogDraft,HistoryVehicle?.Id);

    internal static StandSession RequireConfirmedLog(bool confirmed, StandSession? draft, string? profileId)
    {
        if(!confirmed || draft==null || draft.VehicleProfileId!=profileId)
            throw new InvalidOperationException("Vorschau und Profilzuordnung bitte bestätigen.");
        return draft;
    }
}
