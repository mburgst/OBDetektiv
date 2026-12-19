# Validation v0.9.5 — source checkpoint

Baseline: OBDetektiv-v0.9.4.zip. New UI preference store, partial shell localization, dashboard shortcuts, filterable fault view. No native ECU requests changed. No package changes. MIT license retained byte-for-byte.

Executed in this environment:
- XML parsing of 10 project/solution/XAML/props documents; checked 11 project reference paths.
- Static textual checks of 65 unique GUI command bindings, 15 tab headers and 5 click handlers. These are not Avalonia binding compilation or visual tests.
- JSON and YAML parsing of repository fixtures/workflow.
- Python SQLite schema and backup checks passed (SQLite behavior, not C# integration).
- Compared J2534 source files and LICENSE byte-for-byte against baseline.

Added 17 C# assertions/checks for preference defaults, round-trip, invalid size, unknown fields, missing fields, size limit, corrupt input fallback, preservation, explicit reset, cleanup and fault filters. NOT executed: no .NET SDK/compiler available. NuGet DNS unavailable on recheck. Actual Windows/Avalonia startup, DPI/navigation, preference integration, worker and GD101 communication tests remain open. No benchmark performed. The fault view and preference features are source changes only. Actual Q5 OEM GRA acquisition still missing. No independent license/provenance audit and no public repository/release.
