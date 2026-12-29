using System.Diagnostics;
using System.Windows.Input;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public IReadOnlyList<string> DigitalStepOptions=>DigitalSignals.Steps;
    public string[] DigitalValueOptions {get;}=["Unbekannt / nicht erfasst","0 · inaktiv","1 · aktiv","Nicht unterstützt (gemeldet)"];
    public string[] DigitalZoomOptions {get;}=["1× · Gesamt","2×","5×","10×"];
    private int _digitalStepIndex=3,_digitalColumnIndex,_digitalEngineIndex,_digitalZoomIndex;
    private double _digitalPan;
    private DigitalCapture _digitalCapture=DigitalSignals.Empty("resume");
    private DigitalReview _digitalReview=DigitalSignals.Review(DigitalSignals.Empty("resume"));
    private DigitalWindow? _digitalView;
    private readonly Stopwatch _digitalClock=new();
    private bool _digitalEditable;
    private string _digitalStatus="Neue manuelle Prüfung starten oder Beispiel laden. Kein Fahrzeugzugriff.";
    public int DigitalStepIndex{get=>_digitalStepIndex;set{if(value<0||value>=DigitalStepOptions.Count||value==_digitalStepIndex)return;_digitalStepIndex=value;Notify();}}
    public int DigitalColumnIndex{get=>_digitalColumnIndex;set{if(value<0||value>=DigitalValueOptions.Length)return;_digitalColumnIndex=value;Notify();}}
    public int DigitalEngineIndex{get=>_digitalEngineIndex;set{if(value<0||value>=DigitalValueOptions.Length)return;_digitalEngineIndex=value;Notify();}}
    public int DigitalZoomIndex{get=>_digitalZoomIndex;set{if(value<0||value>=DigitalZoomOptions.Length||value==_digitalZoomIndex)return;_digitalZoomIndex=value;Notify();RefreshDigitalWindow();}}
    public double DigitalPan{get=>_digitalPan;set{if(!double.IsFinite(value))return;_digitalPan=Math.Clamp(value,0,100);Notify();RefreshDigitalWindow();}}
    public DigitalWindow? DigitalView=>_digitalView;
    public bool DigitalEditable=>_digitalEditable;
    public bool DigitalColumnEnabled=>_digitalEditable&&!DigitalSignals.Pedal(_digitalCapture.Step);
    public string DigitalHeading=>$"{_digitalCapture.Step.ToUpperInvariant()} · {_digitalCapture.Source} · {_digitalCapture.Samples.Count} Stichproben";
    public string DigitalLaneText=>DigitalSignals.Pedal(_digitalCapture.Step)?"STG 01: obere Linie = aktiv, untere = inaktiv":"Obere Spur: STG 16 · untere Spur: STG 01 · je Spur oben = aktiv, unten = inaktiv";
    public string DigitalTimeText=>WindowTime(_digitalView);
    internal static string WindowTime(DigitalWindow? window)=>window is null?"–":$"{window.Start/1000.0:F2} – {window.End/1000.0:F2} s · orange Linie = Phasenmarkierung · × = unbekannt · □ = nicht unterstützt gemeldet";
    public string DigitalMarkers=>DigitalSignals.PhaseSummary(_digitalReview);
    public string DigitalStatus{get=>_digitalStatus;private set{_digitalStatus=value;Notify();}}
    private int DigitalPhase=>_digitalCapture.Samples.Count(s=>s.Marker!="none");
    public bool DigitalCanMark=>_digitalEditable&&DigitalPhase<3;
    public string DigitalNextPhase=>DigitalPhase switch{0=>"1 · Vorher erfassen",1=>"2 · Während erfassen",2=>"3 · Nachher erfassen",_=>"Phasen vollständig"};
    public string DigitalPhaseHint=>DigitalPhase switch {0=>"Ausgangszustand erfassen. Bei AUS-Prüfung zunächst EIN bestätigen.",1=>"Bedienelement betätigen; angezeigte Zustände ablesen und eintragen.",2=>_digitalCapture.Step is "on" or "off"?"Schalter in neuer Raststellung belassen; Zustand erneut erfassen.":"Bedienelement loslassen; Rückkehr des Signals erfassen.",_=>"Phasen vollständig. Bei Bedarf weitere Stichproben erfassen, dann Prüfung beenden."};
    public string DigitalFinding=>_digitalReview.PhaseFinding is { } f?$"{f.Result}\nNächster Schritt: {f.NextCheck}":"Noch keine vollständige Phasenauswertung.";
    public IReadOnlyList<DigitalTrackStats> DigitalTracks=>_digitalReview.Tracks;
    public string DigitalLimitation=>_digitalReview.Limitation;
    public ICommand DigitalStartCommand{get;private set;}=null!;
    public ICommand DigitalDemoCommand{get;private set;}=null!;
    public ICommand DigitalPhaseCommand{get;private set;}=null!;
    public ICommand DigitalSampleCommand{get;private set;}=null!;
    public ICommand DigitalStopCommand{get;private set;}=null!;
    private void InitializeDigital()
    {
        DigitalStartCommand=new ActionCommand(_=>{if(_digitalEditable)return;_digitalEditable=true;_digitalClock.Restart();SetDigital(DigitalSignals.BeginManualEntry(DigitalStepOptions[DigitalStepIndex]));DigitalStatus="Manuelle Prüfung gestartet. Abgelesene Zustände oder ausdrücklich gemeldete Nichtunterstützung erfassen.";});
        DigitalDemoCommand=new ActionCommand(_=>{if(_digitalEditable)return;SetDigital(DigitalSignals.Demo());DigitalStatus="Synthetisches Beispiel geladen. Keine Fahrzeugmessung.";});
        DigitalPhaseCommand=new ActionCommand(_=>{if(DigitalCanMark)AddDigital(DigitalSignals.Phases[DigitalPhase]);});
        DigitalSampleCommand=new ActionCommand(_=>AddDigital("none"));
        DigitalStopCommand=new ActionCommand(_=>{_digitalEditable=false;_digitalClock.Stop();RefreshDigital();DigitalStatus="Manuelle Prüfung beendet. Lokal exportieren oder neue Prüfung starten.";});
        RefreshDigital();
    }
    private static bool? DigitalBit(int index)=>index switch {1=>false,2=>true,_=>null};
    private void AddDigital(string marker) => AddDigital(marker, _digitalClock.ElapsedMilliseconds);

    internal static bool DigitalLimitReached(long elapsed, int count) =>
        elapsed > DigitalSignals.MaxMilliseconds || count >= DigitalSignals.MaxSamples;

    internal void AddDigital(string marker, long elapsed)
    {
        if(!_digitalEditable)return;
        if(DigitalLimitReached(elapsed,_digitalCapture.Samples.Count))
        {
            _digitalEditable=false;
            _digitalClock.Stop();
            RefreshDigital();
            DigitalStatus="Aufzeichnungsgrenze erreicht; Prüfung beendet.";
            return;
        }
        if(_digitalCapture.Samples.Count>0&&elapsed<=_digitalCapture.Samples[^1].Milliseconds){DigitalStatus="Zeitpunkt doppelt; Stichprobe nicht gespeichert.";return;}
        bool columnApplies=!DigitalSignals.Pedal(_digitalCapture.Step);
        var s=new DigitalSample((int)elapsed,columnApplies?DigitalBit(DigitalColumnIndex):null,DigitalBit(DigitalEngineIndex),marker,
            DateTimeOffset.UtcNow,columnApplies&&DigitalColumnIndex==3,DigitalEngineIndex==3);
        _digitalCapture=_digitalCapture with{Samples=[.._digitalCapture.Samples,s]};
        // Do not carry old selections into a new observation.
        DigitalColumnIndex=0;DigitalEngineIndex=0;RefreshDigital();DigitalStatus="Stichprobe gespeichert. Eingabewerte für nächste Beobachtung zurückgesetzt.";
    }
    private void SetDigital(DigitalCapture capture)
    {
        _guidedRun=null;Notify(nameof(GuidedCanMerge));
        _digitalCapture=capture;DigitalColumnIndex=0;DigitalEngineIndex=0;_digitalZoomIndex=0;_digitalPan=0;Notify(nameof(DigitalZoomIndex));Notify(nameof(DigitalPan));RefreshDigital();
    }
    public void ImportDigital(DigitalCapture capture){if(_digitalEditable)throw new InvalidOperationException("Laufende Prüfung zuerst beenden.");SetDigital(capture);DigitalStatus="Lokale Offline-Datei geladen; Herkunft nicht unabhängig geprüft.";}
    public DigitalCapture ExportDigital()=>_digitalCapture;
    public void DigitalFileStatus(string message)=>DigitalStatus=message;
    private void RefreshDigital()
    {
        _digitalReview=DigitalSignals.Review(_digitalCapture);RefreshDigitalWindow();
        foreach(var n in new[]{nameof(DigitalEditable),nameof(DigitalColumnEnabled),nameof(DigitalHeading),nameof(DigitalLaneText),nameof(DigitalMarkers),nameof(DigitalCanMark),nameof(DigitalNextPhase),nameof(DigitalPhaseHint),nameof(DigitalFinding),nameof(DigitalTracks),nameof(DigitalLimitation),nameof(DigitalIdle),nameof(GuidedCanMerge),nameof(GuidedCanStart)})Notify(n);
    }
    public bool DigitalIdle=>!_digitalEditable;
    private void RefreshDigitalWindow(){_digitalView=DigitalSignals.Window(_digitalCapture,(int)_digitalPan,new[]{1,2,5,10}[_digitalZoomIndex]);Notify(nameof(DigitalView));Notify(nameof(DigitalTimeText));}
}
