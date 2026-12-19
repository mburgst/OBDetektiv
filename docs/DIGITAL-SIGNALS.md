# Digital signal workbench — 0.9.4

This workbench records **manual normalized observations**, not direct ECU reads. Use only a stationary vehicle and known signal mappings. Do not treat logical addresses as CAN identifiers. No hardware connection is opened by this feature.

1. Select the step (e.g. resume). Start a new manual capture. Save previous data first: loading another capture or starting a new one replaces the current view.
2. Before operating the control, choose the independently observed normalized states for STG16 and STG01. Use unknown if not available or not understood. Capture Before.
3. Repeat with the control operated (During), then released or latched (After). Each capture resets selection to unknown. Additional samples are optional. Pedal tests have only STG01; clutch test is not applicable on automatic cars.
4. Stop, inspect evidence and save JSON locally. The displayed timestamps are elapsed operator-entry time, not physical ECU sample times. The chart shows points only (no invented state between points); crosses are unknown, orange lines mark phases. Upper/lower rail = active/inactive. Zoom 1×/2×/5×/10×, position 0–100%.

The review counts differences between adjacent known samples at most 1000 ms apart; this threshold is a conservative visualization/statistics convention, not a vehicle specification. Longer gaps and nulls are uncertain intervals. Three ordered markers allow the existing SignalMatrix to analyze the selected step. Phase assessment is not dependent on the short-gap count and is not proof of synchronized sampling. No inference of faulty parts, contact bounce, exact edge times or current vehicle condition. Sources are simulation/manual-unverified/offline-unverified; external manual files are normalized to offline-unverified and cannot be appended to a manual session.

## JSON and CLI

Schema `autodiag.digital.v1`, fields `source`, `step`, `samples` (milliseconds, column, engine, marker). Times strictly increasing, non-negative, <= 1800000; max 10000 samples and 2 MiB UTF-8. Marker `none` or `before`, `during`, `after` in order, at most once each. Bit values JSON true/false/null. For pedal steps column must be null. See examples/digital-resume-demo.json. Local exports may contain private observations; no automatic upload. GUI uses a save dialog with overwrite prompt; core SaveNew refuses overwrites.

```
dotnet run --project src/OBDetektiv.Cli -- digital-demo
dotnet run --project src/OBDetektiv.Cli -- digital-review examples/digital-resume-demo.json
```

The CLI emits structured JSON. No native route or ECU authorization can be derived from this data. No external project code copied for this implementation.
