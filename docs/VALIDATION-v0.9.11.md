# Validation 0.9.11

Source-only development snapshot. The .NET SDK, C# compiler and PowerShell are not available in this environment; NuGet hostname resolution did not return an address. No build, actual C# tests, UI rendering or hardware operations were performed.

Executed: `tools/verify_source.py` (10 XML files, 11 project references, 19 tabs, 82 command bindings, 20 click handlers, 180 named source types, 11 JSON examples); `tools/check_history_schema.py`; `tools/check_backup_sqlite.py`; independent Python reference checks for the synthetic event fixture and the missing/gap/AND unit fixture; YAML parsing. All passed within their limited scope. Source comparisons verify all `src/OBDetektiv.J2534/` files and LICENSE are byte-identical to 0.9.10.

Added 16 C# assertions/rejection tests for rule parsing and semantics, not executed. Added two example CI paths (simulation and synthetic external CSV); CI not run. No new dependencies, no new hardware calls, no verified OEM rules. Fingerprints are not authentication, and all package thresholds are illustrative. No independent license/provenance audit. Before release: local `dotnet build OBDetektiv.slnx`, `dotnet run --project tests/OBDetektiv.Checks`, smoke test import/analysis/markers/save and stale-result clearing, GD101 bench and verified Audi routing/GRA measurement evidence.
