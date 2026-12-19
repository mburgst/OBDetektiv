# Selective diagnostic workflows (0.9.23)

OBDetektiv is a diagnostic workbench, not a feature-for-feature clone of a commercial scanner. Prioritize a function when it adds evidence, narrows a competing hypothesis, improves measurement quality, or validates repair outcomes. New functionality must be available offline, without subscriptions, and use independently authored implementation. Third-party applications are optional black-box reference tools. Do not copy their code, labels, proprietary databases, UI layouts or trace-derived implementation internals. This document records our design policy, not an independent clean-room audit.

## Reference documentation plan

`reference-plan FILE cruise|coolant|battery|general` consumes the existing normalized reference format. It orders logical module candidates by symptom, then reports separately: externally reported installation, observed responses, silence, rejected requests, unknown data and inconsistent installation/response. It is not a scanner and does not resolve CAN routing. For cruise: gateway, steering-column electronics, engine, ABS and possible gearbox are the focus. In the GUI: Steuergeräte > Referenzvergleich > Symptombezogener Dokumentationsplan. Missing observations must not be interpreted as absent modules.

## Standard OBD evidence

`standard-obd-review READINESS MODE03 MODE07 MODE0A` accepts manually associated, reassembled CAN ISO-TP application payloads (no CAN IDs, transport headers or padding). Use `-` for a missing group. Example, synthetic only:

```
dotnet run --project src/OBDetektiv.Cli -- standard-obd-review 4101810FC848 43010571 47010571 4A00
```

In the GUI: Protokollanalyse > Standard-OBD (Readiness and DTC groups). Mode 01 PID 01 is decoded into the reported MIL request, number of stored DTCs, compression/spark layout and monitor support/completion flags. Reserved or revision-dependent bits remain opaque (including spark C/D bit 4). Monitor completion is not a mechanical health verdict, a readiness-setting procedure or a legal emissions/inspection result. No emissions-system modifications, resets, or readiness manipulation are supported.

The DTC responses are checked for matching service, count, exact length, duplicate/zero DTCs and negative response. Confirmed, pending and permanent groups remain separate; positive empty, missing, invalid, negative and response-pending are distinct. Nullable membership means unknown, not absent. A permanent-only DTC can be historical, and confirmed does not necessarily mean currently active. Compare only manually associated responses from the same responder under documented conditions. A count discrepancy produces a warning, not reconciliation. Advice reuses the existing small independently authored FaultCases hint mapping (P0571, P0562, P0125, P2181). The status qualifies the next test. No proprietary DTC database. Outputs are offline-unverified, not automatically appended to a live dossier. No new native requests.

## Sources for behavior, not source code

- Ross-Tech generic OBD tour: https://register.ross-tech.com/vcds/tour/obd-2.php (feature-level descriptions of modes and readiness; no implementation copied).
- Public PID bit map: https://obd2pid.com/pids/01-01 (secondary reference for monitor support and completion; not an authoritative revision-controlled SAE specification). The spark bit 4 is intentionally uninterpreted until the applicable standard revision is known.
- Existing independently implemented `ObdFaults` CAN application payload conventions are reused. Verify against the applicable SAE J1979 / ISO 15031-5 version and real GD101 replies before enabling any new live request.

## Next priorities

1. Actual .NET build, regression suite and Avalonia smoke test before adding more UI.
2. GD101 validation, independent module identification and verified VAG routes; real stationary GRA measurements and capture provenance.
3. Connect existing guided signal acquisition and independent reference evidence to a single symptom-focused workflow; actual per-observation acquisition timestamps and unsupported-value classification.
4. Provide a focused, validated measurement collection plan (verified ECU definitions only), session comparison and reporting. Further offline improvements only when they help this path.
5. Release validation and dependency/license audit. Deliberately defer coding, flashing, adaptation, actuators, resets, feature activation, security access and emissions manipulation. No paid third-party dependency.
