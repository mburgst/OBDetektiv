# v0.9.18 — persistent workflows and repeated observations

## Workflows
A case may contain an optional `workflow` object with the existing `autodiag.workflow.v1` schema. The embedded package is validated, hashed through the case revision, and evaluated against current primary evidence only. Applicable stages are materialized as `workflow/<id>` journal steps. An old case with no package retains its original revision calculation and has no implicit active workflow. In the GUI choose **Standard übernehmen** (GRA) or load one of the local examples; remove the package explicitly if desired. Each case owns its package; opening a different case does not inherit it. Restoring identical evidence can restore the same content fingerprint; this is not an immutable event sequence.

## Repeated signal observations
A cruise case may contain an optional `signalArchive` list of 1–32 objects (`label`, `source`, `context`, `signals`). In the GUI, assign a unique label and archive the current matrix before collecting new data, or manually attach the primary matrix of a separate earlier case. Only the normalized matrices are retained, not their original traces or notes. Source and gearbox context must match. Labels do not establish chronological order, actual vehicle identity, measurement time or independent sampling. A later change of gearbox context is rejected while incompatible matrices remain attached. Duplicate labels (case-insensitive) and the reserved current label `Aktuell` are rejected. The current primary observations remain unchanged.

The review differentiates `different-observations`, `same-known`, `same-known-incomplete`, `insufficient-evidence`, and `not-applicable`. Differences generate `archive/<id>` follow-up steps and a separately linked hypothesis about repeatability/measurement assignment. Missing observations cannot turn into contradictory values. No probability or defective-part inference. Current workflow conditions do not consume archived values.

CLI (offline only; choose a fresh output filename):

```powershell
dotnet run --project src/OBDetektiv.Cli -- dossier attach-workflow examples/dossier-demo.json examples/q5-cruise-workflow.json case-A.json
dotnet run --project src/OBDetektiv.Cli -- dossier archive-signals case-A.json examples/dossier-demo.json "Prüfung A" case-B.json
dotnet run --project src/OBDetektiv.Cli -- dossier signal-archive case-B.json
dotnet run --project src/OBDetektiv.Cli -- dossier remove-workflow case-B.json case-C.json
```

The case and HTML report writers now stage a completed UTF-8 file in the same directory and publish without overwriting existing targets. This avoids direct truncation, not a guarantee of persistence through power loss or a privacy/secure-erasure feature. Choose a new filename; temporary files can remain after an abrupt termination. Files are unencrypted. Ctrl+K toggles the function search; no vehicle action is bound to this shortcut. See the public Avalonia documentation https://docs.avaloniaui.net/docs/input-interaction/keyboard-and-hotkeys .

The coolant and battery examples are purely advisory and intentionally avoid OEM thresholds. No ECU operations added. .NET and Avalonia execution remain unverified in the authoring environment.
