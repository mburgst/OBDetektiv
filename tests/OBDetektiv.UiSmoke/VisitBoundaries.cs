using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;
using static VisitRestartSmoke;

internal static partial class OfflineWorkflows
{
    private static void VisitBoundaries(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        var store=new HistoryStore(Path.Combine(dir,"versions.db"));
        var original=new VisitSession(profile:null){Notes="original"}.Snapshot();
        var one=store.SaveVisit(original,0);
        var single=new VisitVersionsViewModel(store,one,[one]);
        single.Comparing=true;
        single.TimeBasisIndex=1;
        check(!single.HasEarlier && !single.CanRestore && single.LeftHeading=="" &&
            single.Preview=="" && single.Heading.Contains("keinen früheren"),"version-empty-history",single.Heading);
        var two=store.SaveVisit(original with {Notes="later"},one.Revision);
        var versions=store.VisitVersions(one.Id,null);
        foreach (VisitIndex[] bad in new VisitIndex[][] {[],[one]})
        {
            try { _=new VisitVersionsViewModel(store,two,bad); check(false,"stale-current-version","stale accepted"); }
            catch(InvalidOperationException e) { check(e.Message.Contains("geändert"),"stale-current-version",e.Message); }
        }
        var browser=new VisitVersionsViewModel(store,two,versions);
        WaitUntil(()=>browser.CanRestore,"earlier saved version");
        browser.Selected=null;
        browser.Selected=two;
        browser.Selected=one;
        browser.Comparing=false;
        browser.TimeBasisIndex=-1;
        browser.TimeBasisIndex=browser.TimeBases.Count;
        browser.TimeBasisIndex=0;
        check(browser.TimeBasisIndex==0 && browser.Notes=="original" && browser.Selected==one &&
            browser.Later==two && browser.CanRestore,"invalid-selectors-keep-preview",browser.Preview);
        browser.TimeBasisIndex=2;
        check(browser.CanRestore && browser.TimeBasisIndex==2,"time-basis-does-not-clear-preview",browser.Preview);
        browser.Comparing=true;
        WaitUntil(()=>browser.HasChanges || browser.Preview.Contains("nicht verfügbar"),"note-only comparison");
        check(browser.Preview=="1 geänderter Bereich" && browser.Changes is [{Before:"original",After:"later"}] &&
            !browser.CanRestore,"single-note-change",browser.Preview);
        // Try to view revisions of a visit absent from this isolated database.
        var missing=new HistoryStore(Path.Combine(dir,"no-visit.db"));
        var unavailable=new VisitVersionsViewModel(missing,two,versions);
        WaitUntil(()=>unavailable.Preview.StartsWith("Vorschau nicht verfügbar"),"missing earlier entry");
        check(!unavailable.CanRestore && unavailable.Notes=="" && !unavailable.HasChanges,
            "broken-preview-does-not-allow-restore",unavailable.Preview);
        unavailable.Comparing=true;
        WaitUntil(()=>unavailable.Preview.StartsWith("Vergleich nicht verfügbar"),"missing comparison");
        check(!unavailable.Table.HasDetails && !unavailable.HasManeuvers && !unavailable.CanRestore &&
            store.LoadVisit(one.Id,null).Index==two,"broken-comparison-is-read-only",unavailable.Preview);

        var starting=vm.ActiveVisit;
        vm.SelectedSavedVisit=null;
        Run(vm.OpenSavedVisitCommand);
        check(vm.VisitStorageMessage.Contains("Termin nicht geöffnet") && vm.ActiveVisit==starting,
            "no-visit-selected",vm.VisitStorageMessage);
        Run(vm.RestoreVisitCommand);
        check(vm.VisitRecoveryError.Contains("Termin nicht geöffnet") && !vm.VisitStorageBusy,
            "no-recovery-candidate",vm.VisitRecoveryError);
        Run(vm.RestoreVisitVersionCommand);
        check(vm.VisitStorageMessage.Contains("nicht wiederhergestellt"),"no-restorable-version",vm.VisitStorageMessage);
        Run(vm.ShowVisitVersionsCommand);
        check(!vm.ShowingVisitVersions && vm.VisitStorageMessage.Contains("zuerst"),
            "unsaved-visit-versions",vm.VisitStorageMessage);
        vm.SelectedSavedVisit=one with {ProfileId=Guid.NewGuid().ToString("N")};
        Run(vm.OpenSavedVisitCommand);
        check(vm.VisitStorageMessage.Contains("aktuellen Profils") && vm.ActiveVisit==starting,
            "wrong-profile-selection",vm.VisitStorageMessage);
        vm.SelectedSavedVisit=one;
        Run(vm.OpenSavedVisitCommand);
        WaitUntil(()=>!vm.VisitStorageBusy,"missing visit selection");
        check(vm.VisitStorageMessage.Contains("Termin nicht geöffnet") && vm.ActiveVisit==starting,
            "deleted-before-open",vm.VisitStorageMessage);

        vm.VisitVehicle=new string('x',VisitReport.MaxVehicle+3);
        vm.VisitNotes="edited";
        long edits=starting.Edits;
        vm.VisitVehicle=vm.VisitVehicle;
        vm.VisitNotes=vm.VisitNotes;
        check(vm.VisitVehicle.Length==VisitReport.MaxVehicle && edits==starting.Edits,
            "bounded-profile-idempotent-edit",vm.VisitStorageStatus);
        vm.VisitVehicle=null!;
        vm.VisitNotes=null!;
        check(vm.VisitVehicle=="" && vm.VisitNotes=="","clear-optional-visit-fields",vm.VisitContents);
        vm.VisitNotes="saved";
        Run(vm.SaveVisitCommand);
        WaitUntil(()=>!vm.VisitStorageBusy,"saved prior to switch");
        var saved=vm.ActiveVisit.Persisted!;
        Run(vm.NewVisitCommand);
        var draft=vm.ActiveVisit;
        // A fast SQLite read may finish before the first await. Queue a real
        // autosave first. The save queue yields to the UI before taking its
        // snapshot, so the second edit always occurs while opening is pending.
        vm.VisitNotes="first local draft";
        vm.SelectedSavedVisit=saved;
        Run(vm.OpenSavedVisitCommand);
        check(vm.VisitStorageBusy && vm.ActiveVisit==draft,"switch-awaits-draft-autosave",vm.VisitStorageMessage);
        Run(vm.SaveVisitCommand);
        vm.VisitNotes="later local draft";
        WaitUntil(()=>!vm.VisitStorageBusy,"edited during resume");
        check(vm.ActiveVisit==draft && vm.VisitNotes=="later local draft" &&
            vm.VisitStorageMessage.Contains("geändert"),"switch-cannot-discard-edits",vm.VisitStorageMessage);
        Dispatch(async()=>await vm.FlushVisitsForCloseAsync());
        check(draft.Persisted is { } index && !draft.IsDirty &&
            new HistoryStore(HistoryStore.DefaultPath).LoadVisit(index.Id,index.ProfileId).Snapshot.Notes=="later local draft",
            "interrupted-switch-retains-latest-stored-edit",vm.VisitStorageStatus);
    }

    private static void ComparisonLimits(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        var empty=new VisitComparisonViewModel(null);
        empty.ShowDetails=true;
        empty.PairedOnly=true;
        empty.PageNumber=2;
        empty.Group="Drehzahl";
        check(!empty.ShowDetails && !empty.PairedOnly && empty.PageNumber==1 && empty.Range=="" &&
            empty.Rows.Count==0 && !empty.HasAlignment,"empty-comparison-controls",empty.Range);

        var start=DateTimeOffset.UnixEpoch;
        var basis=new VisitSnapshot(Guid.NewGuid(),null,start,VisitOrigin.Example,"demo","","","","",
            null,"",null,null,null,null);
        var demo=Telemetry.MakeDemo(1);
        VisitSnapshot At(params int[] times)=>basis with {Recording=new(Guid.NewGuid(),demo with {
            Frames=times.Select(t=>Telemetry.DemoFrame(t/1000d) with {CapturedAt=start.AddMilliseconds(t)}).ToArray()})};
        VisitComparisonViewModel Compare(VisitSnapshot a,VisitSnapshot b)=>
            new(VisitComparison.Inspect(a,b,VisitTimeBasis.Utc));
        var one=Compare(At(0,1000),At(200,5100));
        check(one.CanFilterPairs && one.Alignment.Contains("1 Zeitpaar") && one.Alignment.Contains("größter Abstand"),
            "one-approximate-match",one.Alignment);
        var other=Compare(At(0,1000),At(0,1000) with {Recording=new(Guid.NewGuid(),demo with {Vehicle="other"})});
        check(!other.CanFilterPairs && other.Alignment.Contains("Positionsvergleich"),
            "source-mismatch-has-no-pair-filter",other.Alignment);
        var rows=Compare(At(0,1000),At(0,1000,2000,3000,4000,5000));
        rows.PairedOnly=true;
        check(rows.CanFilterPairs && !rows.PairedOnly && rows.HasDetails,"pair-controls-need-details",rows.Alignment);
        rows.ShowDetails=true;
        int changed=0;
        rows.PropertyChanged+=(_,_)=>changed++;
        rows.Group="not-a-channel";
        rows.Group=rows.Group;
        rows.PageNumber=rows.PageNumber;
        rows.PageNumber=0;
        rows.PageNumber=rows.PageCount+1;
        rows.ShowDetails=true;
        rows.PairedOnly=false;
        check(changed==0 && rows.PageNumber==1 && rows.Rows.Count>0,"invalid-pagination-ignored",rows.Range);
        rows.PairedOnly=true;
        check(changed==1 && rows.Range=="0 Abweichungen" && !rows.HasPrevious && !rows.HasNext,
            "paired-filter-retains-empty-page",rows.Range);
        rows.ShowDetails=false;
        check(rows.Rows==rows.Summary && rows.Range=="","back-to-comparison-summary",rows.Range);
    }
}
