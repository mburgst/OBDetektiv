using Avalonia;
using Avalonia.Styling;
using OBDetektiv.Core;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public const int PageCount = 19;
    private UiPreferences _preferences=UiPreferences.Default;
    private string _preferenceStatus="default";
    public UiPreferences Preferences => _preferences;
    public bool English => _preferences.Language=="en";
    public string[] ThemeOptions {get;}=["Dunkel / Dark","Hell / Light","System"];
    public string[] LanguageOptions {get;}=["Deutsch","English (shell)"];
    public int ThemeIndex {get=>_preferences.Theme switch{"light"=>1,"system"=>2,_=>0};set{if(value is <0 or >2 || value==ThemeIndex)return;ChangePreferences(_preferences with{Theme=value switch{1=>"light",2=>"system",_=>"dark"}});}}
    public int LanguageIndex {get=>English?1:0;set{if(value is <0 or >1||value==LanguageIndex)return;ChangePreferences(_preferences with{Language=value==1?"en":"de"});}}
    public bool ShowCruiseCard {get=>_preferences.ShowCruise;set{if(value!=ShowCruiseCard)ChangePreferences(_preferences with{ShowCruise=value});}}
    public bool ShowHardwareCard {get=>_preferences.ShowHardware;set{if(value!=ShowHardwareCard)ChangePreferences(_preferences with{ShowHardware=value});}}
    public bool ShowHistoryCard {get=>_preferences.ShowHistory;set{if(value!=ShowHistoryCard)ChangePreferences(_preferences with{ShowHistory=value});}}
    public bool ExpertMode {get=>_preferences.ExpertMode;set{if(value==ExpertMode)return;ChangePreferences(_preferences with{ExpertMode=value});Notify(nameof(ExpertMode));Notify(nameof(ExpertModeText));if(!value&&ExpertPages.Contains(Page))Page=0;}}
    public string ExpertModeText=>ExpertMode?L("Expertenansicht: an","Expert view: on"):L("Expertenansicht: aus","Expert view: off");
    public ICommand ToggleExpertCommand {get;private set;}=null!;
    public ICommand ResetPreferencesCommand {get;private set;}=null!;
    private string L(string de,string en)=>English?en:de;
    public string PreferenceStatus=>_preferenceStatus switch{
        "loaded"=>L("Gespeicherte Einstellungen geladen.","Saved preferences loaded."),
        "invalid-or-unreadable"=>L("Einstellungen ungültig oder nicht lesbar. Standardwerte aktiv. Datei unverändert.","Preferences invalid or unreadable. Defaults active. File unchanged."),
        "dirty"=>L("Ungespeicherte Änderungen.","Unsaved changes."),
        "saved"=>L("Einstellungen lokal gespeichert.","Preferences saved locally."),
        "save-failed"=>L("Speichern fehlgeschlagen. Einstellungen nur für diese Sitzung aktiv.","Save failed. Preferences active for this session only."),
        _=>L("Standardeinstellungen aktiv.","Default preferences active.")};
    public string NavOverview=>L("Übersicht","Overview");
    public string NavModules=>L("Steuergeräte","Control units");
    public string NavCruise=>L("Tempomat","Cruise control");
    public string NavFaults=>L("Fehlerspeicher","Fault memory");
    public string NavHardware=>L("Hardware","Hardware");
    public string NavReports=>L("Berichte","Reports");
    public string NavLive=>L("Live-Daten","Live data");
    public string NavPlans=>L("Prüfpläne","Test plans");
    public string NavCompare=>L("Signalvergleich","Signal comparison");
    public string NavUds=>"UDS / OEM";
    public string NavHistory=>L("Fahrzeughistorie","Vehicle history");
    public string NavAdaptive=>L("Adaptive Diagnose","Adaptive diagnosis");
    public string NavProtocols=>L("Protokollanalyse","Protocol analysis");
    public string NavDigital=>L("Digitalsignale","Digital signals");
    public string NavMeasurements=>L("Messwert-Workbench","Measurement workbench");
    public string NavFaultCase=>L("Werkstattbefund","Workshop findings");
    public string NavDossier=>L("Diagnoseakte","Diagnostic dossier");
    public string NavVirtualLab=>L("Virtuelles ECU-Labor","Virtual ECU lab");
    public string NavSettings=>L("Einstellungen","Settings");
    public string ShellVersion=>"READ-ONLY DESIGN  /  v"+AppVersion.Value;
    public string ShellTitle=>L("OBDetektiv · Fahrzeugdiagnose","OBDetektiv · Vehicle diagnostics");
    public string ShellSubtitle=>L("FAHRZEUGDIAGNOSE / WORKBENCH","VEHICLE DIAGNOSTICS / WORKBENCH");
    public string ShellSafety=>L("ENTWICKLUNG · NUR LESEN","DEVELOPMENT · READ ONLY");
    public string ShellTheme=>L("Hell / Dunkel","Light / Dark");
    public string ShellDashboard=>L("Diagnoseübersicht","Diagnostic overview");
    public string ShellSubtitleDashboard=>L("Entwicklungsstand · lokale Workbench","Development build · local workbench");
    public string ShellHardwareBusy=>L("Hardwareabfrage läuft …","Hardware request running …");
    public string ShellFooter=>L("Einzelabfragen mit Bestätigung · Keine Dauerverbindung","Each request needs confirmation · No persistent connection");
    public string ShellProfile=>L("Beispiel-Fahrzeugprofil","Example vehicle profile");
    public string ShellConnect=>L("OBD-Adapter verbinden","Connect OBD adapter");
    public string ShellAdapterStart=>L("Zur Adapterprüfung","Set up adapter");
    public string ShellAdapter=>L("GODIAG GD101 über USB","GODIAG GD101 over USB");
    public string ShellAdapterHint=>L("Über ELM327 den Adapter prüfen oder gespeicherte Standard-OBD-Fehlercodes lesen. Die Abfrage startet erst nach deiner Bestätigung.",
        "Check the adapter or read stored standard OBD codes over ELM327. Each read requires confirmation.");
    public string ShellProgress=>L("Demo-Prüffortschritt","Demo test progress");
    public string ShellCruiseHint=>L("Starts mit und ohne Ausfall vergleichen und eine passende Gegenprobe finden. Offline mit deinen Standprotokollen.","Compare starts with and without a failure and find a matching pair in your saved stand logs.");
    public string ShellHardwareHint=>L("Treiber erkennen, Adapter und Standard-OBD prüfen. Experimentell; keine automatische Abfrage.","Detect drivers, check adapter and standard OBD. Experimental; no automatic query.");
    public string ShellHistoryHint=>L("Lokale Sitzungen, Wartungen und Vorher-/Nachher-Vergleiche.","Local sessions, maintenance and before/after comparisons.");
    public string ShellDemoAction=>L("Starts vergleichen","Compare starts");
    public string ShellHardwareAction=>L("Hardware öffnen","Open hardware");
    public string SettingsLanguage=>L("Sprache der Navigation und Übersicht","Navigation and overview language");
    public string SettingsLanguageHint=>L("Die Diagnose-Detailseiten und Ausgaben sind weiterhin deutsch. Vollständige Übersetzung folgt.","Detailed diagnostic pages and output remain German. Full translation is pending.");
    public string SettingsTheme=>L("Farbschema","Theme");
    public string SettingsCards=>L("Schnellzugriff auf der Übersicht","Overview shortcuts");
    public string SettingsSave=>L("Einstellungen und Fenstergröße speichern","Save preferences and window size");
    public string SettingsReset=>L("Standardwerte laden (noch nicht speichern)","Load defaults (not saved yet)");
    public string SettingsPrivacy=>L("Nur Darstellungsoptionen werden gespeichert. Keine Hardwarefreigaben, Fahrzeugdaten oder Diagnosen.","Only display preferences are saved. No hardware permissions, vehicle data or diagnoses.");
    private static readonly string[] PreferenceBindings=[nameof(VisitRecoveryTitle),nameof(VisitRecoveryDetails),nameof(RestoreVisitLabel),nameof(DismissVisitLabel),nameof(ThemeIndex),nameof(LanguageIndex),nameof(ShowCruiseCard),nameof(ShowHardwareCard),nameof(ShowHistoryCard),nameof(PreferenceStatus),nameof(NavOverview),nameof(NavModules),nameof(NavCruise),nameof(NavFaults),nameof(NavHardware),nameof(NavReports),nameof(NavLive),nameof(NavPlans),nameof(NavCompare),nameof(NavUds),nameof(NavHistory),nameof(NavAdaptive),nameof(NavProtocols),nameof(NavDigital),nameof(NavSettings),nameof(ExpertModeText),nameof(NavMeasurements),nameof(NavFaultCase),nameof(NavDossier),nameof(NavVirtualLab),nameof(ShellTitle),nameof(ShellSubtitle),nameof(ShellSafety),nameof(ShellTheme),nameof(ShellDashboard),nameof(ShellSubtitleDashboard),nameof(ShellHardwareBusy),nameof(ShellFooter),nameof(ShellProfile),nameof(ShellConnect),nameof(ShellAdapter),nameof(ShellAdapterStart),nameof(ShellAdapterHint),nameof(ShellProgress),nameof(ShellCruiseHint),nameof(ShellHardwareHint),nameof(ShellHistoryHint),nameof(ShellDemoAction),nameof(ShellHardwareAction),nameof(SettingsLanguage),nameof(SettingsLanguageHint),nameof(SettingsTheme),nameof(SettingsCards),nameof(SettingsSave),nameof(SettingsReset),nameof(SettingsPrivacy)];
    private void ApplyTheme(){if(Application.Current is {} app)app.RequestedThemeVariant=_preferences.Theme switch{"light"=>ThemeVariant.Light,"system"=>ThemeVariant.Default,_=>ThemeVariant.Dark};}
    private void ChangePreferences(UiPreferences value)
    {
        var previous=_preferences;
        if(previous==value)return;
        _preferences=value;_preferenceStatus="dirty";
        if(previous.Theme!=value.Theme)ApplyTheme();
        if(previous.Language!=value.Language){foreach(var name in PreferenceBindings)Notify(name);Notify(nameof(NavigationHint));Notify(nameof(NavigationButton));Notify(nameof(NavigationGo));RefreshNavigation();return;}
        if(previous.Theme!=value.Theme)Notify(nameof(ThemeIndex));
        if(previous.ShowCruise!=value.ShowCruise)Notify(nameof(ShowCruiseCard));
        if(previous.ShowHardware!=value.ShowHardware)Notify(nameof(ShowHardwareCard));
        if(previous.ShowHistory!=value.ShowHistory)Notify(nameof(ShowHistoryCard));
        Notify(nameof(PreferenceStatus));
    }
    private void InitializePreferences(){var result=UiPreferenceStore.Load(UiPreferenceStore.DefaultPath);_preferences=result.Value;_preferenceStatus=result.Status;ApplyTheme();ResetPreferencesCommand=new ActionCommand(_=>{bool expert=ExpertMode;ChangePreferences(UiPreferences.Default);if(expert)Notify(nameof(ExpertMode));Notify(nameof(ExpertModeText));Notify(nameof(VehicleHistoryAutoSave));});ToggleExpertCommand=new ActionCommand(_=>ExpertMode=!ExpertMode);}
    public void SavePreferences(double width,double height)
    {
        try {
            if(double.IsFinite(width)&&double.IsFinite(height))_preferences=_preferences with{Width=(int)Math.Clamp(width,900,2400),Height=(int)Math.Clamp(height,650,1600)};
            UiPreferenceStore.Save(UiPreferenceStore.DefaultPath,_preferences);_preferenceStatus="saved";
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException){_preferenceStatus="save-failed";}
        Notify(nameof(PreferenceStatus));
    }
    private string _faultSearch="";
    public string FaultQuery{get=>_faultSearch;set{if(_faultSearch==value)return;_faultSearch=value??"";Notify();Notify(nameof(FilteredFaults));Notify(nameof(FaultFilterStatus));Notify(nameof(FilteredStandardFaults));Notify(nameof(StandardFaultSummary));}}
    public IReadOnlyList<Fault> FilteredFaults=>FaultSearch.Filter(Faults,FaultQuery);
    public IReadOnlyList<string> FilteredStandardFaults=>_lastFaultReport is null?[]:FaultSearch.FilterCodes(_lastFaultReport.Codes,FaultQuery);
    public string StandardFaultSummary=>_lastFaultReport is null?"Keine aktuelle gültige Mode-03-Antwort. Keine Aussage über Fehlerfreiheit.":$"Experimentell · {(_lastFaultReport.Source=="elm-mode03-experimental"?"ELM327":"J2534")} · Antwortgeber {_lastFaultReport.Responder} · Erfasst {_lastFaultCaptured.ToLocalTime():g} · {FilteredStandardFaults.Count} / {_lastFaultReport.Codes.Count} bestätigte Standard-DTCs. Kein vollständiger VAG-Fehlerscan.";
    public string FaultFilterStatus=> $"{FilteredFaults.Count} / {Faults.Count} synthetische Hinweise · kein realer Fehlerspeicher";
}
