# GD101 / Q5 — first hardware test

Start with the [GD101 stationary rehearsal](GD101-STANDTEST.md). The GUI and CLI use the same five offline scenarios. All subsequent hardware operations remain separate.

For the separate serial path, see [ELM327 · GD101](ELM327.md). The ELM327 path stops after adapter identification and input voltage. It never authorizes or initiates a vehicle query. The procedure below concerns J2534.

Status: Windows offline build, worker and interface tests completed. The GD101 and the Q5 still require separately authorized tests. The vehicle remains parked, secured, engine off, ignition on for ECU reads. Do not interact with diagnostics while driving. Disconnect other diagnostic tools. Stop when a test fails.

## A. Offline preparation

1. Use the driver package from the [manufacturer download page](https://godiag.com/pages/download/godiag). Review publisher and file origin before installing. The local portable Windows archive already includes the x64 desktop and x86/x64 workers. The .NET 10 SDK is only required when building from the source checkout.
2. Before installation, a loose DLL can be checked in **Hardware → Treiberdatei offline prüfen**. The report lists PE architecture, SHA-256 and the exact names used by the adapter probe. A forwarded name is reported with its target unresolved. The command-line equivalent is `driver-file-check FILE` from either packaged worker. The file report has no Windows registration. OBDetektiv reads the DLL as data. [Microsoft PE export format](https://learn.microsoft.com/en-us/windows/win32/debug/pe-format#the-edata-section-image-only)
3. After the manufacturer driver is installed, search for drivers on the **Hardware** tab and select the intended J2534 04.04 entry. Use **DLL statisch prüfen (ohne Hardwarezugriff)** and review the registered API, PE architecture, worker architecture, hash and probe export result. On a source checkout, `./prepare-hardware.ps1 -Architecture x86 -SkipRegistryDiscovery` builds an x86 worker and rehearses offline with synthetic data. Select x64 or arm64 instead if the eventual driver requires it. Omit the skip switch only to inspect installed registrations. The script writes private logs under `%LOCALAPPDATA%/OBDetektiv/preflight/`.
4. Record the exact registry ID, architecture, API, registered DLL path and SHA-256 privately before discussing the first probe. A matching hash identifies the selected bytes. Use `driver-file-check FILE --sha256 HASH` to compare a loose copy offline. Obtain separate evidence for publisher trust, ABI and adapter behavior. The names required by the existing probe are `PassThruOpen`, `PassThruClose` and `PassThruReadVersion`. If `PassThruIoctl` is absent, a version-only response leaves supply voltage unavailable and keeps ECU checks pending. An invalid target blocks the probe.

For GODIAG V2.3 select **Registry32:04.04:GODIAG - J2534** in the installed driver list. The expected report includes **GD101 V2.3 erkannt**. A loose file has no registered binding and cannot prepare the probe. Stop here until the separate adapter test is approved.

Use **Hardware → Adapterprobe simulieren** to rehearse before the first approved connection. For the command line, use `probe-lab list`, `probe-lab run SCENARIO` or `probe-lab suite`. The rehearsal uses the same Open, Version, optional Voltage and Close sequence as the real probe, with synthetic bindings. It covers a missing voltage function, an API mismatch, voltages outside the accepted range, and failures during opening, reading and closing. The results remain in the simulator. The rehearsal is also part of `prepare-hardware.ps1 -SkipRegistryDiscovery`.

The [development status](CODEX-STATUS.md) records the completed end-to-end offline rehearsal from an original test DLL through the packaged workers to the saved response and journal review. The underlying run files are kept locally outside Git.

## B. Individual supervised tests (each explicitly authorized)

In GUI use the Hardware page. CLI equivalents, with the architecture from A:

```powershell
$worker = '.\artifacts\probe-x86\OBDetektiv.Cli.exe'
& $worker drivers
$id = 'REPLACE WITH EXACT REGISTRY ID'
$inspection = & $worker driver-check $id | ConvertFrom-Json
$inspection
```

The desktop enables the separate consent checkbox after **DLL statisch prüfen (ohne Hardwarezugriff)** succeeds for the selected registration and worker. A different driver or worker path clears the preparation and confirmation. After the operator explicitly authorizes this individual adapter probe, check the box and choose **Firmware und Versorgungsspannung lesen**. For the CLI, after reviewing the inspection and obtaining approval for the individual run, the bound form is:

```powershell
& $worker probe $id --confirm --sha256 $inspection.sha256 --dll-path $inspection.registeredLibraryPath
```

The worker checks the path and SHA-256 before loading the DLL. If either changed, repeat the static inspection and request fresh approval. The check concerns the selected DLL. Publisher verification and dependent libraries require separate review. The approved probe reads adapter firmware, API and OBD supply voltage without opening a CAN channel. In JSON, `assessment.state` distinguishes unavailable voltage, out-of-range voltage, an API mismatch and values within the development limits. Exit 0 means the worker returned its result. API 04.04 and a single value in the conservative development range 11.8–15.5 V meet the software's preliminary gate. Continue only after a separate review and explicit permission for the next operation.

For optional single-use logging, select **Nächste J2534-Probe lokal protokollieren** after the static check. After a failure, retain the original error and use **Letztes J2534-Probenjournal offline auswerten**. See [the GD101 guide](GD101-STANDTEST.md) for missing returns, timeouts and cleanup.

For later offline review, use **Adapterantwort privat speichern** on the response obtained in that session. For a CLI probe, retain stdout and exit status from the original invocation. If the optional stage journal was enabled for that run, keep its original filename. **Hardware → Adapterbefund offline auswerten** accepts the saved JSON, the JSONL journal, or both. The corresponding worker commands are `probe-review RESULT [JOURNAL]` and `probe-review --journal JOURNAL`. When the response carries a journal ID, the report checks it against the original filename. Older responses and renamed journals can still be read separately. A reported return from the voltage phase cannot supply a missing voltage. A timeout during Close differs from a recorded Close error. This review reads local files and offers no hardware action.

After a successful probe, verified driver ABI and explicit approval for a separate stationary ECU request, the bound form is `& $worker obd-route $id --confirm-stationary --sha256 $inspection.sha256 --dll-path $inspection.registeredLibraryPath`. This transmits one existing standard Mode 01 PID 00 request on the fixed candidate engine route (11-bit CAN ISO15765, 500 kbit/s, 7E0/7E8). A positive six-byte bitmap identifies this route only. Timeout, negative response, malformed reply, or driver error stops the workflow. No automatic alternative protocol or address scan. Pending without final reply becomes no-final-response. The GUI requires positive route evidence before a snapshot.

The same two flags are now mandatory for all CLI vehicle reads. Use them after the individual confirmations, before any optional snapshot output path. Use the original inspected path and hash from the successful probe. The CLI relies on the operator to establish that sequence. A matching hash alone cannot prove a successful probe or a verified route. Older commands without these flags are rejected. Desktop requires workers reporting `pinnedEcu: true` and passes the original binding through the session. A change to the driver or worker invalidates preparation. For this reviewed GD101 image a subsequent standard OBD read requires the four probe targets and six CAN targets to match the December 17 observation. The worker checks all ten targets again after loading and before opening the adapter. None of these checks verify the driver ABI.

After review, explicitly authorize the existing `obd-snapshot` command separately, then `obd-faults` only after a successful complete snapshot. Positive empty standard DTC response is not a full vehicle scan. `engine-uds` remains an additional experimental CLI-only path, not part of this initial gate. Do not invoke it until the standard route and driver behavior have been reviewed.

## C. Evidence for actual GRA diagnosis

Record engine code, gearbox (manual/automatic), exact ECU identity and software version, source of module routing, exact signal definitions including polarity, and original raw evidence. The logical addresses 01/03/16/19 are candidates, not CAN arbitration IDs. No KWP2000/TP2.0 or VAG gateway path is currently implemented. Do not send guessed OEM queries. If you have legitimate access to another diagnostic tool, manually recorded values may be imported into the existing signal matrix, clearly labelled manual-unverified. The current tool alone cannot yet perform a real GRA signal capture.

## D. Failure interpretation

- Missing driver: verify installation, registry view, API and absolute DLL path.
- Architecture mismatch: publish correct worker, not a random replacement DLL.
- OBDetektiv reports `virtual-executable-target` for an executable virtual range without corresponding file bytes. Preparation remains blocked unless the exact reviewed registration and image in section E match. The static export states remain visible in both cases.
- Native worker timeout: no automatic retry; ensure worker exited, inspect connection, then manually reconnect if appropriate.
- Unsupported/unstable voltage: no ECU queries; check vehicle supply.
- No route reply: protocol, filter, ignition and adapter behavior are open hypotheses; not proof of a defective ECU or cruise switch.
- Positive route but later incomplete snapshot: stop, preserve evidence and inspect; no OEM request escalation.

Share only reviewed, relevant logs. Do not publish VIN, file paths, identifying details, or raw dumps indiscriminately.

## E. Resolve virtual export targets without an adapter

The static report can identify an export's declared address and the file bytes available there. For `virtual-executable-target`, code could be placed at the address while Windows initializes the DLL. In a Windows x86 test with two original synthetic DLLs, the loader resolved the same four export names both when the targets were left zero-filled and when initialization made them callable. The static report gave both fixtures the same result. See the [loader experiment](CODEX-STATUS.md#13-dezember-2026--windows-loader-und-gd101-vorprüfung-getrennt-bewertet).

Use an isolated, disposable Windows guest with a matching x86 test process. Keep the GD101 physically disconnected. Disable USB and serial passthrough, device and host-share redirection and guest networking. Provide the exact SHA-256-identified DLL and the documented dependencies locally. Normal Windows loading executes DLL and dependency initialization, so run this check in the guest under a bounded supervisor. Record the Windows version, process architecture, dependency setup, load result and any Windows error code.

On Windows Sandbox, the prepared configuration uses Protected Client mode and disables networking, clipboard, printer, audio and video redirection and vGPU. The single exception to host folder redirection is a read-only mapping of a dedicated input directory containing the pinned DLL, the two Microsoft x86 runtime dependencies and the review scripts. It maps no output or user directories. The report stays inside the guest. Starting this configuration requires the Windows Sandbox feature. [Windows Sandbox configuration](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file).

Resolve the exact names `PassThruOpen`, `PassThruClose`, `PassThruReadVersion` and `PassThruIoctl` with `GetProcAddress`. For each direct export, compare its returned address to the loaded image base plus the declared RVA and use `VirtualQuery` to check for committed executable memory in that image. Both synthetic fixtures passed these address and page checks. For a readable target, a short zero-fill check within the same region can distinguish the two cases. Record only whether the sampled bytes are all zero, contain nonzero data or are unreadable. Nonzero bytes alone establish neither valid code nor the expected ABI. Record missing names, addresses outside the image and cleanup errors explicitly. Unload the image without calling any J2534 function.

A positive load and resolution result establishes that Windows initialized the DLL and resolved the names under the tested conditions. ABI and calls to the GD101 remain unverified. A failure in the guest establishes only the result for that guest and dependency set. Keep a loader finding separate from live eligibility. The real adapter probe retains its separate approval, worker supervision and driver binding.

The 2026-12-14 sandbox result applies only to SHA-256 `962412642248AF65BF8AE8182C6D9A1C26D7173474FB114807D5C8D2D703E2CF` at `%ProgramFiles(x86)%\GODIAG\GODIAG J2534 Driver\GODIAG_PT32.dll` with the registration above and four matching virtual export states. Only the x86 worker can produce this preparation result. For this image an approved probe requires both `--sha256` and `--dll-path` from the registration check. The desktop supplies both automatically. Before opening the adapter the worker checks all four names, the exact addresses relative to the image, memory ownership and permissions, and a six-byte sample for nonzero data. Any deviation stops the probe. This exception is limited to the adapter probe and grants no vehicle access.
