# Virtueller Adapter und Hardware-Erstinbetriebnahme (0.9.19)

## Architektur

`StandardObd` owns the native DLL, mutex, channel, filter and the existing fixed requests. It adapts native write/read return values into internal `DriverWrite`/`DriverRead` records. `EngineExchange` implements one shared receive loop for the native code and the virtual adapter. A clock and pause function are injected; the native clock uses `Stopwatch`, the laboratory advances virtual time deterministically. This is a narrow internal boundary, not a general J2534 transport API. Existing J2534 marshalling and filter setup are not simulated.

The loop performs exactly one write attempt. It rejects unsuccessful or ambiguous writes, unexpected read status, counts greater than one, and nonzero count with nonzero status. Empty reads are throttled to avoid spinning. The original 800 ms / 4 s local budgets and eight pending responses are retained; responses arriving at or after the budget are no longer accepted. These are conservative local limits, not ECU timing specifications. No new requests, no retries, no scan or session change. A native call can still block; the existing isolated worker watchdog remains necessary. The stricter read-status handling is experimental and may reject a vendor-specific valid return pattern; verify with GD101 before changing it.

## Offline laboratory

```powershell
dotnet run --project src/OBDetektiv.Cli -- adapter-lab list
dotnet run --project src/OBDetektiv.Cli -- adapter-lab run foreign-positive
dotnet run --project src/OBDetektiv.Cli -- adapter-lab suite
```

The 16 synthetic cases exercise the same receive-loop code for fixed PID 00 only. The GUI Hardware tab provides individual cases and a suite summary. The JSON CLI returns nonzero on expectation mismatch. Tests cover positive, pending-positive, unrelated responder/PID, status indication, negative, truncated, silence, late reply, write error/count, read error/count, timeout with data, invalid extra-data index, pending limit, and trace cap. A simulation performs no native calls; the outer provenance is `simulation`, nested interpreted route evidence is `offline-unverified`, and it cannot satisfy `RouteCheck.IsPositive`. Error cases can contain partial timelines without the live route format's required terminal event. Virtual times do not represent real CAN timings. There is no simulated DLL or complete vehicle transport yet.

## Local preparation

1. Run `dotnet build OBDetektiv.slnx -c Release` and `dotnet run --project tests/OBDetektiv.Checks -c Release`. Run `adapter-lab suite`; correct failures before hardware use. Verify GUI and its offline lab.
2. Install only the official GD101 driver, check vendor documentation, and run `prepare-hardware.ps1 -Architecture x86` (or x64/arm64 matching the installed DLL). This runs the build, Checks, worker status and offline adapter suite without opening the adapter or an ECU. The script outputs private logs.
3. In the GUI Hardware tab, select the registered driver and worker root. Inspect DLL and its architecture; the current trusted worker must respond with the same project version, expected process architecture, 4152-byte native message layout and read-only development mode. This is a compatibility check, not an authenticity or ABI guarantee; the chosen executable must be trusted by the user. No automatic driver selection or installation.
4. Only after explicit permission, stationary vehicle, and documented safe power/connection, use the existing adapter probe. Verify firmware, API and voltage. Then explicitly approve the existing single PID-00 route operation, then a snapshot, then standard DTCs as appropriate. Stop on any error or unstable supply; manually inspect connection before trying again. Do not rely on the checklist after unplug/replug or a change outside the software. No driving tests.
5. The hardware checklist only reports the currently remembered successful stages. It does not confirm a physical connection, verify a build, establish a VAG module route, or identify the actual ECU. No permission is inferred from simulated data, imports or checklist state.

## Still open

- Actual .NET and Avalonia builds and tests, native GD101 ABI, real routes and OEM definitions.
- Full native lifecycle simulator (open/close/connect/filter), interrupted worker trace persistence, KWP/TP2.0 live path, and verified GRA data acquisition.
- The code was independently developed using the existing project's documented interfaces, not copied from another diagnostic application. Independent license/provenance audit remains pending.
