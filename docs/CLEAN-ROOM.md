# Independent implementation policy

OBDetektiv itself is MIT-licensed. The upstream project is free of charge, with no paid feature unlocks, subscriptions, required accounts, telemetry, or cloud dependency. Optional external hardware, operating systems, connectivity or optional AI tools may cost money; none is a paid OBDetektiv feature. MIT allows downstream parties to charge for redistribution or modified copies; this policy does not alter the MIT grant.

## Clean-room working rules

- Use public protocol specifications, public interface documentation and independently collected, authorized observations as requirements. Cite the source and document uncertain assumptions. Implement original code from these requirements.
- Competitor tools (VCDS, OBDeleven, Carly) are functional inspiration only. Do not copy their code, UI assets, translations, proprietary databases, labels, ODX/ASAM files or decompile binaries.
- Do not use implementation source of other diagnostic projects as a coding template. Dependency use via package references is separate from copying implementation source; assess each dependency license and include required notices before redistribution.
- For vehicle-specific mappings, record ECU identity, protocol, data origin, version, provenance and validation. Unknown routes and DIDs remain unknown. Synthetic fixtures are not measurements. Do not publish personally identifying records or manufacturer-owned data.
- Every contribution must document provenance and include offline checks. Contributions with uncertain ownership or copied content are rejected. No public release until dependency/license and provenance review is complete.

This records the project owner's policy, not an independently audited formal clean-room process. Earlier project revisions referenced public API headers for interface facts; those references are not proof that the full historical code has undergone an independent provenance audit. The v0.4 implementation is newly written; full historical provenance and dependency audit remain release gates. No third-party diagnostic implementation is intentionally copied into this release.
