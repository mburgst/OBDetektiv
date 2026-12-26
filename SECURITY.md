# Safety and security

This experimental tool is not a certified workshop diagnostic device. Do not use it to control a moving vehicle. Only explicitly approved, read-only diagnostics on a stationary vehicle are supported. The one exception is the passive ELM327 live recording: it is started while parked and may continue during a drive without any input. Unverified OEM operations are intentionally absent. Do not rely on an automatic diagnosis to replace qualified inspection. If native communication fails, stop and inspect the adapter; never retry automatically. Reports may contain sensitive vehicle information. Keep them local; inspect and redact all exported data before sharing.

## Report a security problem

Use [GitHub private vulnerability reporting](https://github.com/mburgst/OBDetektiv/security/advisories/new). Include the affected commit or build, operating system, impact and a synthetic offline reproduction. Do not attach real vehicle logs, credentials, VINs, proprietary files or private databases. Never perform a vehicle test to confirm a report. If the private form is unavailable, open an issue asking only for private contact details.

## Supported versions

Security fixes target the current main branch. There is no supported stable release yet. Archived snapshots and preview builds have no separate maintenance branch. Maintainers review reports before disclosing details. No fixed response time is guaranteed.
