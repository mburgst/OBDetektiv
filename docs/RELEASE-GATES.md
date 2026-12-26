# Release gates (not passed yet)

[0.9.27-preview.7](WINDOWS-PREVIEW-7-REVIEW.md) is an unpublished, unsigned Windows candidate. The [preview workflow](WINDOWS-PREVIEW.md#mit-github-actions-bauen) tests packages on pull requests and manual runs. [Preview 6](WINDOWS-PREVIEW-6-REVIEW.md) is the last manually reviewed package.

- [ ] Build/test on supported operating systems; manually verify GUI startup and workflows, including backup and restore, cancellation, simulation labels.
- [ ] Validate installed GD101 DLL and adapter ABI, real standard OBD evidence, documented OEM route and exact GRA signals. Explicitly document supported vs unsupported scope.
- [ ] Review independent implementation provenance of entire history. No third-party diagnostic code, assets, definitions or DLLs in repository.
- [ ] Generate full distribution SBOM (including native runtime components) and review all licenses/notice requirements; inventory alone is insufficient. Verify direct/transitive vulnerabilities and any native dependency advisories. Do not assume MIT covers dependencies.
- [ ] Review data handling and exported files; no VIN/raw diagnostic data, local databases, personal logs or proprietary files in public archive. Verify no hidden local build metadata leaks.
- [x] Tested 0.9.27-preview.1 on clean Windows Sandbox with the packaged runtime and both worker architectures. Verified archive digest and offline example without vendor drivers.
- [x] Verified SQLite 3.55.0 on both architectures and libpng 1.6.59 in SkiaSharp 4.159.0 in [0.9.27-preview.2](CODEX-STATUS.md). Repeated clean Windows Sandbox checks for this exact ZIP. Recheck if the candidate changes.
- [x] [Preview 3](WINDOWS-PREVIEW-3-REVIEW.md) supersedes Preview 2 for local testing. Rechecked 28 package archives, 606 external files, supplementary notices, both CLI privacy fixtures and the offline Windows Sandbox workflow.
- [x] [Preview 4 native review](WINDOWS-NATIVE-REVIEW.md) covers 50 native paths, three SDK host templates, 12 source samples, supplementary notices and six Windows file-level license exceptions. Preview 3 lacks these supplementary records.
- [x] [Runtime review for Preview 4](WINDOWS-RUNTIME-REVIEW.md) matched 560 files to official Windows distributions and checked the RapidJSON and zlib-ng revisions. Both helper architectures and the UI passed a separate framework-dependent smoke test.
- [x] Prefer the framework-dependent distribution. Check all three runtime configurations, x64-only operation, missing or misdirected runtimes and the x86 worker using isolated runtime directories.
- [x] Rechecked the [Preview 7 archive](WINDOWS-PREVIEW-7-REVIEW.md), both installed x64 and x86 runtimes, offline worker output and CLI privacy cases.
- [x] [Preview 7 in two clean Windows Sandbox guests](WINDOWS-PREVIEW-7-REVIEW.md) passed five runtime configurations, SET simulation, backup and restore, and a normal desktop exit. A separate local SBOM covers all 115 files. Embedded native linkage remains under review.
- [ ] Verify the manual first-run experience on a clean Windows installation. Complete independent review of the distributed components and notices.
- [ ] Keep Preview 4 on hold. For bundled runtimes, review the [version-specific terms](preview/upstream/DotNet-Windows-10.0.16.txt), recipient agreements, visible own copyright, indemnity and OS crash reporting. Include applicable terms and updated evidence in any replacement package. For a framework-dependent build, review prerequisites, file inventory, licenses and acceptance tests separately. The exact MsQuic source revision in Preview 4 remains unresolved.
- [ ] Resolve remaining native linkage, subcomponent licenses and provenance gaps, including the bundle without a pinned source revision. Independently review data flows beyond the CLI fixtures and review all outgoing Git history before any publication.
- [ ] Separate owner approval for each release, public tag and publication of binaries. The source repository is public. No paid OBDetektiv features, accounts, ads or cloud dependency.
