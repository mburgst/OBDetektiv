# Validation v0.9.4 — source-only checkpoint

Baseline: OBDetektiv-v0.9.3.zip. No files removed; native J2534 project and LICENSE byte-identical to baseline. No new package dependencies or hardware requests.

Executed in this environment:
- XML parser for 10 XML/XAML/project/solution files; 11 ProjectReference paths exist.
- Static check of 64 distinct command references, four Click handlers and 14 tab headers against source; new page binding names checked. This is not a XAML compiler or runtime test.
- JSON and YAML parsing; independent Python verification of synthetic fixture sample counts, observed adjacent changes, uncertain intervals and marker ordering. Not execution of C# code.
- `python tools/check_history_schema.py` and `python tools/check_backup_sqlite.py`: passed (independent SQLite engine tests, not C# integration).
- ZIP integrity and unchanged file comparison.

Not executed: dotnet restore/build, C# Checks, Avalonia rendering/keyboard/DPI/dialog tests, CI, Windows packaging, native calls or actual vehicle tests. `dotnet`, C# compiler and PowerShell not available; curl to api.nuget.org failed DNS. No performance benchmark; telemetry allocation reductions are source inspection only. No independent Clean-Room or dependency license audit.

New regression cases cover demo, empty/incomplete evidence, long gap, zoom boundaries, strict time/marker order, pedal applicability, source normalization, size-duration constraints and JSON roundtrip/no overwrite. Run all Checks locally before hardware; then inspect UI at 900×650 and with Windows display scaling. Verify phase labels, unknown states, save-before-replace warning, file picker cancel, zoom extremes and keyboard focus. See FIRST-HARDWARE-TEST.md for the independent hardware gate. No real GRA acquisition yet.
