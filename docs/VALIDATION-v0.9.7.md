# Validation v0.9.7 — source checkpoint

Base: OBDetektiv-v0.9.6.zip. The existing project is preserved; MIT and all native J2534 source files are byte-identical. No additional NuGet dependencies or ECU requests.

Executed in this environment:
- Python SQLite schema and backup checks passed; these test engine behavior only, not the C# provider.
- Parsed 10 XML/XAML/project files and checked 11 project-reference paths. Checked 73 distinct command binding names and 9 click-handler names against source text; 17 tabs counted. These are textual checks, not Avalonia binding validation.
- JSON and YAML parsing passed. Independently decoded the synthetic fault-case payloads with Python: newly reported P0562, not reported later P2181, reported in both P0571; freeze trigger P0571; 67 °C, 2000 rpm and 12.5 V. This is not a C# execution.
- All base paths preserved. Source archive integrity checked during packaging.

Not executed: no .NET SDK found in PATH or filesystem search; C# build, regression suite (23 additional assertions/rejections), Avalonia rendering, CLI runtime, HTML rendering, performance profiling and GD101 communication remain pending. No formal independent provenance or licensing audit.

Limits: one manually associated vehicle and nominal responder per case; two Mode-03 snapshots; up to 128 Mode-02 samples. Only four codes have topic-specific hints. Unknown codes are not described. Manual source and timestamps are unverified. No automatic live data acquisition or automatic association with telemetry. HTML is private and unencrypted. GUI file dialogs and report layout require actual runtime testing. No new ECU requests.
