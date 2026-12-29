using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;

internal static partial class OfflineWorkflows
{
    private static void ArchiveReferences(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        vm.HistoryVehicle=null;
        Run(vm.HistoryShowCommand);
        check(vm.HistoryResult.Contains("Sitzung auswählen") && !vm.HistoryReferenceSelected && !vm.HistoryTelemetrySelected,
            "history-needs-entry",vm.HistoryResult);
        Run(vm.HistoryMaintenanceCommand);
        check(vm.HistoryResult.Contains("Fahrzeugprofil auswählen"),"history-needs-profile",vm.HistoryResult);
        vm.VehicleLabel="UI reference pair";
        vm.VehicleYear="2010";
        Run(vm.HistoryAddVehicleCommand);
        var vehicle=vm.HistoryVehicle!;
        var first=ReferenceScans.Demo(false);
        var second=first with {CapturedAt=first.CapturedAt.AddHours(1),Modules=first.Modules.Select(m=>
            m.Address=="01" ? m with {SoftwareVersion="0002"} : m).ToArray()};
        vm.HistoryKind=HistoryStore.ReferenceKind;
        HistoryItem Import(ReferenceScanCapture capture,string filename,string context)
        {
            vm.HistoryInputPath=Save(dir,filename,capture);
            vm.HistoryReferenceContext=context;
            vm.ConfirmHistoryReference=true;
            Run(vm.HistoryImportCommand);
            check(!vm.ConfirmHistoryReference && vm.HistoryReferenceSelected && !vm.HistoryTelemetrySelected &&
                vm.HistoryEntry?.VehicleId==vehicle.Id && !vm.HistoryResult.StartsWith("Fehler"),
                "confirmed-reference-import-"+filename,vm.HistoryResult);
            return vm.HistoryEntry!;
        }
        var a=Import(first,"first.json","");
        Run(vm.HistoryShowCommand);
        check(vm.HistoryResult.Contains("DEMO-A"),"open-reference-payload",vm.HistoryResult);
        Run(vm.HistoryReferencePlanCommand);
        check(vm.HistoryResult.Contains(vehicle.Id) && vm.HistoryResult.Contains("Erfassungskontext: unbekannt"),
            "unknown-context-remains-unknown",vm.HistoryResult);
        var b=Import(second,"second.json","stationary");
        Run(vm.HistoryReferencePlanCommand);
        check(vm.HistoryResult.Contains("stationary") && vm.HistoryResult.Contains(vehicle.Id),
            "documented-context-and-profile",vm.HistoryResult);
        vm.HistoryEntry=a;
        vm.HistoryAfter=null;
        Run(vm.HistoryCompareCommand);
        check(vm.HistoryResult.Contains("Spätere Sitzung"),"choose-later-reference",vm.HistoryResult);
        vm.HistoryAfter=b;
        Run(vm.HistoryCompareCommand);
        check(vm.HistoryResult.StartsWith("Fehler") && vm.HistoryResult.Contains("Erfassungskontext"),
            "missing-context-refuses-archive-comparison",vm.HistoryResult);
        var last=second with {CapturedAt=second.CapturedAt.AddHours(1),Modules=first.Modules};
        var c=Import(last,"third.json","stationary");
        vm.HistoryEntry=b;
        vm.HistoryAfter=c;
        Run(vm.HistoryCompareCommand);
        var expected=ModuleHistory.Summary(ModuleHistory.ReviewForLocalProfile(vehicle.Id,[
            second with {CaptureContext="stationary"},last with {CaptureContext="stationary"}]));
        check(vm.HistoryResult==expected && vm.HistoryResult.Length>0,"history-uses-reference-comparison",vm.HistoryResult);
        vm.HistoryInputPath=Save(dir,"other.json",first with {CaptureContext="unrelated"});
        vm.ConfirmHistoryReference=true;
        Run(vm.HistoryImportCommand);
        check(!vm.ConfirmHistoryReference && vm.HistoryResult.Contains("widerspricht") &&
            vm.HistoryEntries.Count==3,"conflict-does-not-add-entry",vm.HistoryResult);
    }

    private static void SignalPresentation(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        var row=GraCycleLab.Run("set").Rows.First(r=>r.A is {State:"expected"});
        var absent=MonitorTrack.From(row with {A=null,State="incomplete",ChangedPhases=[]});
        check(absent.Attention && absent.A.All(c=>c.Text=="–" && c.Detail=="Spur fehlt") &&
            absent.Status=="Lücke" && absent.Detail.Contains("A · Spur fehlt"),"absent-first-track",absent.Detail);
        var partial=MonitorTrack.From(row with {B=null,State="incomplete",ChangedPhases=["during"]});
        check(partial.Attention && partial.B.All(c=>c.Text=="–") && partial.Status=="Teildifferenz" &&
            partial.Detail.Contains("B · Spur fehlt"),"absent-second-track",partial.Detail);
        // A stored comparison may have lost a track. A comparison label
        // alone cannot establish that the missing side was as expected.
        foreach (var state in new[] { "same", "single", "incomplete" })
        {
            var lost = MonitorTrack.From(row with { A=null, State=state, ChangedPhases=[] });
            check(lost.Attention && (state == "single" || lost.Status == "Lücke") && lost.A.All(c => c.Text == "–") && lost.Detail.Contains("A · Spur fehlt"),
                "missing-track-needs-attention-" + state, lost.Detail);
        }
        var unusual=row.A! with {State="unchanged"};
        var same=MonitorTrack.From(row with {A=unusual,B=unusual,State="same",ChangedPhases=[]});
        check(same.Attention && same.Status=="gleich auffällig","unchanged-twice-still-abnormal",same.Detail);
        var mismatch=MonitorTrack.From(row with {A=row.A,B=unusual,State="same",ChangedPhases=[]});
        check(mismatch.Attention && mismatch.Detail.Contains("konstant"),"inspect-second-state-too",mismatch.Detail);
        vm.SelectedTrack=null;
        check(vm.MonitorDetail.Contains("Keine auffälligen"),"empty-monitor-explanation",vm.MonitorDetail);
        Run(vm.SimulateCyclesCommand);
        vm.SelectedTrack=null;
        check(vm.MonitorDetail.Contains("auswählen") && vm.MonitorFirstSpan==1,"unselected-monitor-row",vm.MonitorDetail);
        foreach (var i in new[]{-1,vm.CycleExamples.Length,vm.CycleDemo}) vm.CycleDemo=i;
        check(vm.MonitorPair && vm.MonitorRows.Length>0,"invalid-cycle-selection-preserves-pair",vm.MonitorStatus);
        for(int i=0;i<vm.CycleExamples.Length;i++)
        {
            vm.CycleDemo=i;
            Run(vm.SimulateCyclesCommand);
            var expected=vm.MonitorRows.Where(r=>r.Attention).ToArray();
            vm.AttentionOnly=true;
            check(vm.MonitorRows.SequenceEqual(expected) && vm.SelectedTrack==expected.FirstOrDefault(),
                "monitor-attention-filter-"+i,vm.MonitorDetail);
        }
    }
}
