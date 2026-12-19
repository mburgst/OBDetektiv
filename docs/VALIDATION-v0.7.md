# Validation v0.7.0 (source only)

- Ran independent Python SQLite smoke test from `tools/check_history_schema.py`; passed. This is not a test of the C# provider or the new C# advisor.
- Parsed XML/XAML/project files, JSON and YAML; checked project paths, GUI command names/initializers and navigation indices, CLI switch integration. See `STATIC-CHECKS-v0.7.txt`.
- Compared native J2534 source, license, project package references and SQLite schema byte-for-byte against v0.6.0. All unchanged.
- Added regression cases in `tests/OBDetektiv.Checks/Program.cs` for rule ordering, missing signals, gearbox, latch states, simulation labels, snapshot, context, historical review and DTC errors. Added fixture to existing CI. **Not run**: no dotnet executable installed in this environment. No claim of compilation, UI correctness, CI success or real vehicle diagnosis.
- Advisor is deterministic, offline, consumes one source per invocation, never calls native hardware. Existing experimental native commands still require the previously documented validation and operator consent. Actual Q5 OEM routing, exact GRA signal definitions, hardware build/bench test remain release blockers.
- Manual CSV values and operating context cannot be authenticated; a sample CSV is not vehicle evidence. Rules are prioritization heuristics, not probabilities. No independent license/provenance audit has been performed. No new dependencies.
