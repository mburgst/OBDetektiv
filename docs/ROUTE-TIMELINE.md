# Communication timeline (v0.9.2)

## Scope
This is instrumentation of the existing single standard PID 00 operation, not a raw CAN logger, new diagnostic request, VAG gateway scanner or verified J2534 transport. The same address, protocol, filters, read-service allowlist, voltage gate, request count and timeout policy are retained. The existing worker isolation and explicit stationary approval still apply. The adapter and driver have not been tested.

The recorder starts immediately before the existing PID 00 exchange, after the channel/filter setup. It timestamps events using a monotonic host stopwatch, not the driver's timestamp or CAN bus timestamps. WriteAccepted means the native API accepted one message, not that it was received by the ECU. EmptyRead includes the numeric native status (0, 9 or 16 as accepted in the existing code). IgnoredEnvelope includes status indications or other rejected envelopes and is not proof of traffic from a particular ECU. Unrelated means the application classifier did not match; Pending is an accepted response-pending indication; FinalReply includes positive, negative and malformed final candidates; Deadline means the existing loop exited without a final reply. There may be driver-call latency beyond the configured read-loop budget. Timing does not identify a defective part.

The recorder retains the first 128 events and counts omitted events. A truncated prefix cannot establish a full chronology. No new queries or automatic retries. If the driver throws, cleanup fails, or the watchdog terminates the worker, no complete timeline is returned; the existing worker failure and optional operation log remain available. No partial native crash log in this release.

## Use without hardware

```powershell
dotnet run --project src/OBDetektiv.Cli -- route-review examples/route-trace-synthetic.json
```

The synthetic fixture has a 94 ms local elapsed time and five recorded events. Imported data are always normalized to `offline-unverified`; the analyzer recomputes PID support and outcome from the final payload, validates the chronology and rejects inconsistent metadata. Older v1 route reports without timing remain readable; elapsed time is null. The `IOfflineRouteTransport` contract is deliberately closed to one named read result, with a scripted replay implementation. It does not expose a native sender or arbitrary byte command surface. Other native operations still use their existing implementations.

## First actual test (after local build and hardware preflight)
Follow FIRST-HARDWARE-TEST.md. In Avalonia Hardware, after a successful adapter probe and explicit consent, run PID 00. The timeline appears underneath the existing status. Save only if desired using a new local JSON path; existing files are not overwritten. Use the offline analysis button on a selected file to inspect prior evidence; this cannot set live hardware prerequisites. The last completed live result is retained in memory until a new route attempt; importing a file does not replace it. The CLI's existing `obd-route` JSON output now includes the `timeline` object; capture that output locally and use `route-review` to inspect it later. Do not execute live commands for offline tests.

## Privacy and GitHub
The timeline adds only event categories, elapsed time and selected empty-read statuses; there is no raw frame capture. The containing existing route report includes final response hex, capture time, route and PID bitmap. Treat this as private diagnostic evidence. The reduced review output does not include raw hex or capture time; it still contains a supported-PID list and timing, which can fingerprint a vehicle configuration. Review manually before sharing. No upload or automatic persistence. Default GUI save path is outside the repository. Never publish real logs as examples without explicit approval.

## Next
Build/test on Windows, validate actual GD101 ABI and route evidence, then identify the Q5 module identities and verified gateway addressing. Extend transport boundaries only from documented requirements and actual captures. Do not invent OEM routes, TP2 channel parameters or GRA signal definitions. MIT/free/independent implementation remains binding.
