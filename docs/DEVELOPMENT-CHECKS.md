# Development checks and performance (v0.9.8)

Before adding further native operations, run the following from the repository root on your Windows computer (no adapter required):

```powershell
dotnet --info
dotnet restore OBDetektiv.slnx
dotnet build OBDetektiv.slnx -c Release --no-restore
dotnet run --project tests/OBDetektiv.Checks -c Release --no-build
dotnet run --project src/OBDetektiv.Cli -c Release --no-build -- status
dotnet run --project src/OBDetektiv.Cli -c Release --no-build -- bench 5
dotnet run --project src/OBDetektiv.Desktop -c Release --no-build
```

The `global.json` selects .NET 10 stable with feature-band roll-forward, not an exact reproducible SDK pin. `Directory.Build.props` sets the product version; status and UI read the assembly version, preparation and packaging read the project property. This fixes earlier hardcoded 0.9.2 packaging and worker version check. The prior script's architecture and native message-size checks remain. No automatic adapter/ECU probe as part of these checks.

Optional Python offline checks. The correlation reference requires Python 3.10 or later.

```powershell
python tools/verify_source.py
python tools/check_history_schema.py
python tools/check_backup_sqlite.py
```

## GUI smoke checklist

- Start at minimum window size and check 100%/150% display scaling, scroll all 18 tabs, reach last page, switch theme and language. Detailed pages still German.
- Demo case: verify simulation heading, recommendation, related faults, notes and save/open. Add blocked note, merge the synthetic digital capture, ensure stale note is retained and current step is undocumented. Verify missing evidence remains unknown. Reject manual case + demo capture. Compare with the previously saved revision; changed primary signals and recommendations must be visible. Check HTML does not interpret notes as HTML.
- Start a manual case with an empty signal matrix and unknown transmission; inspect missing data. Select automatic; update matrix and verify clutch exclusion. No hardware commands should be invoked.
- Import malformed/oversize JSON, cancel picker, try saving to an unwritable destination; old case remains intact after invalid import.
- Existing history, backup, charts, native readiness page, simulation, source labels and worker timeout behavior must remain intact. Do not use real hardware in this smoke test.

## Benchmark

`bench [1..50]` warms up and measures recording review, four-track measurement analysis and dossier review on synthetic data. Reports median and maximum wall-clock milliseconds and average managed allocations on the calling thread. Includes Core validation but excludes UI, driver, native peak memory and startup. No invented performance metrics or thresholds. Compare on the same machine and .NET/runtime configuration. RecordingReview now uses shared statistics without two intermediate arrays per PID; no measured speedup yet.

CI is prepared for Windows/Linux with offline tests and development-only artifact reports. The NuGet inventory is not a complete SBOM or license report. CI not executed here, no GitHub release or repo creation. Verify dependencies, package notices and independent provenance before any publication. `package-windows.ps1` produces a local development package only. Hardware verification remains P0 and must follow FIRST-HARDWARE-TEST.md with actual user approval.
