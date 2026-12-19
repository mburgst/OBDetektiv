# Validation v0.9.12

- Actual executed: `python tools/verify_source.py` (10 XML files, 11 project references, 19 tabs, 84 command properties, 21 handlers, 186 named types, 11 JSON examples); YAML parsed via PyYAML.
- Actual executed: Python SQLite schema and backup checks passed. These exercise SQLite only, not the C# provider.
- Byte comparison against v0.9.11 confirms all OBDetektiv.J2534 files and LICENSE unchanged. No new NuGet dependencies.
- 20 new C# assertions in Checks: CSV quote handling/limits, full-file validation, explicit timestamps, stable snapshot, normalized absolute pressure units, evidence links, note/revision handling and primary source. Not executed.
- Not performed: .NET compilation/restore, C# Checks, Avalonia visual/keyboard/scale validation, performance benchmarks, GD101 communication, actual Q5 GRA measurements, independent licensing/provenance audit. `dotnet` unavailable in this container. No new live commands.
- Parser optimization is source-level only; no measured performance claim. Import remains bounded and explicit. Investigation links do not change the existing priority or represent calculated information gain.
