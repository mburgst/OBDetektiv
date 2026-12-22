# External measurements and private workspaces (0.9.10)

Import your own authorized exports only. No proprietary database or code is read or copied. Wide CSV/TSV tables with a single header row, one measurement frame per line and an explicit mapping are supported. No vendor-specific parsers, multiline fields, thousands separators, arbitrary OEM metrics or automatic inference of ECU identifiers. Input up to 4 MiB, 3600 nonblank rows, 128 separators maximum. UTF-8 (BOM accepted; BOM-based encoding detection). Blank mapped cells become null, unmapped standard metrics become null. Malformed numeric data, invalid units or decreasing time fail the whole import. Equal timestamps remain separate rows. No interpolation or resampling.

Example (synthetic input for demonstration, not a real recording):

```powershell
dotnet run --project src/OBDetektiv.Cli -- csv-import examples/external-csv-demo.csv examples/external-csv-mapping.json external-demo.json
dotnet run --project src/OBDetektiv.Cli -- telemetry-review external-demo.json
```

The mapping explicitly specifies separator (`;`, `,`, tab), decimal separator, time header, time format (`elapsed-seconds` with an operator-provided offset-aware start, or `iso-offset` with offset in each timestamp), and 1–16 metric/header/unit bindings (the eight base values plus the extended ELM values: fuel trims, rail pressure, EGR, barometric pressure, ambient and oil temperature). Column names are matched exactly. Relative seconds must be nonnegative and at most one week. See example mapping. Native standard metric units are those in `ObdMode01.Pids`; conversion supports °F → °C, rpm → 1/min, mph → km/h, bar-absolute / mbar-absolute → kPa, mV → V, kg/h → g/s, and for the extended values °F → °C (oil, ambient), mbar/bar → kPa (barometric), MPa/kPa → bar (rail). Gauge pressure is not accepted. The `voltage` mapping refers to a comparable ECU-voltage metric only; operator must verify meaning and origin. Retain the original CSV and mapping privately for provenance; the normalized recording does not embed them. It is labelled `external-csv-unverified` throughout, not a GD101 result or independently validated vehicle identity. Example import likewise cannot establish origin.

In the Messwert-Workbench, select **CSV + Zuordnung importieren**, then the two local files. Import opens a stable snapshot; no adapter command. Save **Workspace neu speichern** to a new private JSON file. The workspace includes the complete normalized recording, selected metrics (in order), zoom, pan, cursor positions, manual reference and markers. Load it using **Workspace öffnen**; no dependency on original path. No hardware authorizations or driver details stored. CLI `workspace-review FILE` returns the same validated analysis. Files are unencrypted; review before sharing, store outside repository. Existing files are never overwritten by the new workspace or CLI CSV export; interrupted writes may leave a partial new file. No autosave.

The hypothesis manager adds separate qualitative code-topic checks for P0571/P0562 (cruise), P0125/P2181 (coolant) and P0562 (battery). A reported code supports investigating that topic only; missing or absent code is not counterevidence. Matching freeze-frame trigger codes are contextual, not a proof of chronology, common ECU identity, causal link, or failed component. Existing dossier source restrictions remain; comparison additionally requires the same primary source. No additional native operations.

## Automatic proposal (2026-12)

`CsvAutoMapping.Suggest` reads the header row and the first rows of a log from another app or logger and proposes separator, decimal separator, time column and format, and a metric and unit for each column it recognises by its name (German and English, with or without unit in brackets). It is only a proposal: the import dialog fills its fields with it and the person checks and confirms before anything is imported. Rules:

- Boost/charge-air pressure, GPS speed, set values (Soll/target), minimum/maximum/average columns and fan speeds are never taken as OBD values.
- A unit named in the header is used; a unit that cannot be converted (for example psi) leaves the column unmapped with a note. Without a unit the usual unit is assumed and marked for checking.
- Relative seconds always need a start time with offset from the person.

CLI: `csv-suggest LOG.csv` prints the proposal, `csv-suggest LOG.csv --start 2026-03-01T10:00:00+01:00` prints a complete mapping for `csv-import`. The imported recording gets the same live analysis (mixture, oil, air mass, charge pressure, thermostat) as an own recording, labelled external and unverified.
