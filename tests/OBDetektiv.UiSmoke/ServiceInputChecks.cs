using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    internal static void ServiceInput(Action<bool,string,string> check)
    {
        if (!AppPaths.IsOverridden) throw new InvalidOperationException("Temporary profile required");
        var vm=new MainViewModel();
        vm.ServiceAddCommand.Execute(null);
        var row=vm.ServiceRows.Last();
        string? title=null;
        foreach (var (bad,field) in new (Action,string)[]
        {
            (()=>row.Name=null!,"name"),(()=>row.IntervalKm="1e3","distance"),
            (()=>row.IntervalMonths="3,5","months"),(()=>row.LastKm="-1","odometer"),
            (()=>row.LastDate="29.02.2025","non-leap-year"),(()=>row.IntervalMonths="241","month limit"),
            (()=>row.LastDate="31.12.9999","next date outside calendar")
        })
        {
            row.Name="Synthetic";
            row.IntervalKm="10.000";
            row.IntervalMonths="12";
            row.LastKm="100 000";
            row.LastDate="2024-02-29";
            bad();
            check(row.Due==null && row.State=="Eingabe prüfen" && row.Text.Length>0, "service-invalid-"+field,row.Text);
            vm.ServiceSaveCommand.Execute(null);
            check(vm.ServiceDirty && vm.ServiceStatus.StartsWith("Nicht gespeichert"),"service-no-write-"+field,vm.ServiceStatus);
        }
        row.LastDate="";
        row.IntervalMonths="";
        foreach (var (km,expected) in new[]{("",ServiceState.Unknown),("108499",ServiceState.Ok),
            ("108500",ServiceState.Soon),("110000",ServiceState.Soon),("110001",ServiceState.Overdue)})
        {
            vm.ServiceKm=km;
            check(row.Due?.State==expected && row.State==ServicePlan.Label(expected),"service-distance-"+km,row.Text);
            if(expected==ServiceState.Overdue) title=vm.GarageServiceLines.FirstOrDefault(x=>x.Contains("Synthetic"));
        }
        check(title?.Contains("überfällig")==true,"garage-reminder-at-limit",title??"");
        vm.ServiceDoneCommand.Execute(row);
        check(row.LastKm=="110001" && row.Due?.State==ServiceState.Ok,"service-use-current-mileage",row.Text);
        vm.ServiceRemoveCommand.Execute(row);
        check(!vm.ServiceRows.Contains(row) && vm.ServiceDirty,"service-remove-pending",vm.ServiceStatus);
    }
}
