using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class BindingEvidenceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject<T>(Action action, string reason) where T : Exception
        {
            try { action(); }
            catch (T) { check(true, reason); return; }
            throw new Exception("Unexpected acceptance: " + reason);
        }

        // All registrations, reports and journal events below are synthetic. No DLL is opened.
        string path = Path.GetFullPath("synthetic-driver.dll"), hash = new('A',64);
        var driver = new Driver("fixture","test","test","none","04.04",path,true,"x64");
        var binding = new ProbeDriverBinding(driver.Id,path,hash);
        check(ProbeDriverBinding.ForEcu(driver.Id,binding.Options()) == binding, "Bound option roundtrip");
        Reject<ArgumentException>(()=>ProbeDriverBinding.ForEcu(" ",binding.Options()), "Empty driver reference");
        Reject<ArgumentException>(()=>ProbeDriverBinding.ForEcu(driver.Id,null!),"Missing options");
        foreach (string[] options in new string[][] {
            [], ["--sha256",hash], ["--sha256",hash,"--dll-path",path,"extra"],
            ["--hash",hash,"--dll-path",path], ["--sha256",hash,"--path",path],
            ["--sha256",null!,"--dll-path",path], ["--sha256",hash,"--dll-path",null!] })
            Reject<ArgumentException>(()=>ProbeDriverBinding.ForEcu(driver.Id,options), "Reject malformed bound options");
        Reject<ArgumentException>(()=>ProbeDriverBinding.ValidateExpectation(null,path),"Path without digest");
        Reject<ArgumentException>(()=>ProbeDriverBinding.ValidateExpectation(hash,"relative.dll"),"Relative expectation");
        check(!ProbeDriverBinding.MatchesHash(hash,"") && !ProbeDriverBinding.MatchesHash(null,hash) &&
              ProbeDriverBinding.MatchesHash(hash,hash.ToLowerInvariant()),"Both digest inputs must be valid");
        foreach (var invalid in new[] { binding with { DriverId="" }, binding with { DriverId="other" },
            binding with { Sha256=new string('G',64) }, binding with { LibraryPath="" },
            binding with { LibraryPath="relative.dll" }, binding with { LibraryPath=path+".other" } })
            Reject<InvalidOperationException>(()=>invalid.RequireRegistration(driver),"Reject inconsistent binding");

        ProbeExportReview Exports(string state) => new("read",[
            new("PassThruOpen",true,"named"), new("PassThruClose",true,"named"),
            new("PassThruReadVersion",true,"named"), new("PassThruIoctl",false,state)]);
        var inspection = new DriverInspectionResult("offline-driver-inspection",driver.Id,"04.04","x64","x64",
            true,hash,true,true,"fixture") { RegisteredLibraryPath=path, ProbeExports=Exports("named") };
        binding.RequireInspection(driver,inspection);
        foreach (var invalid in new[] { inspection with { Source="simulation" }, inspection with { DriverId="other" },
            inspection with { RegisteredLibraryPath=null }, inspection with { Api="05.00" }, inspection with { PeArchitecture="x86" } })
            Reject<InvalidDataException>(()=>binding.RequireInspection(driver,invalid),"Reject unrelated inspection");
        foreach (var invalid in new[] { inspection with { ProbeExports=Exports("missing") },
            inspection with { ProbeExports=Exports("invalid-target") }, inspection with { ProbeExports=null },
            inspection with { Candidate=false }, inspection with { Sha256=null }, inspection with { Sha256=new string('B',64) } })
            Reject<InvalidOperationException>(()=>binding.RequireInspection(driver,invalid),"Reject unusable inspection");
        foreach (var other in new[] { driver with { LibraryPath="relative.dll" },driver with { Api="02.02" } })
            Reject<InvalidDataException>(()=>ProbeDriverBinding.FromInspection(other,inspection),"Registration does not match inspection");

        var utc = new DateTimeOffset(2020,1,1,0,0,0,TimeSpan.Zero);
        string id = Guid.NewGuid().ToString("N");
        var probe = new ProbeResult("hardware-probe",driver.Id,"test","test","04.04","ok",12.6,"ok")
            { JournalRunId=id, DriverSha256=hash, VoltageUtc=utc };
        string json=ReportJson.Serialize(probe);
        foreach (var invalid in new[] { probe with {DriverId=" "}, probe with {Source="simulation"},
            probe with {Firmware=new string('x',257)}, probe with {Status="bad\nline"}, probe with {DllVersion=null!},
            probe with {JournalRunId="abc"}, probe with {DriverSha256="abc"},
            probe with {SupplyVoltage=-1}, probe with {SupplyVoltage=41}, probe with {SupplyVoltage=null},
            probe with {VoltageStatus=null}, probe with {VoltageUtc=DateTimeOffset.MinValue} })
            Reject<InvalidDataException>(()=>ProbeEvidenceReview.ParseResult(ReportJson.Serialize(invalid)),
                "Reject inconsistent saved probe fields");
        foreach (string invalid in new[] { "[]", "{}", new string('x', ProbeEvidenceReview.MaxResultBytes+1),
            json.Replace("12.6","1e9999"), json.Replace("12.6","\"12.6\""), json.Replace("2020-01-01","2020-13-01"),
            json.Replace("+00:00","+01:00"), json.Replace("\"fixture\"","false") })
            Reject<InvalidDataException>(()=>ProbeEvidenceReview.ParseResult(invalid),"Reject malformed saved probe format");
        foreach (double volts in new[] {0d,40d})
            check(ProbeEvidenceReview.ParseResult(ReportJson.Serialize(probe with {SupplyVoltage=volts})).SupplyVoltage==volts,
                "Preserve format boundaries separately from assessment");

        var folder=Directory.CreateTempSubdirectory("obdetektiv-journal-test-");
        try
        {
            var answer=Path.Combine(folder.FullName,"fixture.json");
            File.WriteAllText(answer,json);
            Reject<InvalidDataException>(()=>ProbeEvidenceReview.Load(null,null),"Require at least one source");
            foreach (var (run,stage,state,association,label) in new[] {
                (id, WorkerStage.Connect, "different-operation","matching-recorded-id","anderen Operation"),
                (Guid.NewGuid().ToString("N"), WorkerStage.Process,"no-probe-phases","id-mismatch","abweichender Journal-Dateiname"),
                (Guid.NewGuid().ToString("N"), WorkerStage.Close,"close-failed","id-mismatch","Fehler beim Schließen") })
            {
                WorkerStageJournal.Append(folder.FullName,run,stage,StageState.Enter);
                if (stage==WorkerStage.Close) WorkerStageJournal.Append(folder.FullName,run,stage,StageState.Failed);
                string journal=Path.Combine(folder.FullName,run+".jsonl");
                var report=ProbeEvidenceReview.Load(answer,journal);
                check(report.Journal?.State==state && report.Journal.Association==association &&
                    ProbeEvidenceReview.Summary(report).Contains(label),"Saved journal association and phase state: "+state);
                check(ProbeEvidenceReview.Load(null,journal).Journal?.Association=="journal-only","Separate journal review");
            }
            var detached=probe with { JournalRunId=null, DriverSha256=null, VoltageUtc=null,
                SupplyVoltage=null, VoltageStatus=null };
            File.WriteAllText(answer,ReportJson.Serialize(detached));
            var alone=ProbeEvidenceReview.Summary(ProbeEvidenceReview.Load(answer,null));
            check(alone.Contains("Spannung unbekannt") && alone.Contains("Kein Worker-Journal") &&
                !alone.Contains("DLL SHA-256"),"Standalone probe without measured voltage or digest");
            var separate=Guid.NewGuid().ToString("N");
            foreach(var stage in new[]{WorkerStage.Process,WorkerStage.Open,WorkerStage.Version,WorkerStage.Close})
            {
                WorkerStageJournal.Append(folder.FullName,separate,stage,StageState.Enter);
                if(stage!=WorkerStage.Process) WorkerStageJournal.Append(folder.FullName,separate,stage,StageState.Completed);
            }
            WorkerStageJournal.Append(folder.FullName,separate,WorkerStage.Process,StageState.Completed);
            string recorded=Path.Combine(folder.FullName,separate+".jsonl");
            var unlinked=ProbeEvidenceReview.Load(answer,recorded);
            var unlinkedText=ProbeEvidenceReview.Summary(unlinked);
            check(unlinked.Journal is {Association:"unlinked",State:"probe-phases-returned"} &&
                unlinkedText.Contains("Zuordnung offen") && unlinkedText.Contains("UTC-Abstände"),
                "Completed stage timeline is not proof of association");
            check(ProbeEvidenceReview.Summary(ProbeEvidenceReview.Load(null,recorded)).Contains("Keine Adapterantwort"),
                "A journal alone cannot replace a recorded probe");
            File.WriteAllText(answer,new string('x',ProbeEvidenceReview.MaxResultBytes+1));
            Reject<InvalidDataException>(()=>ProbeEvidenceReview.Load(answer,null),"Oversized response on disk");
        }
        finally { folder.Delete(true); }
    }
}
