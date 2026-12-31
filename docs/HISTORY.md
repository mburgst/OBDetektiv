# Local vehicle history (0.6.0)

The `OBDetektiv.History` project uses the public Microsoft.Data.Sqlite API. The SQLite schema, storage, comparison and privacy filtering are independently written. No diagnostic project source is reused. Microsoft.Data.Sqlite is a separate open-source library, pinned to 10.0.16; see [NuGet metadata](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16). Transitive dependencies (including SQLitePCLRaw and native SQLite) must be restored and their licenses/advisories reviewed before distribution. No paid encryption package or other paid dependency is selected. MIT remains the license for our own code.

## Data model and privacy

On opening a cruise check, OBDetektiv evaluates the earlier results at a single UTC reference time. The CLI preserves `history.patterns[].pairs` and adds `history.evaluatedUtc` and `history.patterns[].results`. Each result includes the pair, both observation times when known, age in elapsed days, recency, reliability and eligibility. Use capture times for signal findings and reported ignition times for manual answers. A missing time leaves the exact age unknown.

The older observation determines the age band. Under 30 days takes priority over 30–89 days, followed by undated pairs. Results at least 90 days old or dated in the future remain visible without affecting priority. Within a band, a signal with a matching answer takes precedence over a signal alone, followed by a manual answer with a matching follow-up and then a manual answer alone. A follow-up never counts as a separate pair. These are planning rules. No probability or hardware permission is inferred.

The desktop and `history cruise-guide PROFILE BASIS` compare earlier saved checks of that vehicle on opening. They validate up to 32 older snapshots (64 MiB total) in descending order of last update. A save time is never used as a measurement time. The comparison is computed locally. Historical findings affect tied priorities only. The HTML report and JSON may include earlier cycle names.

Schema 8 remains unchanged. Earlier journals still replay strictly. An asterisk before a stored step ID records that history broke a tie for that question. Replay checks that the step could have been next within that priority group, including assignment and follow-up prerequisites. It never needs the old ranking or another snapshot to recover the answers. Preview 11 cannot replay these marked answers. Back up the database before using the new workflow if you need to return to that version.

**Guided cruise checks** · The first answer for a selected vehicle upgrades the database to schema 8. Back up the database before answering if you may need an older version. The `cruise_guides` table keeps a private, unencrypted copy of the selected stand logs, including notes and embedded measurements, and the ordered answers. Each update checks the previous revision. A stale window cannot overwrite a newer answer. Backups include these records.

When reopening a [guided comparison](Q5-STANDPROTOKOLL.md), OBDetektiv validates the saved input files, profile and revisions, then replays the answers in order. The original paths are unnecessary. Simulations stay separate. Use `history cruise-guides PROFILE` to list saved comparisons and `history cruise-guide PROFILE BASIS` to review one. Treat all output as private.

Backup verification and copying check the database structure and reject invalid stored values. For schema 7 this includes the storage types of measurement times, context, channels, revision, frame and pressure flag. A successful check does not establish that the recorded measurements are accurate. A failed copy leaves no new backup at the requested destination.

- Default DB: `%LOCALAPPDATA%/OBDetektiv/history.db` on Windows, the .NET LocalApplicationData equivalent on other platforms. Editing a visit or creating a history entry can create this database. An untouched, empty visit causes no write. All data stays local.
- `vehicles`: manually assigned internal random ID, label, model, engine, model year, transmission, creation time. No VIN required. Q5 defaults are suggestions, not a detected profile. Mileage is optional per entry.
- `entries`: profile link, random ID, kind, source, UTC capture/entry timestamps, optional mileage, title, bounded JSON payload. SQLite foreign keys and transactional initialization starting at schema version 1. Unknown newer versions are rejected. Parameterized queries; 500 recent entries shown, internal list limit up to 5000. No automatic pruning.
- Telemetry and demo reports retain their original capture time; mode 03 requires an explicit capture time (actual host response time in GUI or manually specified at import). Manual maintenance time defaults to entry time. Imported sources are not authenticated, and assigning an entry to a profile does not establish a VIN or ECU identity. OBD records are always marked unverified. Simulation never compares against OBD.
- `history compare`: same profile, source and kind, two distinct chronological records. Telemetry statistics and mean difference (if both values present); fault set differences for positive, internally consistent 7E8 Mode-03 payloads only; demo GRA step changes. Different conditions/ECUs may affect results; a missing fault in a later valid response does not prove a repair. Failed reads are rejected, not represented by an empty DTC list.
- Private export: selected entry's original JSON only. No overwrite. Reimport using explicit profile, title, mileage and, for fault data, actual capture timestamp. This is not a full database backup or round-trip of all metadata.
- Support export: fixed allowlist of kind/source and counts/coverage. No profile names, IDs, notes, timestamps, raw data, mileage, VIN, DTC values or imported free text. Maintenance records cannot be shared via this function. Review output before public posting. No automatic upload.
- SQLite is **not encrypted**. File access is controlled by the local OS account. Local DB and private export can contain sensitive data. Deletion is logical, not certified secure erasure. Use the SQLite backup commands below for a full private snapshot. Never commit the DB, private files or backups. The `.gitignore` is supplementary, not a privacy guarantee.

## Resumable visits and version history (schema 4)

The next visit write, including an automatic save, upgrades schemas 1 to 3 in the same transaction as the write. Version 2 adds reference scans. Version 3 adds the `visits` table and a profile/time index. Version 4 adds the version archive and records the source revision of a restore. Reading visits and version lists leaves the database schema unchanged. Existing schema 3 visits start with their last available revision. Previously overwritten states cannot be reconstructed. Make a private backup before upgrading. Older builds supporting only versions 1 to 3 cannot open schema 4.

Each successful update archives the previous revision and writes the new current state atomically. The current snapshot is self-contained. Within one visit, archived revisions share unchanged blocks of up to 32 KiB. Each revision has a size limit and a SHA-256 digest checked on load. The digest helps detect damage and provides no authentication. Listing versions reads metadata only. Unassigned visits have a null profile. A profile containing visits is protected against deletion.

The desktop app queues changes as they arrive. Edits in the same UI operation are grouped. A single background writer commits a snapshot for each pending visit. If an edit arrives during a write, the visit stays pending until the next commit. Closing waits for pending changes across all profiles and warns before discarding any failed writes. A sudden process exit preserves the last completed transaction. Input still in memory or in a worker may be lost. **Termin speichern** remains available for an explicit save or retry.

Each desktop window with a saved visit holds a local marker under `visit-recovery` in the app data folder. The 32-byte marker contains the visit ID and the profile ID (zero for unassigned visits). A file lock excludes live windows. A normal window close retires the marker. After an unexpected exit the next window offers the last active saved visit. The user can restore it or skip the offer. Only a confirmed restore loads and validates the payload. Skipping leaves the stored visit intact. SQLite backups contain the visits independently of window markers.

A visit has a stable ID, original start time, last-save timestamp and revision. Updates require the previous revision, profile, start time and compatible source. In **Berichte & Replay**, open the visit and choose **Versionshistorie**. Selecting a past revision previews it. Restoring it creates a higher revision with the same visit ID. The previously current state remains selectable, as do earlier notes and observations. No versions are automatically pruned. Plan for growth in the database and backups. The bounded `autodiag.visit.v1` payload holds up to 16 MiB of editable fields and observations. It excludes transport traces and device permissions. Observation IDs keep acquisition contexts separate across restarts. On load, the app checks the selected profile, index metadata, schema, source and payload before switching visits. The local database and backups contain **unencrypted** user input.

`history visits PROFILE` lists visits for one vehicle. Use `-` for unassigned visits. `history visit-summary PROFILE VISIT_ID` reads a single visit without returning its notes or measurements. Pass a revision after the visit ID to inspect a particular version. Use `history visit-versions PROFILE VISIT_ID` for the newest-first list, including the current revision. All commands accept `--db PATH`.

### Comparing two saved versions

Choose **Stände vergleichen** in the version history. The left column shows the earlier revision, the right column a later revision of the same visit. You can compare two archived revisions. The comparison is read-only and excludes save timestamps and restore metadata.

```text
history compare-visit PROFILE VISIT_ID EARLIER LATER
history compare-visit PROFILE VISIT_ID EARLIER LATER --details
history compare-visit PROFILE VISIT_ID EARLIER LATER [--align elapsed|utc|position] --series PAGE [--paired]
history compare-visit PROFILE VISIT_ID EARLIER LATER --maneuvers [NUMBER]
```

Use `-` for unassigned visits. The default JSON lists the changed fields. With `--details`, the summary also includes before and after values. This output can contain private text despite VIN masking. Long text is excerpted around the first difference.

For all sample differences, open **Messdetails** in the desktop app or start with `--series 1`. The `series` object gives `number`, `pageCount`, `total` and up to 20 `rows` per page. Each row has `field`, `before` and `after`. Page 1 is empty when there are no measurement changes. Requests outside the page range fail. The desktop filter limits the list to a single channel or series.

The optional `--align` setting also applies to the summary and `--details`. The default `elapsed` compares time since each recording's first frame. A common shift of the start and response timestamps appears once in the summary. Use `utc` for overlapping captures on the same clock, or `position` for the original index comparison. Voltage curves use their recorded offsets from the start of the test in both time modes. If the origin, source or recorded vehicle differs, the affected comparison falls back to position and flags `incompatible`.

The `alignments` array reports the effective basis per series, matched and unpaired counts, tolerance and largest matched time difference in seconds. The time window is half the smaller lower median of the two series' positive intervals. Without a positive interval on both sides only exact matches qualify. Matching proceeds chronologically, preferring a closer following sample and the earlier sample on ties. Duplicate timestamps retain their order. Samples are never reused or interpolated. The `--paired` option on a series page restricts results to differences within time pairs and requires a time comparison.

For example, `history compare-visit - VISIT_ID 1 3 --align elapsed --series 1 --paired` returns the first page of differences within matched samples of an unassigned visit. Frame numbers identify the original left and right positions. A dash indicates a missing partner. Channels within a frame are paired by ID. Missing frames, omitted channels, readings without a numeric value and measured zero remain distinct. A time match cannot establish equivalent operating conditions.

#### Driving maneuvers and operating conditions

Use `--maneuvers` on its own to list comparable segments in two saved recordings. The result includes the sources, compatibility, the number of frames with unusable context on either side, matched pairs and unmatched segments. Each section has a one-based number. For example, `history compare-visit - VISIT_ID 1 3 --maneuvers 1` returns the first pair or single segment with its channel means, units, valid and absent counts, quality labels and signed changes (later minus earlier). A missing partner or incomplete channel leaves the difference null. Each stored frame has equal weight.

The comparison requires matching origins, recording sources and vehicle labels. It groups contiguous observations by motion, load and coolant temperature. Each earlier segment gets the closest unused later candidate within the speed, rpm, load, temperature and duration limits. The order and start times can differ. This is independent of sample alignment, so the option cannot be combined with `--align`, `--details` or `--series`. See the [detection and matching rules](TERMINE-UND-NACHPRUEFUNG.md#fahrmanöver-und-betriebszustände-vergleichen). Matches are descriptive and do not establish vehicle identity, braking, a fault or a successful repair.

The overview also reports `abnormalPairs` and `noticeOnlyPairs`. Each section lists `abnormalCount`, `noticeCount` and `unassessedCount` by channel. Section numbering is unchanged. For `--maneuvers NUMBER`, inspect each metric's `assessment` for `level`, `threshold`, `medianDifference`, `interpretation` and `nextCheck`. Thresholds use the channel unit, with percentage points for percent readings. Both differences use later minus earlier.

An `abnormal` result requires the mean and median differences to meet the same threshold in the same direction. A `notice` identifies a possible confounder or inconsistent evidence. A `normal` result means both differences are below the screening threshold. A `notAssessable` result leaves the question open. Unpaired segments have no assessment. The [screening rules](TERMINE-UND-NACHPRUEFUNG.md#auffällige-unterschiede-einordnen) describe changes between saved observations and cannot establish a failed part or verify a repair.

### Recurring maneuver findings

```text
history visit-recurrences PROFILE|- VISIT_ID [--profile] [NUMBER [--minutes N] [--available SOURCES]]
```

By default the review uses up to 32 recent saved versions of the visit. With `--profile`, it takes the current version of the specified visit and the latest version of up to 31 other recently saved visits for the same assigned profile. Unassigned visits cannot be combined. The review is read-only and independent of the two-version selector. It excludes incompatible sources and vehicle labels, empty recordings and overlapping capture intervals. The first usable recording in save order is the common reference. Its capture time is retained.

For each reference segment, the same channel must cross the comparison threshold in the same direction in two or more other recordings. Context notices, incomplete readings and sections without a match count separately. The overview includes the source list, exclusions, signed direction, counts, possible explanations, counterevidence and next checks. Append a one-based finding number for the individual hits. Each hit's `recording` refers to `recordings[].number`. For example, `history visit-recurrences PROFILE VISIT_ID --profile 1` returns the first finding across visits. The overview's `assessed` count includes both directions, observations below threshold and notices. It excludes unassessed channels and unmatched maneuvers. Differences are relative to the reference, with thresholds in the channel unit or percentage points. The reference itself may be atypical. Counts do not establish probability, independent repetitions or a component diagnosis.

Each overview entry lists all tied first choices in `leadingCauses`. Request a numbered finding to inspect `hypotheses` in order. Each entry has a stable `id`, a one-based `rank`, `support`, `title`, `reason`, `nextCheck` and `interpretation`. Equal evidence shares the same rank. The support levels are `corroborated`, `compatible`, `open` and `weakened`. The field `possibleCause` still names the first ranked hypothesis. The finding's `nextCheck` now follows the recommended action. The ranking applies only within that finding.

### Next investigation

The overview, numbered detail and `visit-check` response expose `recommendation` with `causeId`, `title`, `step` and `reason` on each finding. Use `causeId` to locate the matching hypothesis and its interpretation. The step matches the finding's `nextCheck`. A supported hypothesis can still rank first while the recommended action checks a different explanation. Each hypothesis retains its own original `nextCheck`.

The first suggestion follows the ranking. After a result, only unchecked causes at the best remaining rank are eligible. Within that rank, check changed conditions first, then the reference when a cause has support from a manual check, then the measurement channel for inconclusive results. Remaining ties use the existing order. Notes do not inform this choice. When all causes have results, `causeId` is null. The step asks for independent evidence to resolve an inconclusive check, verify a supported explanation or reassess the comparison if every check contradicted its cause. Reopening derives the recommendation from the same stored evidence. No additional database write or migration is needed.

For pressure and airflow, the companion direction refers to the same section. A null direction leaves the association open. `contextChanged` includes notices, while `contextSignals` lists only context channels with a confirmed shift of both mean and median. No check starts a measurement or marks a cause as verified.

### Guided check plan

The overview exposes `recordedChecks` and `totalChecks` per finding. A numbered `visit-recurrences` response and every successful `visit-check` response include `finding.plan`. The plan contains `total`, the one-based `currentStep`, `completed` in order of last save, and `remaining`. Each entry contains `causeId`, `title`, `step` and `outcome`. Notes stay on the individual hypothesis. An inconclusive result counts as recorded.

For the current step, `finding.plan.suggestion` contains `causeId`, `source` (`recording-comparison`), `outcome` (`supports`, `contradicts` or `inconclusive`), `reason` and `evidence`. The latter two are German display text with the interpretation, measured differences, units and any gaps. Use the structured outcome for integration. The suggestion is null when no step remains. It is recomputed from the same matched recording sections and is never stored automatically. Accepting it as a manual check requires the usual explicit `visit-check` request. It cannot provide independent corroboration of its own measurements.

A missing measurement can produce `finding.plan.capture` for the current cause. The plan includes `kind` (`recording`, `pair` or `context`), `title`, `instructions` and the required inputs. Recording plans include `channels` with identifiers, labels, units and a missing flag. The `extended` flag identifies plans requiring optional channels. Pair and context plans supply `firstLabel`, `secondLabel` and the unit where applicable. A completed plan has no capture request.

```text
history visit-capture PROFILE|- VISIT_ID [--profile] NUMBER CAUSE_ID REVIEW_ID --recording FILE
history visit-capture PROFILE|- VISIT_ID [--profile] NUMBER CAUSE_ID REVIEW_ID --manual FIRST SECOND CONTEXT
```

Use a separate local telemetry JSON with the same vehicle label and source, outside all existing recording windows. Enter manual pairs in the displayed unit, without unit suffixes. Include the source and time context in the third field. The command checks the review token and expected input kind. Inspect `review.complete` and `review.summary` even on exit code zero. An incomplete observation has a null `review.note` and `review.suggestion`. A complete observation returns a proposed note and a suggestion with `causeId`, `outcome`, `reason`, `evidence` and `source`. A new recording uses `recording-capture` and the original reference sections. A manual pair uses `manual-unverified` and the first value minus the second. Verify timing, units and operating conditions independently. Free text and missing reference sections leave the outcome `inconclusive`. The original `plan.suggestion` remains available for comparison. No recording, note or outcome is written. Keep the original file separately. After reviewing the evidence, include the note in an explicit `visit-check` request, respecting the 400-character limit. Manual arguments may remain in local shell history.

For a guided workflow, read the first entry in `remaining`. Look up its `causeId` in `hypotheses` to see the interpretation. After checking the evidence, submit that ID and the current `reviewId` via `visit-check`. Read the updated plan from the response before continuing. Only the first pending item is selected by the recommendation. Later entries preview the remaining rank order. Corrections can reorder it. When `currentStep` is null, `remaining` is empty and the recommendation describes what additional evidence is needed. Use the same numbered comparison to resume after restarting. The plan is derived from the recorded results and requires no separate storage.

### Counterchecks for ambiguous or conflicting results

For a numbered finding, `finding.plan.counterchecks` lists optional follow-ups for completed causes, including after `currentStep` becomes null. Each entry supplies `causeId`, `trigger`, `title`, `reason`, `step`, `interpretation` and an optional `capture`. Triggers are `conflict`, `mixedEvidence`, `inconclusive`, `alternatives` and `unexplained`. Several supported causes may coexist. An opposite decision for a different cause alone does not establish a conflict.

### Previously observed measurement sources

For an assigned profile, `visit-recurrences` and `visit-check` include `detectedSources` with the latest matching frame for each observed category. Each entry identifies the source, visit ID, revision, frame number and original capture time. The report's `origin` and `source` apply to all entries. An unassigned comparison has no profile history.

- `basic` requires speed, RPM, load and coolant temperature in one frame. `extended` additionally requires at least one valid extra channel. `pressure` requires zero speed and RPM plus MAP and barometric pressure with identical known response times.
- `finding.plan.captureObservation` and each countercheck's `observation` require the specific channel combination in one frame. A missing observation leaves availability unknown. Target values, independent readings and context require manual confirmation.
- The comparison window is supplemented by the latest 32 saved versions for the same profile, origin and vehicle label, including archived versions. The recording source and vehicle must match. Stopped recordings and invalid values cannot establish availability. `unreadableProfileVersions` counts optional versions that failed validation. These additional versions do not change the comparison, its token or stored preferences.

Each observation includes the following planning information, computed once per comparison.

- `ageDays` counts elapsed 24-hour periods from the latest matching frame. `recency` is `recent` below 30 days, `aging` from 30 to 89 days and `historical` from 90 days. Future and unknown timestamps are excluded.
- `recordingsInWindow` counts the largest set of non-overlapping recordings with a matching frame less than 90 days old. Each recording contributes at most once. `reliability` is `repeated`, `single` or `unknown` for two or more, one or zero such recordings. It becomes `inconsistent` when the window includes both a match and an incomplete attempt for the required combination, unless a subsequent control confirms recovery. Absent channels and missing external values are not attempts.
- `preferred` indicates that the history can break a diagnostic tie. Manual exclusions and the time budget still apply. The counts concern repeatability of acquisition and say nothing about sensor calibration or the probability of a fault.

### Targeted control measurements

For an eligible step or countercheck, `finding.plan.capture.control` or `finding.plan.counterchecks[].capture.control` explains when to check the source again. The same optional `control` object accompanies a `visit-capture` review. It contains `trigger`, `channelIds`, `reason` and `instruction`.

- `historical` targets the entire required set when the last complete frame is at least 90 days old. Even a conclusive comparison can offer this optional check.
- `inconsistent` highlights individual channels that failed in the observation window. The full capture requirements still apply. Pressure checks target both `map` and `baro` with identical documented response times at zero vehicle and engine speed.
- Unknown sources, isolated valid measurements without gaps in the window and deferred checks do not trigger a control. The original observation and diagnostic ranking remain available.

A recording from before or at the last complete observation, a recording at least 90 days old or one ending in the future carries a caution in the review summary. It remains available for historical comparison. Reviewing a file or entering a manual pair never updates the profile or submits a result.

### Reassessing a source after a control (schema 7)

For an active control with `capture.acceptsRecording`, use `visit-capture --recording` as described above. A pressure control accepts the most recent stationary pair with matching, documented response times. A valid manual pair can inform the diagnosis but cannot establish channel availability. Check `review.reassessment` for the expected source, before and after reliability, channel IDs, evidence time and recording count.

```text
history visit-check PROFILE VISIT_ID [--profile] NUMBER --control FILE CAUSE_ID REVIEW_ID supports|contradicts|inconclusive [NOTE]
```

Pass the reviewed file and the same comparison identifiers when recording the decision. The command revalidates the file against the current profile, budget, check and review token. It commits the result and the availability evidence together. A rejection leaves both unchanged. The response includes `reassessment` and the updated plan. A plain check, a note, a preview and `clear` cannot add evidence. Correcting a diagnostic result leaves recorded controls intact.

Only complete, separate measurements less than 90 days old, newer than both the last success and the last gap, qualify. Additional gaps for the required combination in the same file prevent promotion. After a successful control, `recordingsSinceGap` counts disjoint measurements since the last gap for repeatability. One yields `single`, at least two yield `repeated`. A later failure restores `inconsistent`. The full `recordingsInWindow` count remains available. When `fromControl` is true, the visit and revision identify the parent, while frame and capture time refer to the control.

The first accepted control upgrades the database to schema 7. Back up first if an older build must still open the database. The local unencrypted `measurement_controls` table stores a context identifier, parent visit and revision, recording interval, frame number and time, confirmed channel IDs and a pressure flag. It holds no file path or raw trace. The most recent 32 controls in the same profile, vehicle, origin and recording context inform the plan. They never add hits to the comparison. Deleting the parent visit removes its controls. Private backups include this table.

### Countercheck preferences per vehicle (schema 6)

```text
history countercheck-settings PROFILE
history countercheck-settings PROFILE [--minutes N] [--available SOURCES]
history countercheck-settings PROFILE --reset
```

Use the ID returned by `history vehicles`. The first form reads the current settings. The second saves only the options supplied. For example, `history countercheck-settings PROFILE --minutes 5 --available pressure,independent` saves a five-minute budget and two measurement sources. The third restores all sources and removes the time limit. A missing or unassigned profile cannot store preferences.

The desktop saves changes automatically for the selected visit's profile. Subsequent visits and profile-wide comparisons use them. Unassigned visits start with unrestricted defaults on every new comparison. On a numbered `visit-recurrences` or `visit-check`, place `--minutes N` and/or `--available SOURCES` immediately after the finding number to override the corresponding settings for that response only. Omitted options inherit the profile values. The effective selection appears in `finding.resources`. Preferences do not alter the review token, measurements, recorded decisions or visit revisions.

The first non-default preference write migrates the database to schema 6 in the same transaction. The new `countercheck_settings` table has one row per configured profile. A reset removes that row. Deleting a vehicle removes its settings. Private backups include these preferences. Reading them leaves older schemas unchanged. Applications supporting only schemas 1 to 5 cannot open schema 6. Keep a private backup before upgrading.

- `N` is `unlimited` or an integer from 1 to 1440, inclusive, per countercheck. Working times are planning estimates for checking existing data. Additional driving, acquisition and waiting times are excluded.
- `SOURCES` accepts `all`, `none` or a comma-separated selection of `basic` (standard recording channels), `extended` (additional channels), `pressure` (synchronous engine-off pressure pair), `target` (target and actual values), `independent` (independent measurements) and `context` (operating conditions). Select both recording types if both are available.

Each item reports `effort.source`, `effort.requirement` and `effort.minutes`. An unavailable capture has no time estimate. Items outside the selected constraints or without a capture have a null `priority` and a `deferredReason`. They follow eligible checks and remain accessible by ID. `finding.plan.recommendedCountercheckId` is null when no check qualifies. Otherwise it holds the first eligible cause ID. `priority` starts at 1. Equal priorities share the same diagnostic benefit and use the ordinal cause ID as a stable tie-break. `benefit` contains `impact`, `rankIfSupported`, `rankIfContradicted`, a German `explanation` and a nullable `limitation`. The two ranks project replacement of the existing decision for just that cause. Neither projection changes stored evidence.

Comparable measurements precede manual context, insufficient comparison data and unavailable capture. Within each group, conflicts take precedence. Impact then distinguishes a change of leader (`lead`), a change in a tie for first place (`leadingTie`), movement among other ranks (`lowerRanks`) and an unchanged rank (`sameRank`). For the same impact, recent observations precede aging ones. Within each group, repeated observations precede single ones. Historical, inconsistent and unobserved combinations have equal standing. Shorter working time comes next. The trigger order breaks remaining ties. The priority is an ordering for the follow-ups and does not change `remaining` or the regular recommendation.

Use the countercheck's `causeId` and the latest `reviewId` with the same `visit-capture` syntax. Only the current request and captures listed for completed causes can be reviewed. An inconclusive review may include `review.furtherCheck` with the next comparison to make. The current regular step may also supply `finding.plan.furtherCheck` when measurements remain ambiguous. Display these hints without parsing notes or updating stored results.

A confirmed `visit-check` for that cause replaces its previous outcome and note. A countercheck does not add a vote or change the total number of steps. Re-read the plan after saving. A resolved countercheck can disappear. Follow-ups are derived from the original recording comparisons and the stored manual decisions. The extra capture is transient.

### Recording a manual check (schema 5)

```text
history visit-check PROFILE|- VISIT_ID [--profile] NUMBER [--minutes N] [--available SOURCES] CAUSE_ID REVIEW_ID supports|contradicts|inconclusive|clear [NOTE]
```

Use `history visit-recurrences` to obtain the one-based finding number, then request that numbered finding to see all `hypotheses[].id` values and `reviewId`. For example, `history visit-check - VISIT_ID 1 air-path REVIEW_ID contradicts "Offset at zero rpm"` updates the air-path check if it exists. Replace both placeholders. Use the same profile and mode as the review. The command returns the new review ID and the numbered finding. A stale ID is rejected. Refresh the review before retrying. Notes are optional single-line text up to 400 characters. Shell history may retain command arguments.

The latest result replaces the previous entry for that cause. `supports` raises the original support by one level up to `corroborated`. `contradicts` sets it to `weakened`. `inconclusive` records the check without changing the original support. `clear` removes both result and note and takes no note argument. The detail keeps `measurementSupport` separate from `support`. A saved `result` has an outcome, note, UTC entry time and source `manual-unverified`. The time refers to saving the result. The overview includes `recordedChecks` per finding.

Checks are scoped to the comparison mode, ordered recording content and acquisition identities, vehicle and visit identities, reference frame, channel, direction and cause. Changes to ordinary notes alone preserve a check when the recordings and their order remain unchanged. Other evidence sets do not inherit results. A matching earlier comparison can use its own checks again. Results are private local observations, separate from the visit snapshots. They do not create revisions or start hardware operations.

The first successful check write upgrades databases below schema 5 in the same transaction. Reading comparisons leaves older databases untouched. Schema 5 adds `maneuver_checks` linked to the reference visit. Deleting that visit also removes its checks. Older applications supporting only schemas 1 to 4 cannot open the upgraded file. Keep a private backup before upgrading. The database and its backups include the unencrypted results and notes.

### Restoring a saved version

For example, to bring back version 2 of an unassigned visit currently at version 5, use the commands below. Replace `VISIT_ID` with the full ID. The last command requires confirmation and fails if the current version has changed. Success creates version 6 with `restoredFrom` set to 2.

```text
history visit-versions - VISIT_ID
history visit-summary - VISIT_ID 2
history restore-visit - VISIT_ID 2 5 --confirm
```

Use `history backup NEW_FILE` followed by `history verify-backup FILE` for a structural check of a private SQLite snapshot. Restore to a new file using `history restore BACKUP NEW_DB --confirm`.

To remove one saved visit, the CLI requires `history delete-visit PROFILE VISIT_ID REVISION --confirm`. Use `-` for an unassigned visit. Both the profile and revision must match the listing. The operation first creates a private copy under `backups` beside the database. That copy retains the original contents. The command removes the visit, all its archived versions and their data blocks. Other visits are unaffected.

## GUI

Historie tab: load profiles, create/select vehicle, title/mileage; archive current measurement recording, demo GRA report, or last valid standard Mode-03 response. Import individual JSON payloads; enter a timestamp with offset when importing a Mode-03 report. Add a manual maintenance note. Select before and after entries and compare a metric. Inspect JSON, export raw payload privately or reduced support summary to a new file, explicitly confirm deletion. Profile deletion is CLI-only and refused if entries exist. No edit UI yet. UI operations are synchronous and may block briefly on DB locks or large payloads; async pagination and richer timeline visualization remain next improvements.

## CLI examples (PowerShell, local, no adapter required)

```powershell
$h = @('run','--project','src/OBDetektiv.Cli','--','history')
dotnet @h help
$vehicle = dotnet @h add-vehicle 'Mein Q5' 'Audi Q5 8R' '2.0 TDI 170 PS' 2010 'Unbekannt' | ConvertFrom-Json
dotnet run --project src/OBDetektiv.Cli -- telemetry --demo --seconds 120 --cold --out OBDetektiv-before.json
$before = dotnet @h import $vehicle.id telemetry OBDetektiv-before.json 'Vorher (Simulation)' 218000 | ConvertFrom-Json
dotnet run --project src/OBDetektiv.Cli -- telemetry --demo --seconds 120 --out OBDetektiv-after.json
$after = dotnet @h import $vehicle.id telemetry OBDetektiv-after.json 'Nachher (Simulation)' 218000 | ConvertFrom-Json
dotnet @h compare $before.id $after.id coolant
dotnet @h maintenance $vehicle.id 'Thermostat' 'Pruefung geplant' 218000
dotnet @h share $before.id OBDetektiv-support.json
```

Fault import: `history import VEHICLE_ID faults FILE TITLE [KM] --captured 2026-12-12T10:00:00+01:00`. Use actual capture time, not example time. All `history` commands accept `--db PATH` for an explicit alternate database. `history delete ENTRY_ID --confirm` and `history delete-vehicle VEHICLE_ID --confirm` are destructive local-only actions. Codex must obtain user approval for deletions and any transfer of private data. No ECU operations are triggered by history commands.
