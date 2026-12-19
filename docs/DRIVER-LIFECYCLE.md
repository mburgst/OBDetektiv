# Driver lifecycle, cancellation and capture timing (0.9.20)

## Optional native Windows CAN fixture

Run `pwsh -NoProfile -ExecutionPolicy Bypass -File tests/NativeCanFixture/validate-native.ps1` from the repository root with .NET 10, LLVM clang and lld-link on Windows x64. No SDK from a diagnostic vendor is required. This separate developer test is outside the solution and the desktop package so LLVM stays optional. The ordinary offline validation includes the PE metadata tests. Run the native script separately after changes to the ABI, channel or fixture.

The script compiles an original C peer for x86 and x64 and builds a matching self-contained test host. It links the production session, ABI, envelope and lifecycle C# sources into the host. There is no test loader in the app. Each run uses a fresh directory under the ignored test bin directory. The host checks the fixture hash from the build, holds the file open, checks for an absent entry point, imports and TLS directory, then resolves the exact test symbols. No input arguments are accepted. Trust in the local compiler and build tree is required.

The peer checks the 4,152-byte layout, 32-bit handles with their high bit set, CAN flags, filter mask and pattern, null flow pointer, transfer counts, voltage order, scripted frames and reverse cleanup. Eight cases cover success, voltage drop, timeout, wrong ID, simultaneous read and cleanup errors, failed filter switch, short write and invalid read count. Time is virtual. A passing fixture demonstrates cross-language marshalling for this test ABI only. No mode loads the GODIAG library. The six [additional PE findings](Q5-DIAGNOSEWEGE.md) are informational and grant no permission.

## Gateway 19 supervised rehearsal (offline)

The desktop and CLI use the existing process supervisor. Each run requires a fresh status response within 10 seconds, including the architecture, version, native message size, ECU binding capability and matching gateway lab schema. The subsequent simulation has a 15-second process deadline. A new run ID binds the reply to this attempt. This checks consistency only. The worker must still come from a trusted local build.

The child accepts a fixed scenario and a run ID only. No driver path, imported route or arbitrary payload is accepted. Test functions model one TP channel, two supply checks and at most one KWP request (1A 9B). The parent verifies the bounded receipt against the expected calls, frames, supply readings and cleanup outcomes. It decodes the identity again only after a complete exchange. Cancellation discards the result. A simulated cleanup error retains the original read error and all three release errors. Process deadlines do not measure actual CAN timing or establish resource release on a GD101. Neither the status handshake nor the result grants hardware access.

The native standard-OBD path and virtual lifecycle lab share `DriverLifecycle`. Open is followed by supply-voltage check, Connect, filter and the existing exchange. Acquired channels and devices are released in reverse order, even after errors. A failed acquisition is not released. Cleanup failures are aggregated with the original exception. The original read-only query set and CAN route are unchanged. Probe uses the same resource helper. No actual GD101 validation.

## Offline checks

```powershell
dotnet run --project src/OBDetektiv.Cli -- lifecycle-lab suite
dotnet run --project src/OBDetektiv.Cli -- lifecycle-lab run exchange+disconnect+close
dotnet run --project src/OBDetektiv.Cli -- probe-lab suite
dotnet run --project tests/OBDetektiv.Checks
```

Eleven lifecycle scenarios include simultaneous exchange/disconnect/close failures. The tests also start a synthetic process (echo, excessive output, timeout and cancellation). These tests do not load a driver. The existing 16 adapter-exchange tests remain. `prepare-hardware.ps1` and CI include the lifecycle suite.

The adapter probe has its own offline rehearsal with 12 scenarios. The synthetic and native bindings share the phase sequence and use the same resource helper. A reported voltage error still returns version information, with unavailable voltage. An exception while reading leads to cleanup. A cleanup failure prevents returning a normal probe response, and an earlier failure remains available alongside it. The simulation tests returned statuses, phase order and error preservation. The DLL binding and actual adapter behavior still require the physical test.

## Worker supervision

The GUI launches the direct internal worker only after the existing explicit approval and compatibility checks. It no longer launches a second CLI supervisor for this path. The standalone public CLI retains its subprocess and handles Ctrl+C during the supervised call. Standard output is limited to 2 Mi characters and standard error to 64 Ki characters; streams are drained without storing excess and rejected if over limit. Cancellation/timeout attempts to terminate the process tree and waits up to five additional seconds for the direct child to exit. If termination cannot be confirmed the GUI locks further hardware operations for the session. A confirmed exit does NOT prove that driver/device resources were released. A cancelled operation invalidates prior approvals; manually inspect/reconnect the adapter before further use. No automatic retry. Closing the window during an active operation requests cancellation and defers closure until the operation ends; close again afterwards. This is a hard process abort, not a graceful interruption of a blocked vendor DLL. It is not a Windows Job Object guarantee for arbitrary descendants.

The desktop's first probe uses the selected registered path and SHA-256 from the static check. After a separate confirmation, the worker opens the registered DLL for reading, inspects those bytes, compares the expected path and digest, and keeps the read handle open during native loading. A changed path or hash stops before the DLL is loaded. On Windows the read handle denies concurrent writing to that open file. Path and hash checks concern the selected DLL. Publisher verification and dependent DLLs remain outside that check. The probe response retains the observed digest for private offline review.

## Optional local phase journal

Before launching the application or CLI, optionally set:

```powershell
$env:OBDETEKTIV_OPERATION_LOG = '1'
```

Logs are off by default. Per-run files are written under `%LOCALAPPDATA%/OBDetektiv/logs/workers/<random-id>.jsonl`. Each line contains schema, UTC timestamp, phase and state. No arguments, device identifiers, ECU payloads, VIN or DLL paths are written by this journal. The parent records process entry/outcome; the worker records entry/return/failure at open, voltage, version, connect, filter, exchange, disconnect and close as applicable. A completed phase means the wrapped operation returned, not that the vehicle is healthy; the probe's nonzero voltage status is reported separately. Writes are best effort and flushed; a crash, logging failure, sudden power loss or the 32 KiB per-file limit can leave incomplete entries. The last stage is an investigation clue, not proof of where the failure occurred. There is no total directory retention policy yet. Private logs are unencrypted. Review before sharing.

When logging is enabled, a completed adapter response includes the journal run ID. The offline probe review compares that field with the supplied JSONL filename. A matching name is a local association hint. The journal-only review still works after a timeout with no response. Matching, mismatched and unavailable IDs, recorded Close errors, unfinished phases, and completed processes without probe phases each get their own result. Imported assessments are recalculated from the saved API and voltage fields. The private raw response includes the registry driver ID. The offline summary omits that ID and the journal run ID.

The desktop also offers a single-use journal for the next prepared J2534 probe. It assigns a fresh ID before launch and sets logging only in the selected child environment. The option does not change the parent environment, enable logging for other operations or grant permission to start anything. The global environment switch, if set, still applies. The last requested path remains available after a failed exit or timeout. If preparation fails before launch there may be no file.

The offline `probe-review` projection adds `journal.timeline` for journals with probe phases. UTC differences include logging overhead. A failed stage, a missing return, worker timeout and cancellation are separate observations. A missing return has no elapsed value. Conflicting order or backwards timestamps suppress derived intervals. A journal cannot recover a J2534 status code or prove an adapter was released.

## Sampling preparation

The GUI offers target intervals 250/500/1000/2000 ms for the next **simulated** recording. The scheduler uses elapsed monotonic time and an initial UTC anchor. Delayed ticks skip missed slots rather than synthesizing samples or issuing catch-up bursts. The actual elapsed timestamp and skipped-slot count are visible. This is not a verified hard real-time rate, and it does not introduce continuous ECU polling. Existing 3,600-frame cap applies, so at 250 ms nominal duration is approximately 15 minutes. A sleep longer than 24 h stops the simulated acquisition. Replay uses its existing one-second UI refresh.

## Release blockers

Actual .NET compilation, test execution, Avalonia visual checks, Windows process termination validation, and GD101 hardware test are all required before a real vehicle operation is considered verified. No new OEM routes, raw commands, programming or writes to ECU configuration. MIT/free/independent implementation remains the project policy.

## GD101 TP 2.0 native calling convention rehearsal

The [Q5 evidence review](Q5-DIAGNOSEWEGE.md) separates comparative observations from the fictional addresses used here. `gd101-tp20 abi 19` runs the 04.04 StdCall delegates through process-local [unmanaged entry points](https://learn.microsoft.com/en-us/dotnet/api/system.runtimemethodhandle.getfunctionpointer) backed by C# test methods. No adapter API exports are resolved. No independently compiled vendor binary or device is involved. The same 4,152-byte message layout is used by the existing ISO15765 path. The TP rehearsal uses protocol 5, no padding, and a four-byte big-endian CAN identifier. The simulated peer checks field offsets separately.

The scope is a single scripted exchange with a virtual clock. Open, READ_VBATT, 11-bit CAN at 500 kbit/s, [PASS_FILTER](https://www.quantexlab.com/en/develop/j2534/pt_start_msgfilt.html) without a flow-control pointer, TP setup, stop filter, filter the acknowledged receive ID, negotiate a fixed test timing profile, check voltage again, read one fictional identity, acknowledge two blocks, exchange disconnect frames and release resources. No retry. Errors release acquired filters, channel and device in reverse order. A successful device close cannot cancel an earlier error. The fixture accepts neither input files nor arbitrary commands.

Test scenarios include `drop`, `switch`, `timeout`, `late`, `wrong-id`, `echo`, `iso`, `sequence` and `cleanup`. The latter preserves four independent errors. The peer and clock are synthetic. GD101-specific message status, physical timing, filter behavior, power stability and cleanup remain unverified. Any future hardware implementation must use the existing supervised worker, checked driver binding and separate authorization. It must not bind the test session to vendor functions or reuse sample destinations.
