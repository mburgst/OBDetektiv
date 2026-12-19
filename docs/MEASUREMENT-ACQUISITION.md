# Measurement acquisition plan (0.9.24)

## Purpose

The next acquisition should follow the symptom and evidence, not a generic sweep of every available measurement. The `acquisition-plan CASE` command and the expandable panel in the existing dossier present a derived, read-only view of the current validated case. The view and its revision are regenerated on every committed dossier change. The same information is included in private dossier HTML reports.

For cruise control the plan uses the existing normalized phase model: seven lever actions at logical modules 16 and 01, three pedal observations at module 01, and a separate unresolved GRA enable/inhibit definition. Each three-phase observation is counted individually. Known but unexpected/unchanged observations are marked for verification. A partly observed signal is not a negative result. Unknown transmission context requires clarification; automatic transmission does not require the clutch test. No actual OEM mapping or transport address is supplied. The currently recommended undocumented case step's linked evidence is considered first; the plan is an advisory acquisition view, not a replacement for the investigation journal.

For coolant and battery cases the plan lists the same standard metric IDs as the local adaptive engine, in symptom-specific order. It counts known samples and explicitly reported unsupported samples, retains the actual first/last frame timestamps and each metric's last known frame timestamp. All-unsupported is separate from all-missing or partially observed. Mixed failure kinds are not collapsed into unsupported. Single snapshots or coincident timestamps require a duration/context clarification. Frame timestamps are not proof of simultaneous ECU acquisition; imported data are not authenticated. Manual signal phases do not have an absolute capture timestamp in schema v1 and are displayed as unknown, never set to the current time.

## ECU-specific offline profiles

`definition-profiles FILE` groups the local definition catalog by the exact tuple module, part number, software version, protocol. `definition-profiles FILE MODULE PART VERSION PROTOCOL` returns only an exact match; an empty profile list is not proof that the ECU cannot support a signal. Profiles retain the simulation or unverified designation. The existing UDS/OEM offline panel can list all profiles using the same core method. There is no automatic association with a vehicle or reference scan. Profiles are not live routing or command definitions.

The `autodiag.definitions.v1` file loader now checks size (256000 bytes), strict UTF-8, exact fields (including explicit `bit: null` for a non-bit field and explicit `signed`), unknown/duplicate fields and schema. Older partial definition files need to be completed manually. Existing bundled examples already follow the strict format. Do not copy proprietary label files. No schema change to dossiers or hardware workers.

```powershell
dotnet run --project src/OBDetektiv.Cli -- acquisition-plan examples/dossier-demo.json
dotnet run --project src/OBDetektiv.Cli -- definition-profiles examples/definitions-demo.json DEMO DEMO-A 0001 synthetic
```

All operations are offline, no new packages, no additional ECU calls. The data source is not authenticated, and the feature is not a verified Audi measurement acquisition workflow. Local build, C# checks, Windows UI validation and real GD101 evidence remain required.
