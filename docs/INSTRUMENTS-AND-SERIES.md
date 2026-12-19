# Instruments and time-series quality (0.9.15)

In Messwert-Workbench, load an existing recording or demo; select a diagnosis profile and apply it, or select up to four metrics individually. Tiles show the selected cursor B frame, its timestamp, value quality and range statistics for the visible window. They are **not live instruments**. The existing workspace stores metric selections, zoom, cursor positions and markers. Profile application clears the old manual reference, as the primary unit may change. The profile chooser itself is not a stored preference. Applying a profile does not start a diagnosis or open hardware.

The time-series analysis uses the whole recording, regardless of chart zoom. Enter a maximum comparable sampling gap (default 5 seconds) and minimum observed exact-constant span (default 10 seconds). These are user-chosen analysis parameters, not Audi specifications. Select "Zeitreihe untersuchen". For each selected metric:

- Available/missing samples are counted separately.
- Duplicate timestamp pairs and gaps larger than the chosen bound are counted over all adjacent frames, even if a measurement is missing.
- Only adjacent finite known values with positive time difference no greater than the chosen gap are compared.
- Exact equality runs are closed on missing values, duplicate timestamps, changes or large gaps. Span is last minus first observation, not proof of continuous state. Minimum span is inclusive. At most 100 runs per metric are returned; total count retained. GUI previews first ten.
- Largest absolute observed delta (signed delta, elapsed seconds, rate) is retained, first in case of tie. No interpolation, no extrapolation, no computed outlier threshold. A zero delta is valid.

CLI (invariant decimal syntax):

```powershell
dotnet run --project src/OBDetektiv.Cli -- telemetry --demo --seconds 601 --cold --out series-demo.json
dotnet run --project src/OBDetektiv.Cli -- series-review series-demo.json 5 10 coolant rpm voltage
```

JSON includes schema, source, settings, counts, runs and delta. The UI shows summaries only; CLI can be redirected to a private file. External source labels do not establish authenticity. Fixed values can be normal, rounded or quantized, not necessarily stuck sensors. A large delta is not automatically anomalous; no vehicle-specific limits are asserted. Results are recomputed manually after metric, input or parameter changes. Series settings are not persisted yet. The implementation is bounded by the existing 3,600-frame telemetry limit. No new hardware services or packet changes.
