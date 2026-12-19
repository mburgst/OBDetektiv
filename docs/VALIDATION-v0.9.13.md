# Validation v0.9.13 (source checkpoint)

Executed in this environment:
- `python tools/verify_source.py`: passed; 10 XML/project files, 11 project references, 19 navigation pages, 87 command properties, 21 click handlers, 192 named type declarations, 11 JSON examples.
- `python tools/check_history_schema.py` and `python tools/check_backup_sqlite.py`: passed; independent Python SQLite checks, not the C# provider.
- YAML parsing and archive comparison: passed; no previous files removed, MIT license and all OBDetektiv.J2534 files byte-identical to v0.9.12.
- Independent Python combinatorial reference check: 16,383 cases comparing the separated-pair formula with direct pair enumeration. This tests the arithmetic identity, not the C# implementation or the model signatures.

Not executed: .NET compilation, all C# checks (including new virtual-vehicle assertions), CI, Avalonia visual/runtime tests, performance benchmarks, hardware tests. No dotnet executable found in the environment; NuGet DNS resolution fails. No new package dependencies or hardware requests. No public release, no independent license/provenance audit.

Known limits: closed seven-model toy library, eleven observations, no actual CAN/TP2/J2534 simulation or verified vehicle identities. Logical module response observations remain outside the dossier. Explicit GUI replacement; no auto-save. Synthetic rankings are not real diagnostic probabilities. Native vehicle communication and OEM signal definitions still require validation. Automatic transmission is a synthetic assumption, not the user's confirmed configuration.
