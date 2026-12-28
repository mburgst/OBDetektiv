using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void EditorBounds(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        vm.MeasurementPan=1;
        check(vm.MeasurementWindowText.Contains("Keine gültige") && vm.MeasurementStatus.Contains("Keine Aufzeichnung"),
            "no-recording-cursor",vm.MeasurementStatus);
        Run(vm.MeasurementAddMarkerCommand);
        check(vm.MeasurementMarkerRows.Count==0 && vm.MeasurementStatus.Contains("Cursorposition"),
            "no-markers-without-frame",vm.MeasurementStatus);
        try { vm.ExportWorkspace(); check(false,"empty-workspace","export succeeded"); }
        catch(InvalidOperationException) { check(vm.MeasurementRows.Count==0,"empty-workspace",vm.MeasurementStatus); }
        Run(vm.MeasurementDemoCommand);
        vm.MeasurementZoom=2;
        vm.MeasurementPan=40;
        vm.MeasurementA=10;
        vm.MeasurementB=75;
        var selected=vm.ExportMeasurement();
        foreach(double position in new[]{double.NegativeInfinity,double.PositiveInfinity,double.NaN,-0.01,100.01})
        {
            vm.MeasurementPan=vm.MeasurementA=vm.MeasurementB=position;
            check(vm.MeasurementPan==40 && vm.MeasurementA==10 && vm.MeasurementB==75 &&
                ReferenceEquals(selected,vm.ExportMeasurement()),"invalid-coordinate-"+position,vm.MeasurementWindowText);
        }
        foreach(int i in new[]{-1,vm.MeasurementMetricOptions.Length,vm.MeasurementMetric1}) vm.MeasurementMetric1=i;
        foreach(int i in new[]{-1,4,2}) vm.MeasurementZoom=i;
        vm.MeasurementB=75;
        check(ReferenceEquals(selected,vm.ExportMeasurement()),"ignore-invalid-or-unchanged-track",vm.MeasurementStatus);
        vm.MeasurementReference="10";
        var anchored=vm.ExportMeasurement();
        vm.MeasurementReference="10";
        check(ReferenceEquals(anchored,vm.ExportMeasurement()),"same-reference-keeps-reviewed-measurement",vm.MeasurementStatus);
        vm.MeasurementMetric4=1;
        check(vm.MeasurementReference=="10","keep-primary-reference",vm.MeasurementStatus);
        vm.MeasurementMetric1=0;
        check(vm.MeasurementReference=="" && vm.MeasurementRows.Count==3,"clear-stale-primary",vm.MeasurementStatus);
        vm.MeasurementReference=null!;
        vm.MeasurementNote=null!;
        foreach(var label in new[]{" ",new string('x',101),"x\ty"})
        {
            vm.MeasurementNote=label;
            Run(vm.MeasurementAddMarkerCommand);
            check(vm.MeasurementStatus.Contains("Markierung") && vm.MeasurementMarkerRows.Count==0,
                "invalid-marker-"+label.Length,vm.MeasurementStatus);
        }
        var snapshot=vm.ExportWorkspace();
        vm.ImportWorkspace(snapshot with {Markers=null,ManualReference=12.5});
        check(vm.MeasurementMarkerRows.Count==0 && vm.ExportWorkspace().ManualReference==12.5,
            "load-workspace-without-markers",vm.MeasurementStatus);
        vm.MeasurementMetric1=vm.MeasurementMetric2=vm.MeasurementMetric3=vm.MeasurementMetric4=0;
        check(vm.MeasurementRows.Count==0 && vm.MeasurementWindowText.Contains("Keine gültige"),
            "remove-last-measurement-track",vm.MeasurementStatus);
        vm.ImportWorkspace(snapshot);
        check(vm.MeasurementRows.Count==3 && vm.MeasurementReference=="","restore-measurement-selection",vm.MeasurementStatus);
    }

    private static void SignalPhaseEdges(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        check(!MainViewModel.DigitalLimitReached(DigitalSignals.MaxMilliseconds,DigitalSignals.MaxSamples-1) &&
            MainViewModel.DigitalLimitReached(1,DigitalSignals.MaxSamples),
            "digital-sample-count-limit", "");
        Run(vm.DigitalStartCommand);
        vm.AddDigital("none",DigitalSignals.MaxMilliseconds);
        var atLimit = vm.ExportDigital();
        check(atLimit.Samples is [{ Milliseconds: DigitalSignals.MaxMilliseconds }] && vm.DigitalEditable,
            "digital-endpoint-included", vm.DigitalStatus);
        vm.AddDigital("none",DigitalSignals.MaxMilliseconds);
        check(vm.DigitalStatus.Contains("doppelt") && ReferenceEquals(atLimit,vm.ExportDigital()) && vm.DigitalEditable,
            "digital-duplicate-preserves-last-sample", vm.DigitalStatus);
        vm.AddDigital("none",DigitalSignals.MaxMilliseconds+1);
        check(vm.DigitalStatus.Contains("Aufzeichnungsgrenze") && !vm.DigitalEditable && ReferenceEquals(atLimit,vm.ExportDigital()),
            "digital-limit-stops-without-adding", vm.DigitalStatus);

        foreach (var step in new[]{"on","off","resume","brake-pedal"})
        {
            int index=vm.DigitalStepOptions.ToList().IndexOf(step);
            if(index<0)throw new Exception("Missing digital step "+step);
            vm.DigitalStepIndex=index;
            vm.DigitalStepIndex=-1;
            vm.DigitalStepIndex=vm.DigitalStepOptions.Count;
            vm.DigitalStepIndex=index;
            Run(vm.DigitalStartCommand);
            var initial=vm.ExportDigital();
            Run(vm.DigitalStartCommand);
            Run(vm.DigitalDemoCommand);
            bool pedal=DigitalSignals.Pedal(step);
            check(initial.Step==step && ReferenceEquals(initial,vm.ExportDigital()) &&
                vm.DigitalColumnEnabled==!pedal && vm.DigitalLaneText.Contains("STG 16")==!pedal &&
                vm.DigitalPhaseHint.Contains("Ausgangszustand") && vm.DigitalNextPhase.Contains("Vorher"),
                "signal-start-"+step,vm.DigitalHeading);
            foreach(int i in new[]{-1,vm.DigitalValueOptions.Length})
            {
                vm.DigitalEngineIndex=i;
                vm.DigitalColumnIndex=i;
            }
            check(vm.DigitalColumnIndex==0 && vm.DigitalEngineIndex==0,"ignore-invalid-bits-"+step,vm.DigitalHeading);
            for(int phase=0;phase<3;phase++)
            {
                vm.DigitalColumnIndex=phase==0?3:2;
                vm.DigitalEngineIndex=phase==0?0:phase==1?3:1;
                // Manual samples must have distinct millisecond timestamps.
                Thread.Sleep(3);
                Run(vm.DigitalPhaseCommand);
                var sample=vm.ExportDigital().Samples.Last();
                check(vm.DigitalEngineIndex==0 && vm.DigitalColumnIndex==0 && sample.ColumnReportedUnsupported==(!pedal && phase==0) &&
                    sample.EngineReportedUnsupported==(phase==1) && (!pedal || sample.Column==null),
                    $"signal-reset-{step}-{phase}",vm.DigitalStatus);
                if (phase==0)
                    check(vm.DigitalPhaseHint.Contains("betätigen") && vm.DigitalNextPhase.Contains("Während"),
                        "signal-during-"+step,vm.DigitalPhaseHint);
                if (phase==1)
                    check(vm.DigitalPhaseHint.Contains(step is "on" or "off" ? "Raststellung":"loslassen") &&
                        vm.DigitalNextPhase.Contains("Nachher"),"signal-return-"+step,vm.DigitalPhaseHint);
            }
            Run(vm.DigitalPhaseCommand);
            check(vm.ExportDigital().Samples.Count==3 && !vm.DigitalCanMark && vm.DigitalPhaseHint.Contains("vollständig"),
                "no-fourth-phase-"+step,vm.DigitalStatus);
            vm.DigitalZoomIndex=2;
            vm.DigitalZoomIndex=-1;
            vm.DigitalZoomIndex=vm.DigitalZoomOptions.Length;
            vm.DigitalZoomIndex=2;
            vm.DigitalPan=-1;
            check(vm.DigitalZoomIndex==2 && vm.DigitalPan==0 && vm.DigitalTimeText.Contains("Phasenmarkierung"),
                "signal-window-"+step,vm.DigitalTimeText);
            Run(vm.DigitalStopCommand);
            var stopped=vm.ExportDigital();
            Run(vm.DigitalSampleCommand);
            check(ReferenceEquals(stopped,vm.ExportDigital()) && !vm.DigitalColumnEnabled,
                "no-sample-after-stop-"+step,vm.DigitalStatus);
        }
    }
}
