using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;

internal static partial class OfflineWorkflows
{
    private static void ShellOptions(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        try { _=new MainViewModel(null!); check(false,"reject-missing-worker",""); }
        catch(ArgumentNullException ex) { check(ex.ParamName=="worker","reject-missing-worker",ex.Message); }
        Run(vm.ResetPreferencesCommand);
        var defaults=vm.Preferences;
        vm.ThemeIndex=2;
        check(vm.ThemeIndex==2 && vm.Preferences.Theme=="system","follow-system-theme",vm.PreferenceStatus);
        Run(vm.ResetPreferencesCommand);
        vm.ThemeIndex=-1;
        vm.ThemeIndex=3;
        vm.ThemeIndex=vm.ThemeIndex;
        vm.LanguageIndex=-1;
        vm.LanguageIndex=2;
        vm.LanguageIndex=vm.LanguageIndex;
        check(vm.Preferences==defaults && vm.Modules.Count>0 && vm.Footer.Contains("Simulation"),
            "invalid-shell-settings",vm.PreferenceStatus);
        var changed=new List<string?>();
        vm.PropertyChanged+=(_,e)=>changed.Add(e.PropertyName);
        vm.ShowCruiseCard=!defaults.ShowCruise;
        vm.ShowHardwareCard=!defaults.ShowHardware;
        vm.ShowHistoryCard=!defaults.ShowHistory;
        int notifications=changed.Count;
        vm.ShowCruiseCard=vm.ShowCruiseCard;
        vm.ShowHardwareCard=vm.ShowHardwareCard;
        vm.ShowHistoryCard=vm.ShowHistoryCard;
        check(changed.Contains("ShowHistoryCard") && changed.Contains("ShowHardwareCard") &&
            changed.Contains("ShowCruiseCard") && notifications==changed.Count,
            "shell-card-notifications-once",vm.PreferenceStatus);
        vm.LanguageIndex=1;
        check(vm.ShellProfile.Contains("Example") && vm.ShellAdapterStart.Contains("adapter") &&
            vm.PreferenceStatus.Contains("Unsaved"),"translated-profile-settings",vm.PreferenceStatus);
        vm.LanguageIndex=0;
        check(vm.ShellProfile.Contains("Beispiel") && vm.ShellAdapterStart.Contains("Adapter"),
            "german-profile-settings",vm.ShellProfile);
        int page=vm.Page;
        foreach(object? target in new object?[]{null,"unknown",-1,Int32.MaxValue,page}) Run(vm.NavigateCommand,target);
        check(vm.Page==page,"ignore-broken-navigation-target",vm.Page.ToString());
        vm.ExpertMode=vm.ExpertMode;
        vm.ExpertMode=false;
        Run(vm.NavigateCommand,"8");
        check(vm.ExpertMode && vm.Page==8,"expert-navigation-opens-mode",vm.ExpertModeText);
        Run(vm.ToggleExpertCommand);
        check(!vm.ExpertMode,"leave-expert-mode",vm.ExpertModeText);
        Run(vm.ResetPreferencesCommand);
        var file=UiPreferenceStore.DefaultPath;
        if(!AppPaths.IsOverridden || !Path.GetFullPath(file).StartsWith(AppPaths.Root+Path.DirectorySeparatorChar))
            throw new InvalidOperationException("Private preferences folder required");
        // Preserve the enclosing headless application's temporary preferences.
        var previous=File.Exists(file)?File.ReadAllBytes(file):null;
        try
        {
            vm.SavePreferences(10,9000);
            check(vm.Preferences is {Width:900,Height:1600} && vm.PreferenceStatus.Contains("gespeichert"),
                "clamp-saved-window-size",vm.PreferenceStatus);
            vm.SavePreferences(double.NaN,800);
            vm.SavePreferences(1000,double.PositiveInfinity);
            var reloaded=new MainViewModel();
            check(reloaded.Preferences==vm.Preferences && reloaded.Preferences is {Width:900,Height:1600} &&
                reloaded.PreferenceStatus.Contains("geladen"),"nonfinite-size-retains-pair",reloaded.PreferenceStatus);
            File.WriteAllText(file,"{broken");
            var invalid=new MainViewModel();
            check(invalid.Preferences==UiPreferences.Default && invalid.PreferenceStatus.Contains("ungültig") &&
                File.ReadAllText(file)=="{broken","unreadable-settings-preserved",invalid.PreferenceStatus);
            File.Delete(file);
            Directory.CreateDirectory(file);
            try
            {
                vm.ShowHistoryCard=!defaults.ShowHistory;
                vm.SavePreferences(1200,820);
                check(vm.PreferenceStatus.Contains("fehlgeschlagen") && vm.ShowHistoryCard!=defaults.ShowHistory,
                    "preference-write-failure-keeps-session",vm.PreferenceStatus);
            }
            finally { Directory.Delete(file); }
        }
        finally
        {
            if(previous!=null) File.WriteAllBytes(file,previous);
            else if(File.Exists(file)) File.Delete(file);
            Run(vm.ResetPreferencesCommand);
        }
        var statuses=new HashSet<string>();
        var levels=new HashSet<bool>();
        for(int i=0;i<vm.Scenarios.Length;i++)
        {
            vm.ScenarioIndex=i;
            Run(vm.ResetCommand);
            vm.ScenarioIndex=-1;
            vm.ScenarioIndex=vm.Scenarios.Length;
            vm.ScenarioIndex=i;
            levels.Add(vm.Faults.Count==0);
            check(vm.ScenarioIndex==i && vm.Progress==0 && vm.Rows.All(r=>r.Status=="Nicht geprüft") &&
                vm.FaultSummary.Contains("Keine künstlichen")== (vm.Faults.Count==0),
                "empty-cruise-scenario-"+i,vm.FaultSummary);
            Run(vm.NextCommand);
            check(vm.Progress==1 && vm.CurrentInstruction.Length>0,"advance-one-instruction-"+i,vm.ProgressText);
            Run(vm.AllCommand);
            Run(vm.NextCommand);
            foreach(var r in vm.Rows) statuses.Add(r.Status);
            check(vm.Progress==CruiseSession.Steps.Count && vm.CurrentInstruction.Contains("abgeschlossen") &&
                vm.Rows.All(r=>r.Values.Contains("→") && r.Status!="Nicht geprüft"),"finished-cruise-scenario-"+i,vm.ProgressText);
        }
        check(levels.Count==2 && statuses.SetEquals(["Signalwechsel","Keine Änderung","Keine Daten"]),
            "distinguish-missing-unchanged-and-switched",string.Join(", ",statuses));
    }
}
