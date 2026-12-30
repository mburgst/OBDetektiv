# Offline tests and coverage

Use the stable .NET 10 SDK selected by [global.json](../global.json). Run the following in the repository root. The first restore needs the packages or a populated NuGet cache. No step requires a driver, adapter or car.

## Windows x64 startup

The Windows entry point registers Win32, Skia and [HarfBuzz text shaping](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes) directly. Other platforms keep automatic platform selection. The startup timer reads the current process creation time in UTC through Win32. UI preferences use [generated JSON metadata](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/reflection-vs-source-generation). When changing startup code, test both a new profile and an existing preference file. An empty profile skips deserialization.

The win-x64 ReadyToRun desktop sets [System.Runtime.TieredCompilation.CallCountingDelayMs](https://github.com/dotnet/runtime/blob/v10.0.0/src/coreclr/vm/eeconfig.cpp#L609-L610) to 1000. This gives .NET more time between bursts of startup activity before it counts calls for higher optimization tiers. The delay can also postpone optimization of other hot methods. After a runtime upgrade, check the generated `OBDetektiv.Desktop.runtimeconfig.json` and compare cold launches with the default setting. Record both navigation times and the number of methods compiled by the Loaded event in a separate instrumented build.

After changing the desktop code, run `.\start.ps1 -Prepare` once from the repository root. This compiles a framework-dependent ReadyToRun build in `artifacts/desktop-local/win-x64` using the .NET SDK. The first compilation needs the SDK runtime packs or access to NuGet. The desktop project also enables ReadyToRun when publishing Release packages for win-x64. Only the local preparation script opts into precompiling NuGet dependencies. It isolates intermediate files in `artifacts/desktop-local/build` to avoid reusing incompatible composite images left by other publish modes. Packages retain the original third-party DLLs for byte-for-byte verification against their archives. The regular Release build remains available for coverage. CLI and worker builds are unchanged.

Open `artifacts\desktop-local\win-x64\OBDetektiv.Desktop.exe` directly for the fastest start. This runs the prepared version until you rebuild it. On Windows the app temporarily raises its own priority from Normal to AboveNormal. The first pointer release or key press restores Normal after the target control receives the event. The fallback timer uses the time left in the first five seconds since Windows created the process. A process that has already spent five seconds loading the runtime keeps its original priority. Timer execution can be delayed by the scheduler. The exit path also restores Normal. The app leaves other priority settings unchanged.

For a source-aware launch, use `.\start.ps1`. It checks the source, project and central build files against the local build stamp. When the optimized build is absent or out of date, the launcher uses the original SDK command. Repeat preparation after an SDK update. To measure just the executable, without a new build or the launcher, run the following in PowerShell on an interactive Windows desktop.

```powershell
.\tools\measure-startup.ps1 -Runs 5
.\tools\measure-startup.ps1 -RegularBuild -Runs 5
```

To test the five-second target under CPU load, run `.\tools\measure-startup.ps1 -UnderLoad -Runs 10 -Verbose` on a Windows machine available for stress testing. This deliberately uses one normal-priority worker per logical processor. Workers start two seconds before each timed launch and stop at navigation readiness, with a 60-second limit per run. Windows processor times give the system-wide busy fraction over each launch. The test reports unrounded percentages and fails if any average rounds below 100% (less than 99.5%) or any navigation time reaches 5,000 ms. Record competing jobs as well. A fully busy CPU can have very different numbers of runnable threads waiting for time.

For a trusted unpacked Windows preview, pass its directory with `-PreviewFolder`. The package workflow measures three direct launches after the launcher and simulation checks. It reports timings without enforcing a time limit of five seconds on shared runners. Compare the same type of build under similar system load. Check individual runs as well as the median and maximum.

[The timing script](../tools/measure-startup.ps1) launches a new process with a separate empty profile for each sample. All four timestamps start just before `Start-Process`.

| Timestamp | Event |
| --- | --- |
| `LaunchMs` | The launch call returns. Application initialization may already be underway. |
| `WindowMs` | The process has a nonzero main window handle and responds to Windows. |
| `AutomationWindowMs` | Windows UI Automation has resolved the window and verified its process ID on the successful poll. |
| `NavigationMs` | The main tab strip exposes exactly eight tab items and the first explicitly reports that it is enabled. |

The [observer](../tools/StartupNavigation.cs) initializes the UI Automation client **after launch**, while the desktop starts. It requests a fresh [cached snapshot](https://learn.microsoft.com/en-us/dotnet/framework/ui-automation/caching-in-ui-automation-clients) of the immediate children of the `Pages` tab strip. Tabs elsewhere in the window cannot fill gaps in the navigation. A disappearing element or a [UI Automation timeout](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-error-codes) allows another poll within the original 45-second budget. The clock keeps running. A different process ID fails immediately.

The five-second test uses the full `NavigationMs` value. `WindowToNavigationMs` includes the window lookup and all polls. Subtract `AutomationWindowMs` from `NavigationMs` to isolate the final tab check. The script verifies that the startup priority has been released, then requires a normal exit and empty standard error. Disk and OS caches are retained between runs. Run on an idle host for comparisons. The timings exclude a populated database, recovered visits and the first use of a deferred page. Shared CI checks detection without a timing gate.

### Startup with limited RAM

On Windows the desktop chooses software rendering for the session if at most 2 GiB of physical memory are available or the process has a hard working set limit of 160 MiB or less. This avoids creating a GPU context and its buffers. Frequent redraws can take more CPU time. A soft working set target is ignored. If neither condition is known to apply, Avalonia selects its usual renderer. The application never changes the memory limit.

```powershell
.\tools\measure-startup.ps1 -UnderLoad -WorkingSetMiB 96 -Runs 20 -Verbose
```

The optional `-WorkingSetMiB` parameter accepts 64–1024 MiB. The test sets and verifies a hard working set maximum on the new desktop process immediately after launch. Windows can start executing code before the limit is applied. The limit lasts until process exit. Other applications keep their memory. This test exercises a restricted resident working set. System-wide memory pressure, paging delays and competing disk access can differ on a real machine.

`ResidentMiB` and `PeakResidentMiB` report the current and peak working set sampled just after navigation is detected. `PrivateMiB` reports private committed memory, which can include nonresident pages. A transient peak can exceed the requested limit. The five-second test still uses the entire elapsed time, including the launch call, limit setup and Windows UI Automation.

### Cold start in Windows Sandbox

On a Windows x64 test machine with Windows Sandbox, `wsb.exe`, PowerShell 7 and a stable .NET 10 x64 runtime installed, run the following from the repository root.

```powershell
.\start.ps1 -Prepare
.\tools\measure-sandbox-startup.ps1 -Runs 2 -Verbose
```

Each invocation creates one fresh 2048 MiB guest. Count **only run 1** as a cold application launch. Further runs in that guest are controls with a new profile and potentially cached files. Invoke the script again for each independent guest. The host file cache is left intact. Record host load separately since a busy host can delay the guest.

The script copies the local desktop, .NET runtime and timing tools from a read-only archive onto guest storage before starting the timer. Networking, clipboard sharing and virtual GPU support are disabled. The guest can write to a temporary results directory. A process-local RemoteSigned policy lets Windows PowerShell run the local test in the guest. The script prints the results, stops its own guest and removes its temporary files.

The same [measurement](../tools/measure-startup.ps1) runs with `-UnderLoad -MeasurePaging` in the guest. There is no separate working set limit. Every sample must reach at least 99.5% measured guest CPU use and show navigation in strictly less than 5000 ms, including UI Automation. A setup timeout or an incomplete sample gives no passing result.

The window check requires a nonzero handle and a responding process. A zero `IntPtr` can evaluate to true in PowerShell. If the check times out, record the failure separately and leave both window and navigation times unknown.

### Investigate slow Windows launches

Run the following command on a desktop available for stress testing. Keep the first sample, including any failure. A first launch after a build can behave differently from a repeated launch of the same files. No system cache is flushed and the page file is left alone. Record whether the machine has just booted, which build is used and which other jobs are running.

```powershell
.\tools\measure-startup.ps1 -MeasurePaging -UnderLoad -WorkingSetMiB 96 -Runs 20 -Verbose
```

Compare `LaunchMs`, `WindowMs` and `NavigationMs` first. `WindowCpuMs` is the accumulated CPU time of the desktop process at the window check. `WindowToNavigationMs` is the remaining elapsed time up to detection of the tabs, including UI Automation. A large gap between elapsed and CPU time alone does not identify the cause of the delay.

The optional paging sample starts just before the timed launch and ends immediately after tab detection. Counter access requires working Windows performance counters. An unavailable or invalid counter fails the measurement.

| Field | Scope and interpretation |
|---|---|
| `AvailableMiB` | Physical memory available on the host just before launch |
| `ProcessPageFaults` | All page faults of the desktop process, including faults resolved from RAM |
| `SystemPageReads` | Disk read operations to resolve hard page faults across Windows |
| `SystemPagesIn`, `SystemPagesOut` | Pages read and written across Windows during the sample |

These are differences of cumulative Windows counters for the entire interval, except for available memory and the process total. The [Windows paging counters](https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/how-to-determine-the-appropriate-page-file-size-for-64-bit-versions-of-windows) include reads from mapped files such as DLLs. They cannot establish how many reads came from the page file or which process caused them. Repeat without `-WorkingSetMiB` to distinguish a process limit from low system memory.

## Quick regression test

```powershell
dotnet test OBDetektiv.slnx -c Release
```

[The test target](../tests/Directory.Build.targets) starts three console suites, checks their exit codes and requires PASS output from each. The counts are successful checks, including individual assertions. These programs run as a whole. VSTest discovery, per-method filters and TRX loggers do not apply. A failed process fails the build. After a Release build, run any of the executables directly to see individual checks.

```powershell
dotnet run --project tests/OBDetektiv.Checks -c Release --no-build
dotnet run --project tests/OBDetektiv.CliChecks -c Release --no-build
dotnet run --project tests/OBDetektiv.UiSmoke -c Release --no-build
```

## Full checks

The [build workflow](../.github/workflows/build.yml) uses Windows and Ubuntu, Release builds with warnings treated as errors, all three C# suites, Python reference checks and the same CLI examples. The Windows job also runs the full local validation script, coverage and a separate online NuGet review. Ubuntu checks the portable components. Actual vehicle communication is outside CI.

```powershell
.\validate-offline.ps1
py -3.12 -B tools/check_docs.py
py -3.12 -B tools/check_cli_examples.py
```

Use Windows PowerShell 5.1 or PowerShell 7 for the first command. Check the final success message. Per-process logs, including expected refusals, stay under `%LOCALAPPDATA%\OBDetektiv\offline-validation`. Do not upload them. The CLI examples use a fresh temporary directory. They leave only a synthetic benchmark in `artifacts/ci/`. Linux users can run the Python commands with `python3` and Python 3.12 after the Release build.

Use the [Windows checklist](WINDOWS-KLICKTEST.md) to check scaling, keyboard navigation, dialogs and backup recovery. The headless test includes the SET example used by both READMEs. To regenerate its four source frames, append `-- --shots PATH` to the UiSmoke command. Check each image for machine-specific paths before sharing it. Other screenshots can contain private paths.

## Measuring coverage

Use PowerShell 7 after the Release build. Run this separately from other builds and tests. Coverlet instruments the assemblies in the two test output folders and restores them on exit. The script requires a completion message from both suites. If a test host terminates early, check the corresponding log for the first failure and repeat the full run after fixing it. An LCOV file alone does not establish that both suites completed.

```powershell
dotnet tool restore
./tools/check-coverage.ps1
```

The [local tool manifest](../dotnet-tools.json) pins [Coverlet Console](https://www.nuget.org/packages/coverlet.console) for development only. It is MIT-licensed and stays outside the distributed app. The script combines the two runs and reports line and branch coverage of Core, Desktop, History and J2534. Coverlet can count branches in the totals without listing each one in LCOV. The local `checks.json` is the intermediate result. Use the merged `coverage.json` in the same directory for branch locations by method, including the desktop fixtures. Both JSON files contain local paths and stay out of version control and CI uploads. The LCOV file in `artifacts/coverage/<run>/coverage.info` uses repository-relative paths. Only this file, the repository-relative CLI report, the synthetic benchmark and the dependency inventory are retained as development artifacts for seven days. The counts exclude separate CLI runs. Coverage measures executed code, not diagnostic accuracy or vehicle compatibility.

## Additional offline checks

The desktop suite uses actual Avalonia controls and an isolated picker for file selection. It reads synthetic examples and writes into a temporary profile. It exercises cancellations, failed imports, text escaping, backup recovery and refusal to overwrite files. The coverage run also starts separate processes for the visit stages. They include abrupt exits after a confirmed save and after reopening a previous visit, plus confirmation and dismissal of the recovery offer. Two further processes preview archived visit versions, reject a concurrent update, restore an older version, resume automatic saves and recover the previous evidence after restart. The UI tests also compare two archived revisions, switch selections quickly and verify that the active visit remains untouched. CLI checks cover version lists, summaries, comparisons with and without details, explicit confirmation and conflicts.

Run these commands after the Release build and tool restore. Use separate runs because Coverlet temporarily instruments assemblies on disk.

```powershell
py -3.12 -B tools/check_cli_boundaries.py
pwsh -NoProfile -File ./tools/check-cli-coverage.ps1
py -3.12 -B tools/test_distribution.py
py -3.12 -B tools/check_source_history.py
```

The [CLI coverage script](../tools/check-cli-coverage.ps1) reports only the managed CLI assembly in `artifacts/coverage/<run>/cli.info`. It first runs `OBDetektiv.CliChecks` against a byte-identical copy of the CLI. This suite checks confirmations, argument parsing, response handling and serial framing in memory. It passes a recording implementation to `ElmCommands.Match` to verify all five ELM command contracts. Only the CLI entry point supplies the device implementation. The tests never start an internal device worker or open a port. Coverlet merges those hits with the CLI examples, process contract tests and Windows offline validation. Each branch counts once. The validation option `-NoBuild` reuses the instrumented build and retains all test cases. The regular validation command still restores and builds. The [history scanner](../tools/check_source_history.py) needs a full local clone. It checks reachable Git objects and historical file names, including deleted files. It reports object identifiers and categories without printing matched data. It cannot determine authorship or review uncommitted files.

For a reviewed Windows candidate with its original sidecar, draft notes, unpacked directory and local package cache, generate a separate, file-complete inventory. Supply the trusted ZIP digest and a fresh output path outside the package.

```powershell
py -3.12 -B tools/distribution_sbom.py $archive $expectedSha256 $output
```

The sidecar augments the embedded SBOM with hashes of the documentation, licenses and SBOM itself. It preserves the native linkage limitations. It does not modify the candidate or publish an asset.

## What the offline branch tests cover

The desktop smoke suite uses a test implementation of `IDesktopWorker` to check approvals, cancellation, driver and port mismatches, malformed responses, and loss of a confirmed close. It creates a zero-byte marker in the temporary profile. The test implementation never starts it. The application constructor still selects the production client. The response fixtures run on Windows.

`EngineSessionChecks` feeds the existing fixed session sequence through the real receive loop using synthetic delivery envelopes and a virtual clock. It verifies request order, the single-write rule, pending and late replies, and stops on incomplete bitmaps. These tests do not load a driver or establish a vehicle route. The offline checks also validate archived input, missing samples, report provenance, comparison thresholds and consistency between SQLite metadata and payloads.

Run `./tools/check-coverage.ps1 -IncludeCli` for the combined result used on Windows CI. This runs the four-module suite, then the CLI contracts, examples and full offline validation against the same Release build. It adds covered and total counts before dividing and retains separate LCOV files. Keep generated branches and native integration paths in the denominator. The files identify uncovered locations, but they do not establish which branches require physical hardware.

## Before packaging

```powershell
pwsh -NoProfile -File ./tools/check-nuget.ps1
```

This separate online check covers direct and transitive NuGet packages. Review tool versions, native components and licensing separately. Follow the [Windows preview instructions](WINDOWS-PREVIEW.md) and [release gates](RELEASE-GATES.md). Review every change in the outgoing history before pushing. Source changes, draft creation and release publication require their respective owner approvals.
