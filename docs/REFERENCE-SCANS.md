# Independent reference observations (v0.9.22)

CarPort documents GD101 as one of its tested J2534 adapters, with J2534 04.04 and manufacturer-specific CAN diagnostics. Source (accessed 2026-12-12): https://carport-obd.com/de/docs/supported-hardware . Its J2534 K-line support does not include KWP1281. This is a useful independent compatibility indication, not validation of OBDetektiv or the delivered adapter. CarPort is entirely optional; OBDetektiv does not launch, depend on, automate, or redistribute it.

## First vehicle session

1. Run `validate-offline.ps1` on Windows with .NET 10 installed; review failures before proceeding. No native driver operations are performed by this script. Restore requires internet or cached packages.
2. Install the original driver from the manufacturer. Follow `FIRST-HARDWARE-TEST.md` and the existing stationary consent checks. Do not have two diagnosis applications accessing the adapter at the same time.
3. If desired, independently observe reachable modules using CarPort's available read-only functions. Do not change settings, clear faults, actuate components, or purchase a license for OBDetektiv development. Close the other tool before using OBDetektiv.
4. Record your own observations only. Do not copy proprietary label files, diagnostics databases, raw proprietary catalogs, VIN, serial numbers, or personal identifiers. Note the actual observation time, software version, and a local pseudonym for the vehicle. Do not infer installation from reachability.
5. Prioritize logical VAG addresses 01 (engine), 03 (ABS), 16 (column), 19 (gateway). The ten-module catalog is not a full inventory and does not provide physical CAN routes. OBDetektiv currently has no verified live VAG inventory scan; candidate observations must be explicitly available and correctly scoped. Standard OBD is not sufficient to label other modules unresponsive.

## Format

`autodiag.reference-scan.v1` includes source (`manual-unverified` or `simulation`), tool (`carport`, `autodiag`, `other`), toolVersion, vehicleAlias, capturedAt (offset required) and a bounded list of modules. Per module: logical address; reachability (`responded`, `negative`, `no-response`, `not-tested`); independent installation observation (`reported-present`, `reported-absent`, `unknown`); optional observed part number, software version and protocol (`uds`, `kwp2000`, `unknown` or null). Identity fields are only accepted when a response was observed. Use null rather than a guessed identity. Keep a negative response distinct from silence. An omitted module counts as not tested. Input fields are textual and must be manually reviewed for private information before sharing. The template requires the operator to enter the actual time with its offset before the document can be used. `captureContext` is optional (up to 120 characters). Omit it or use null when the context is unknown. A program predating this optional field rejects files that contain it.

Two captures must have identical nominal vehicle alias and source class, different tool labels and distinct capture times. These fields do not independently authenticate the vehicle, tool, or acquisition. Compare operating conditions and scope manually. Exact textual equality is not verified identity. Different versions or formatting can account for disagreements. No route, hardware privilege, or confirmed fault can be derived from this data.

## CLI and desktop

```powershell
dotnet run --project src/OBDetektiv.Cli -- reference-template carport
dotnet run --project src/OBDetektiv.Cli -- reference-review examples/reference-baseline-demo.json
dotnet run --project src/OBDetektiv.Cli -- reference-compare examples/reference-baseline-demo.json examples/reference-candidate-demo.json
```

In the existing Steuergeräte page, expand `Unabhängiger Steuergerätevergleich (offline)`. Load two JSON files or paste normalized data, compare, and optionally save to a new private JSON file. The result is invalidated on input changes. The example is wholly synthetic. This version does not parse a vendor-specific scan export; no external proprietary report format was reverse engineered. There is no automatic conversion of standard OBD evidence into VAG module reachability.

## Archive by local vehicle profile

In **Fahrzeughistorie** select the exact profile using its displayed ID. In the import section choose `reference-scan`, enter the local JSON path and record the acquisition context if known. Confirm the original time and assignment before importing. A context already present in the file is retained. The displayed entry time is UTC while the private export retains the original offset, source, tool, version, alias and observations. A repeated import of the same prepared capture into the same profile returns the existing entry. A profile association is an operator statement. It establishes neither physical identity nor transport authorization.

Select the archived entry and use **Dokumentationsplan aus Referenzscan** to prioritize the logical modules for the symptom. Two explicitly selected captures can be compared through **Sitzungen vergleichen**. Archive comparison requires the same stable profile ID, the same source, an identified same tool, identical recorded context and strictly increasing capture times. The source aliases may differ. `other` remains usable for a single-capture plan, since that label alone does not identify a tool across observations. An unknown context also permits a single-capture plan. Simulation stays marked as such and cannot be compared to manual observations. A time range or an omitted observation does not establish a change or an ECU replacement. The support summary exposes counts only.

```powershell
# Use a private database and the IDs shown by the relevant history commands.
dotnet run --project src/OBDetektiv.Cli -- history import-reference VEHICLE_ID FILE 'DOCUMENTED CONTEXT' 'Reference observation' --db PATH
dotnet run --project src/OBDetektiv.Cli -- history module-history EARLIER_ENTRY LATER_ENTRY --db PATH
dotnet run --project src/OBDetektiv.Cli -- history reference-plan ENTRY cruise --db PATH
```

Use `-` in the import command when the context is unknown and the file does not specify it. The CLI comparison accepts two to 32 captures in the order provided, oldest first. Comparisons consider the selected captures. Include intervening captures if gaps in module evidence matter. The original file-only comparison remains available.

The first successful archive import upgrades the local SQLite structure from v1 to v2 in the same transaction as the insert. Existing vehicle IDs, entries and payloads are copied as stored. Backup verification and restore accept both versions. Older builds can open v1 backups but cannot open an upgraded v2 database. [Backup behavior](BACKUP-AND-PRIVACY.md)

For a manual dossier bound to the same local profile, **Historische Modulreferenz** can pin one archived manual capture in the case file. The cockpit and report display it as historical evidence and the case review highlights any change of the association. [Dossier workflow](DIAGNOSTIC-DOSSIER.md)
