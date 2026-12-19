# Backups and operational metadata (0.9)

- `history backup NEW_FILE` takes a consistent SQLite snapshot through the provider's BackupDatabase API. A temporary file is checked for schema version, exact schema, integrity and foreign keys, converted to a standalone file and moved to a new name. The receipt includes byte size and SHA-256. `history verify-backup FILE` checks structure, not the truth or validity of every payload. A hash is not an authenticity signature.
- Backup, verification and restore support schema v1 and v2. The first successful reference archive import upgrades the live history to v2 in one SQLite transaction. Existing v1 snapshots remain v1. A v2 snapshot restores to a v2 database, which requires a build that supports the new schema.
- `history restore BACKUP NEW_DB --confirm` copies a verified snapshot to a new database; never replaces a database or automatically changes GUI profiles. `history --db NEW_DB vehicles` opens the recovered database explicitly. To activate it in GUI, close all OBDetektiv instances and arrange a manual, verified file replacement with the current DB safely retained. Do not copy live DB/WAL files manually.
- Desktop path fields for history exports, backup and restore, measurement exports, demo reports, workshop HTML and plot presets start under `%LOCALAPPDATA%/OBDetektiv/private`. OBDetektiv creates this directory on a save that uses the default location. Paths entered by the operator and paths selected through native file dialogs follow the explicit selection.
- History deletion now creates a private pre-deletion snapshot in `backups/` next to the database. A failed backup blocks deletion. This does not constitute secure erasure: the deleted entry remains in backups. No automatic backup pruning, encryption, or periodic scheduler. Stop other instances during destructive actions; backup and deletion are separate operations and not an atomic transaction. All backup copies are private, unencrypted, may grow, and must be retained/deleted intentionally. The UI currently executes these operations synchronously.
- Optional operational log: set `OBDETEKTIV_OPERATION_LOG=1` in the shell that launches the program. Default off. Logs are local JSONL files under the OBDetektiv local application data `logs/` directory, capped at 1 MiB per UTC day. Contains time, broad operation category, process outcome and duration only, no request arguments, raw outputs, identifiers, path or exception text. Nested CLI workers can produce multiple entries; a process completing is not a positive ECU response. Logging is best effort, no automatic retention; review before sharing. Existing detailed preflight logs remain private.
- `support-info` emits a small manually shareable system summary, not logs or data. No uploads. Existing history share summary still requires review.

## What to share for support

| Output | Handling |
|---|---|
| `support-info` | Check app version, platform, architecture, mode and logging status before sharing. |
| `history share ENTRY_ID NEW_FILE` | Review the JSON file itself. It includes technical counts, category and source. The command receipt includes the destination path and can reveal the Windows account name. Keep the receipt private. Maintenance notes are rejected. |
| `history export`, reports, recordings, logs, database and backups | Keep private. These can contain full payloads or free text in clear text. Deleting a history item leaves both earlier backups and a new pre-deletion snapshot under `backups/`. |

The [Windows package privacy test](../tools/check_preview_privacy.py) exercises these CLI boundaries with synthetic data in temporary folders. It does not certify anonymity, network behavior of dependencies, file dialogs or secure deletion.

Requirements source: Microsoft documentation on SQLite online backup https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup ; implementation original. NuGet JSON inventory command: https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-package-list .
