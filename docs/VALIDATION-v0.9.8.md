# Validation v0.9.8 (source-only milestone)

## Executed in this environment

- `python tools/verify_source.py`: PASS, 10 XML/XAML/project/solution files parsed, 11 project references resolved, 18 tab pages matched to PageCount, 80 distinct command properties and 13 Click handler names found, 8 JSON fixtures parsed. This is structural verification, not compiled binding verification.
- `python tools/check_history_schema.py`: PASS, independent SQLite schema, persistence, chronology, constraints and deletion tests.
- `python tools/check_backup_sqlite.py`: PASS, independent Python SQLite backup including committed WAL data, standalone restore and integrity. Does not test C# provider or UI.
- All repository JSON and YAML files parsed successfully (syntax only).
- Compared source against supplied v0.9.7 ZIP: no previous files removed; LICENSE and all eight files in `src/OBDetektiv.J2534` unchanged byte-for-byte. No new NuGet dependency or additional native request.
- New C# checks included for source separation, missing phases, revision invalidation, note vs recommendation, raw digital capture consistency, case roundtrip, diff, and statistics equivalence. **Not executed.**

## Blockers / limitations

- `dotnet` command is unavailable in this container; NuGet hostname resolution also failed. No actual C# compilation, offline C# checks, Windows PowerShell execution, package build, benchmark measurements or Avalonia UI run. No assertion that this is a running application. Local build/GUI smoke checklist: DEVELOPMENT-CHECKS.md.
- GD101 and vehicle not connected. Native code unchanged and still experimental. No verified OEM scan, gateway route, live GRA measurement, continuous polling or verified freeze-frame capture. Hardware gate remains P0.
- Case input is explicitly associated by the operator. Hash binds note to an input/rule revision, not authenticity. A case or report is private, not encrypted or anonymized. Latest raw digital capture per test only; a full history requires separately saved revisions. Notes for same step/revision replace earlier note; no immutable audit trail. No automatic save. Detailed GUI pages still German. New revision comparison is not a full raw-data diff.
- No complete SBOM, independent clean-room/provenance or dependency-license audit. CI configured but not executed, no GitHub repository or release created. Upstream MIT and free policy unchanged. No real performance gain measured yet.
