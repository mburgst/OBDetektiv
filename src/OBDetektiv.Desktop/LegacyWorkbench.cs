using OBDetektiv.Core;
using System.Windows.Input;
namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    public string[] LegacyModes { get; } = ["KWP2000 · Lokaler Identifier", "KWP2000 · ECU-Identifikation", "TP2.0 · Datenframes", "OBD Mode 02 · Freeze Frame"];
    private string _standardReadiness="",_standardConfirmed="",_standardPending="",_standardPermanent="";
    private string _standardReviewText="Keine Offline-Auswertung.";
    public string StandardReadiness {get=>_standardReadiness;set{_standardReadiness=value;Notify();InvalidateStandard();}}
    public string StandardConfirmed {get=>_standardConfirmed;set{_standardConfirmed=value;Notify();InvalidateStandard();}}
    public string StandardPending {get=>_standardPending;set{_standardPending=value;Notify();InvalidateStandard();}}
    public string StandardPermanent {get=>_standardPermanent;set{_standardPermanent=value;Notify();InvalidateStandard();}}
    public string StandardReviewText {get=>_standardReviewText;private set{_standardReviewText=value;Notify();}}
    public ICommand StandardReviewCommand {get;private set;}=null!;
    private void InvalidateStandard()=>StandardReviewText="Eingabe geändert; bitte neu auswerten.";
    private int _legacyMode;
    private string _legacyId = "";
    private string _legacyFrame = "00";
    private string _legacyInput = "";
    private string _legacyResult = "Noch keine Offline-Auswertung.";
    public int LegacyMode { get => _legacyMode; set { if(value<0||value>=LegacyModes.Length)return;_legacyMode=value;Notify();InvalidateLegacy(); } }
    public string LegacyId { get => _legacyId; set { _legacyId=value;Notify();InvalidateLegacy(); } }
    public string LegacyFrame { get => _legacyFrame; set { _legacyFrame=value;Notify();InvalidateLegacy(); } }
    public string LegacyInput { get => _legacyInput; set { _legacyInput=value;Notify();InvalidateLegacy(); } }
    public string LegacyResult { get => _legacyResult; private set { _legacyResult=value;Notify(); } }
    public ICommand LegacyDecodeCommand { get; private set; } = null!;
    private void InvalidateLegacy()=>LegacyResult="Eingabe geändert; bitte erneut auswerten.";
    internal static object DecodeLegacy(int mode, string id, string frame, string input) => mode switch {
        0 => KwpOffline.Decode("local", Convert.ToByte(id, 16), input),
        1 => KwpOffline.Decode("identity", Convert.ToByte(id, 16), input),
        2 => Tp20Offline.Decode(input),
        3 => FreezeFrameOffline.Decode(Convert.ToByte(id, 16), Convert.ToByte(frame, 16), input),
        _ => throw new InvalidOperationException("Modus unbekannt")
    };

    private void InitializeLegacy(){
      StandardReviewCommand=new ActionCommand(_=>{
        try{
            var r=StandardObdReview.Analyze(StandardReadiness,StandardConfirmed,StandardPending,StandardPermanent);
            static string Membership(bool? value)=>value is { } reported ? reported ? "gemeldet" : "nicht in Antwort" : "unbekannt";
            StandardReviewText=$"OFFLINE / NICHT VERIFIZIERT\nReadiness: {r.ReadinessState} {r.ReadinessDetail}\n"+
                (r.Readiness is {} m?$"Zündungsart: {m.IgnitionType} · MIL angefordert: {m.MilRequested} · DTC-Anzahl: {m.ReportedDtcCount}\n"+string.Join("\n",m.Monitors.Select(x=>$"{x.Name}: {x.State}"))+"\n"+string.Join("\n",m.Notes)+"\n":"")+
                "\n"+string.Join("\n",r.Groups.Select(g=>$"Mode {g.Mode}: {g.State} {g.Detail}"))+"\n\n"+
                string.Join("\n",r.Membership.Select(x=>$"{x.Code}: bestätigt {Membership(x.Confirmed)} · pending {Membership(x.Pending)} · permanent {Membership(x.Permanent)}"))+"\n\nPrüfhinweise:\n"+string.Join("\n\n",r.Checks.Select(x=>$"{x.Code} · {x.Area} ({x.Evidence})\n{x.NextCheck}"))+"\n\n"+string.Join("\n",r.Notes);
        }catch(Exception ex){StandardReviewText="Auswertung fehlgeschlagen: "+ex.Message;}
      });
      LegacyDecodeCommand=new ActionCommand(_=>{
        try {
            LegacyResult=ReportJson.Serialize(DecodeLegacy(LegacyMode, LegacyId, LegacyFrame, LegacyInput));
        } catch(Exception ex) { LegacyResult="Keine gültige Auswertung: "+ex.Message; }
    });
    }
}
