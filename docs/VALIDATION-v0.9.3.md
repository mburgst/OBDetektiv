# Validation — 0.9.3 (source preview)

## Executed
- Parsed 10 XML/XAML/project/solution files and checked 11 project reference paths.
- Checked 59 distinct XAML command binding names against the view-model source, two event handler names against code-behind, one tab control, 13 pages and dashboard page indices. This is static name/structure checking, not XAML compilation or a UI test.
- Parsed JSON and YAML fixtures/configuration; confirmed synthetic inventory module addresses, counts and UDS response identifiers independently using Python.
- Ran existing Python SQLite schema and backup checks successfully (not C# integration).
- Compared all native J2534 source/project files and MIT LICENSE byte-for-byte against v0.9.2; unchanged. No new package references or native query paths.
- Verified ZIP integrity.

## Not executed / blockers
- No .NET SDK, no PowerShell or C# compiler in this environment; NuGet hostname lookup failed. Full restore/build and C# checks (including 15 new assertions), Avalonia XAML compilation, native file dialogs and GUI smoke tests are pending. No runtime/performance benchmark. GUI minimum size and DPI behavior still need local verification.
- No GD101 attached. No vehicle measurement, new live gateway query, verified VAG route, real GRA acquisition or live KWP/TP2 transport. The inventory is external/manual offline evidence only.
- No independently audited clean-room/dependency provenance or release licensing audit. No GitHub publication.

## Local verification order
1. `dotnet restore OBDetektiv.slnx`; `dotnet build OBDetektiv.slnx --no-restore`; `dotnet run --project tests/OBDetektiv.Checks`.
2. `dotnet run --project src/OBDetektiv.Cli -- inventory-review examples/inventory-synthetic.json`.
3. `dotnet run --project src/OBDetektiv.Desktop`: verify all 13 tabs, selected state and keyboard operation, dashboard shortcuts, 900×650 and scaled layouts, dark/light, inventory search/demo/open/save/cancel/invalid file, simulation/replay and both plots. Use offline workflows only at first.
4. Review FIRST-HARDWARE-TEST.md and Q5-EVIDENCE.md before any live test; confirm the correct vendor driver, architecture and build, then follow individual stationary approvals. No guessed ECU route.
