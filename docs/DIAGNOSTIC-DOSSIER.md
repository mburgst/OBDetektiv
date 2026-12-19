# Diagnoseakte / Diagnostic dossier (v0.9.8)

Goal: the offline assistant should maintain an explicit, inspectable working case instead of just showing isolated results. Everything works without an AI service. Codex may consume the JSON, but it does not gain a hardware permission.

## UI workflow (German detail page)

1. In Adaptive Diagnose select gearbox (`unknown`, `manual`, `automatic`) for cruise, or topic `coolant`/`battery` and matching operating context for the current telemetry recording.
2. In Diagnoseakte start a case from the signal matrix or the telemetry recording. Alternatively load the separate synthetic demo or open a saved case. Starting/opening replaces the current in-memory case; save first if needed.
3. For cruise: complete all three phase markers in Digitalsignale. Choose **Digitale Phasen übernehmen** in the case. The latest capture for this step is retained, and its three normalized phase samples replace the matching signal rows. For a manual correction, open **Signalmatrix dieser Akte bearbeiten**. Review the draft, then apply the reviewed changes to the case. Save distinct revisions if you want to retain a replaced raw capture.
4. Optionally select a compatible Werkstattbefund and explicitly attach it. The software does not authenticate that the evidence belongs to the same vehicle or time. Simulation and manually assigned/experimental records are kept separate.
5. The recommendation is independent of the notebook. Select a step and record `reviewed` (documented, not necessarily passed), `blocked`, or `deferred`. The next undocumented step is displayed separately from the top recommendation. Changing evidence or context changes the SHA-256 revision and invalidates prior review associations; prior notes stay visible. A repeated note for the same revision and step replaces that note, so the journal is not an immutable event log.
6. Save a private JSON case to a local path. HTML output contains symptom, observations, freeze frames, next checks, notes, provenance and limitations; review it before sharing. Neither file is anonymized or encrypted. No automatic save/upload. Do not commit cases to GitHub.

### Reviewing matrix corrections

The editor opens with the current manual case's matrix and gearbox context. Use the draft to correct or complete observations belonging to that same investigation. Record a separate digital capture for a new three-phase test. **Änderungen prüfen** shows changed phases as `before / during / after`, the context change and which digital captures the edit keeps or replaces. **Geprüfte Änderungen übernehmen** applies the displayed draft. Subsequent draft edits require a fresh preview. Opening or updating the dossier through another operation resets the draft. The preview does not save to disk or alter the case.

Replacing a known phase with `?`, blank or an omitted row is rejected. Unchanged digital steps keep their original capture, including explicit unsupported states and recorded input times. Changing a digitally documented step through the manual editor requires all applicable phases for that step. The previous digital association is then removed from the new case revision. New manual values have no digital timestamp or inherited support state. A formatting-only change keeps the existing revision. Changing the gearbox context requires compatible retained evidence. An archived signal matrix remains bound to its original gearbox context, and new clutch observations require an applicable gearbox context.

```powershell
dotnet run --project src/OBDetektiv.Cli -- dossier preview-signals CASE CSV [GEARBOX]
dotnet run --project src/OBDetektiv.Cli -- dossier update-signals CASE CSV NEW_FILE [GEARBOX]
```

Both commands take a complete draft CSV for the existing case. Omit the gearbox argument to keep the stored context. The first command outputs a comparison, and the second writes a new private case file after the same validation. Existing input and output files are preserved.

### Local vehicle association

For a manual dossier, open **Lokales Fahrzeugprofil** in Diagnoseakte, load profiles from Fahrzeughistorie and select the intended profile. IDs are displayed alongside profile labels. **Gesamte Akte diesem Profil zuordnen** explicitly associates the entire current dossier and its existing archive with that ID. Verify that each observation belongs to that vehicle and context before assigning it. The cockpit and private reports display the ID. The association creates a new revision and retains earlier notes as historical. An assigned case cannot be moved to another profile through this workflow. Begin a separate case for a different vehicle. The association is a local operator declaration. It gives no ECU identity, VIN verification or vehicle-access authorization.

`history bind-dossier VEHICLE_ID CASE NEW_FILE [--db PATH]` checks that the profile exists in the selected database and saves a new private dossier. A bound file can be read on another computer as a declared association. Optional `vehicleProfileId` fields are omitted for older unbound dossiers and archives, preserving their revision. A pre-association reader will reject files containing the new field. If one file is bound, the other needs the same ID for `dossier diff`, `repeat-signals` and `dossier archive-signals`. Existing unbound files can still be compared under the previous source and topic checks. Simulation remains separate.

### Historical module reference

In **Historische Modulreferenz**, load archived references for the bound profile, choose a manual capture and associate it with the case. The list shows up to 200 eligible captures. The archive ID, original time with offset, provenance, reported identity fields and acquisition context are copied into the private case. The case can be reopened and reviewed offline without the SQLite database. Removing the association changes only the case. A new selection replaces the single case reference and recomputes the evidence revision. Earlier journal entries remain available in the prior revision. Files without a reference retain their existing representation. Older OBDetektiv builds cannot open a case containing the new field.

The cockpit labels the reference as historical. The symptom-based plan distinguishes contradictions, silence, denials, partial reported identity and a full reported set of identity fields. A contradiction in a focus module is considered first for the reference investigation. The normalized primary signals stay intact, and the existing definition requirement for cruise-control inhibition remains open. Use the reference to plan an independent identity check. The module address, part number, version and protocol are documented observations without a confirmed hardware route. The before/after case review reports the archived association and its timestamp when added, removed or replaced. To compare actual module observations across captures, use the existing module history with its source and context checks.

The **Messwertplan** can compare the historical identity fields with an explicitly chosen local definition catalogue. The preview and optional HTML export keep exact unverified matches distinct from missing information and conflicting evidence. [Definition comparison workflow](MEASUREMENT-DEFINITIONS.md)

```powershell
dotnet run --project src/OBDetektiv.Cli -- history list-dossier-references VEHICLE_ID --db PATH
dotnet run --project src/OBDetektiv.Cli -- history attach-reference CASE ENTRY_ID NEW_FILE --db PATH
dotnet run --project src/OBDetektiv.Cli -- dossier remove-reference CASE NEW_FILE
```

## CLI examples (PowerShell, from repository root)

```powershell
dotnet run --project src/OBDetektiv.Cli -- dossier review examples/dossier-demo.json
dotnet run --project src/OBDetektiv.Cli -- dossier merge-digital examples/dossier-demo.json examples/digital-resume-demo.json OBDetektiv-case.json
dotnet run --project src/OBDetektiv.Cli -- dossier html OBDetektiv-case.json OBDetektiv-case.html
```

`dossier help` describes the other operations. The `note` operation requires the full current revision (returned by `review`), step ID, disposition, note text, and a new output file. CLI writes never overwrite existing files. The GUI uses the native save dialog and overwrite prompt. Use actual operator evidence only for a manual case, not copied demo signal CSV. Manual input provenance is not independently verified. Revision hashes are change detection, not signatures or authentication. The rule revision must be incremented when changing the rule semantics. Older notes do not prove a check was performed. No automatic cross-session causal inference, vehicle identity authentication or part replacement decision.

## Implementation and provenance

New code uses existing original OBDetektiv Core rules, DigitalSignals, SignalMatrix, Telemetry and FaultCases. No competitor implementation, label database or assets. No new package dependency. The data format is `autodiag.dossier.v1`; `autodiag.dossier-review.v1` is analysis output, not editable input. Import is capped at 16 MiB, 10 digital captures (one per step), 200 notes; nested telemetry/digital/fault limits apply. Unknown/duplicate JSON properties are rejected on the dossier path. A successful offline evaluation grants no hardware authorization. A complete case is not a complete vehicle scan.

## Revision comparison

Use `dossier diff BEFORE AFTER` or **Frühere Akte zum Vergleich öffnen**. The selected file is the earlier revision by operator choice, not a verified timestamp. Comparison covers normalized primary evidence and added/removed/changed recommendations or journal entries; it does not compare all raw bytes or all freeze frames. Only matching source and topic accepted; no independently confirmed vehicle identity. A recommendation that no longer appears does not establish a successful repair.

### Cruise-control follow-up plan

Open the later cruise dossier and choose **Frühere Akte zum Vergleich öffnen**. In **GRA-Nachprüfplan**, record the conditions separately for both dossiers and select **Nachprüfplan aktualisieren**. Record ignition and engine state, control sequence, observation source and the measurement definition used. Use the same wording only if the conditions were actually documented as equal. An unbound manual pair requires vehicle association. Cases bound to different profiles or drawn from incompatible sources are rejected. A gearbox difference takes priority over signal interpretation. A changed historical module reference prompts a separate identity and definition check.

The plan shows both marked three-phase observations per relevant channel, with missing phases and reported non-support visible. Digital observations carry their original relative offsets and any recorded UTC entry times. Matrix entries have unknown timing. Identical digital phases can occur in two revisions when another part of the dossier changes. A later plausible RESUME pattern leads to an independent recheck. The GRA enable and inhibit reasons remain a separate check even when all input patterns look plausible.

Conditions and the plan stay in the current comparison until the case is opened again or changed. The private dossier HTML includes the currently displayed plan. Review the entered conditions before exporting or sharing. Both CLI operations use the existing bounded dossier loader and the same plan.

```powershell
dotnet run --project src/OBDetektiv.Cli -- dossier recheck BEFORE AFTER
dotnet run --project src/OBDetektiv.Cli -- dossier recheck BEFORE AFTER BEFORE_CONDITIONS AFTER_CONDITIONS
dotnet run --project src/OBDetektiv.Cli -- dossier recheck-html BEFORE AFTER NEW_HTML BEFORE_CONDITIONS AFTER_CONDITIONS
```

In the CLI, quote each condition description as one argument. To generate a plan with undocumented conditions, omit both arguments. Save the two observations as separate dossiers before comparing. The plan ranks follow-up steps and keeps each input intact. Successful offline review grants no vehicle access.
