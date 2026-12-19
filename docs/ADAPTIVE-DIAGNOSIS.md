# Adaptive diagnosis v0.7

The rule engine is a local, deterministic, independently written component. No LLM, account, network or subscription is required. The optional Codex consumer reads JSON. The engine is not an actuator or vehicle command scheduler. Native communication is unchanged and remains experimental.

## Use

From the repository root:

```powershell
dotnet run --project src/OBDetektiv.Cli -- agent help
dotnet run --project src/OBDetektiv.Cli -- agent cruise examples/agent-resume-transfer.csv automatic
dotnet run --project src/OBDetektiv.Cli -- cruise --demo --scenario resumeFault --out cruise-demo.json
dotnet run --project src/OBDetektiv.Cli -- agent cruise-demo cruise-demo.json
dotnet run --project src/OBDetektiv.Cli -- telemetry --demo --seconds 120 --cold --out coolant-demo.json
dotnet run --project src/OBDetektiv.Cli -- agent telemetry coolant coolant-demo.json cold-start
dotnet run --project src/OBDetektiv.Cli -- history advise ENTRY_ID coolant
```

The CSV example is synthetic documentation; the manual import path cannot authenticate provenance. Never use the fixture as vehicle evidence. `manual` / `automatic` / `unknown` is operator supplied. Normalized signals: 1=active, 0=inactive, empty or ?=missing. On/off latch; momentary functions should return to rest. A combined or unsupported OEM signal is not evidence of failure. No native OEM measurement mapping is included.

Telemetry contexts: `unknown` (default), `cold-start`, `warm-engine` for coolant; `rested-engine-off`, `engine-running` for battery. These are operator descriptions, not independently verified. No universal temperature or voltage fault thresholds are assumed. A single sample is not a trend. A net temperature decrease is descriptive, not a thermostat diagnosis. Historical review deliberately uses unknown operating context. Data remains local.

## JSON contract

`autodiag.agent.v1`: topic, source, evidence (`id`, `state`, `detail`), suggestions (`id`, `kind`, `priority`, `reason`, `action`, `evidenceIds`), nextStep and limits. Smaller priority runs first in the recommended review order, not an estimated likelihood. Ties sorted by ID. Every referenced evidence ID is present. `nextStep` is advisory; no raw request, tool invocation or executable payload. Recompute after changing input. Missing or unverified evidence must never be treated as a successful test. A report remains a snapshot of its input, not a live dashboard.

`autodiag.historical-agent.v1` includes capture time and local entry ID. It is private. Do not post raw reports without reviewing them. Historical samples are not merged, and profile association does not authenticate VIN. Mode 03 positive data is not a complete OEM scan; timeout/negative responses are rejected, not treated as an empty list.

## Desktop

Open Adaptiv. Choose manual signals from Signale or the current GRA demo, separately. For telemetry choose topic/context and the loaded recording. For a history review select an entry in Historie first and choose the matching topic. Explicitly rerun after changes. JSON and next-step cards show the previous analysis until rerun.

## Validation and release boundary

New tests cover priority order, missing signal, automatic gearbox, latch transitions, synthetic source, snapshot, context mismatch, historical source and DTC errors. These are source-level test cases until executed. No new dependency and no J2534 source changes. The GD101 must be bench tested before any native requests; exact Audi ECU route and signal definitions remain open. No autonomous hardware tests.
