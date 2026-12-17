# Release gates (not passed yet)

[Windows 0.9.27-preview.1 evidence](WINDOWS-PREVIEW-REVIEW.md) covers a specific ZIP. Repeat the checks whenever the package changes.

- [ ] Build/test on supported operating systems; manually verify GUI startup and workflows, including backup and restore, cancellation, simulation labels.
- [ ] Validate installed GD101 DLL and adapter ABI, real standard OBD evidence, documented OEM route and exact GRA signals. Explicitly document supported vs unsupported scope.
- [ ] Review independent implementation provenance of entire history. No third-party diagnostic code, assets, definitions or DLLs in repository.
- [ ] Generate full distribution SBOM (including native runtime components) and review all licenses/notice requirements; inventory alone is insufficient. Verify direct/transitive vulnerabilities and any native dependency advisories. Do not assume MIT covers dependencies.
- [ ] Review data handling and exported files; no VIN/raw diagnostic data, local databases, personal logs or proprietary files in public archive. Verify no hidden local build metadata leaks.
- [x] Tested 0.9.27-preview.1 on clean Windows Sandbox with the packaged runtime and both worker architectures. Verified archive digest and offline example without vendor drivers.
- [x] Verified SQLite 3.55.0 on both architectures and libpng 1.6.59 in SkiaSharp 4.159.0 in [0.9.27-preview.2](CODEX-STATUS.md). Repeated clean Windows Sandbox checks for this exact ZIP. Recheck if the candidate changes.
- [x] [Preview 3](WINDOWS-PREVIEW-3-REVIEW.md) supersedes Preview 2 for local testing. Rechecked 28 package archives, 606 external files, supplementary notices, both CLI privacy fixtures and the offline Windows Sandbox workflow.
- [x] [Preview 4 native review](WINDOWS-NATIVE-REVIEW.md) covers 50 native paths, three SDK host templates, 12 source samples, supplementary notices and six Windows file-level license exceptions. Preview 3 lacks these supplementary records.
- [ ] Before distributing the Windows runtime, resolve the [Microsoft .NET Library License](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm) obligations for coreclr and the native symbol readers, including the terms for recipients. File-level notices alone do not establish compliance. Check OS crash-reporting implications.
- [ ] Resolve remaining native linkage, subcomponent licenses and provenance gaps, including the bundle without a pinned source revision. Independently review data flows beyond the CLI fixtures and review all outgoing Git history before any publication.
- [ ] Owner approval before public publication, release tags or GitHub repository creation. No paid AutoDiag features, accounts, ads or cloud dependency.
