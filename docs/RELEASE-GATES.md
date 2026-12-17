# Release gates (not passed yet)

[Windows 0.9.27-preview.1 evidence](WINDOWS-PREVIEW-REVIEW.md) covers a specific ZIP. Repeat the checks whenever the package changes.

- [ ] Build/test on supported operating systems; manually verify GUI startup and workflows, including backup and restore, cancellation, simulation labels.
- [ ] Validate installed GD101 DLL and adapter ABI, real standard OBD evidence, documented OEM route and exact GRA signals. Explicitly document supported vs unsupported scope.
- [ ] Review independent implementation provenance of entire history. No third-party diagnostic code, assets, definitions or DLLs in repository.
- [ ] Generate full distribution SBOM (including native runtime components) and review all licenses/notice requirements; inventory alone is insufficient. Verify direct/transitive vulnerabilities and any native dependency advisories. Do not assume MIT covers dependencies.
- [ ] Review data handling and exported files; no VIN/raw diagnostic data, local databases, personal logs or proprietary files in public archive. Verify no hidden local build metadata leaks.
- [x] Tested 0.9.27-preview.1 on clean Windows Sandbox with the packaged runtime and both worker architectures. Verified archive digest and offline example without vendor drivers.
- [x] Verified SQLite 3.55.0 on both architectures and libpng 1.6.59 in SkiaSharp 4.159.0 in [0.9.27-preview.2](CODEX-STATUS.md). Repeated clean Windows Sandbox checks for this exact ZIP. Recheck if the candidate changes.
- [ ] Owner approval before public publication, release tags or GitHub repository creation. No paid AutoDiag features, accounts, ads or cloud dependency.
