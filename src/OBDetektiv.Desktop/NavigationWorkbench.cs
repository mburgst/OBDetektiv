using OBDetektiv.Core;
using System.Windows.Input;
namespace OBDetektiv.Desktop;

public sealed record NavigationChoice(int Index,string Label);
public sealed partial class MainViewModel
{
    private bool _launcherOpen;
    private string _navigationQuery="";
    private NavigationChoice? _navigationSelected;
    public bool LauncherOpen{get=>_launcherOpen;set{if(_launcherOpen==value)return;_launcherOpen=value;Notify();}}
    public string NavigationQuery{get=>_navigationQuery;set{if(_navigationQuery==value)return;_navigationQuery=value??"";Notify();RefreshNavigation();}}
    public IReadOnlyList<NavigationChoice> NavigationChoices{get;private set;}=[];
    public NavigationChoice? NavigationSelected{get=>_navigationSelected;set{if(_navigationSelected==value)return;_navigationSelected=value;Notify();}}
    public string NavigationHint=>L("Funktionen suchen (auch nach GD101, GRA, CSV, Backup …)","Search functions (GD101, cruise, CSV, backup …)");
    public string NavigationButton=>L("Funktionssuche","Find function");
    public string NavigationGo=>L("Öffnen","Open");
    public string NavigationCount=>L($"{NavigationChoices.Count} Funktionen",$"{NavigationChoices.Count} functions");
    public ICommand ToggleLauncherCommand{get;private set;}=null!;
    public ICommand GoNavigationCommand{get;private set;}=null!;
    internal static bool HasAdapterContext(bool supply, bool probe, string? stop, string startup) =>
        supply || probe || stop != null || startup.Length > 0;

    internal void OpenAdapter()
    {
        // The shortcut must never discard measurements, a driver selection or a pending stop.
        // Switching the connection mode would clear them.
        if(HardwareIdle && !ElmMode && SelectedDriver==null &&
            !HasAdapterContext(HasSupply, LastProbeResponse!=null, _standStop, StartupText))
            ConnectionIndex=1;
        Page=4;
        LauncherOpen=false;
    }
    private void InitializeNavigation()
    {
        ToggleLauncherCommand=new ActionCommand(_=>LauncherOpen=!LauncherOpen);
        GoNavigationCommand = new ActionCommand(_ =>
        {
            if (NavigationSelected is not { } choice || !NavigationChoices.Contains(choice)) return;
            if (choice.Index == 4 && HardwareIdle)
            {
                if (NavigationQuery.Contains("j2534", StringComparison.OrdinalIgnoreCase)) ConnectionIndex = 0;
                else if (NavigationQuery.Contains("elm", StringComparison.OrdinalIgnoreCase) ||
                    NavigationQuery.Contains("atrv", StringComparison.OrdinalIgnoreCase)) ConnectionIndex = 1;
                else if(new[]{"gd101","godiag","dongle","verbinden","connect","anschlie","obd"}.Any(word=>NavigationQuery.Contains(word,StringComparison.OrdinalIgnoreCase)))
                {
                    OpenAdapter();
                    return;
                }
            }
            Page = choice.Index;
            LauncherOpen = false;
        });
        RefreshNavigation();
    }
    private void RefreshNavigation()
    {
        NavigationChoices=NavigationCatalog.Search(NavigationQuery).Select(p=>new NavigationChoice(p.Index,English?$"{p.GroupEn} · {p.NameEn}":$"{p.GroupDe} · {p.NameDe}")).ToArray();
        Notify(nameof(NavigationChoices));NavigationSelected=NavigationChoices.FirstOrDefault();Notify(nameof(NavigationCount));
    }
}
