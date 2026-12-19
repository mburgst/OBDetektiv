# Validation v0.9.6 — source checkpoint

Base: OBDetektiv-v0.9.5.zip. Source changes are independent implementations, no third-party diagnostic code copied, no new package references. MIT and every file in OBDetektiv.J2534 byte-identical to base.

Executed in this environment:
- Python SQLite schema and backup checks passed; these test engine behavior only, not the C# provider.
- Parsed 10 XML/XAML/project files, checked 11 project reference paths, 69 distinct command binding names, 22 measurement/navigation binding names and 7 click handler names against source text. Counted 16 tabs. These are textual checks, not Avalonia binding validation.
- JSON and YAML parsing passed. Independent Python index-window arithmetic model passed 72,000 cases across frame counts 1–3600, four zooms and five pan positions. This is not a C# execution.
- Source archive integrity checked; all original paths preserved.

Not executed: `dotnet --info` reports command not found; no .NET SDK, no successful NuGet DNS resolution. C# build, regression tests (including 21 added assertions/rejections), Avalonia layout/rendering and runtime bindings, performance profiling, CLI integration, packaging and actual hardware all pending. No new ECU requests. No formal independent provenance or licensing audit.

Known limits: offline only; not a new OEM acquisition path. Four tracks, 3600 frames, 100 markers; reference is a constant entered by operator. Marker restore not implemented. Sliders select rounded frame indices; exact indices via CLI. Same-frame time is not proof of simultaneity. No benchmark claims. Existing telemetry comparison no longer materializes pair/difference arrays.
