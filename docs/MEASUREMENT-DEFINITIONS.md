# Local signal definitions (v1, offline only)

See `examples/definitions-demo.json`. It is an original synthetic fixture, not an OEM address map, and its bytes are not intended for transmission. The schema contains `schema: autodiag.definitions.v1` and 1–256 `signals`.

| Field | Semantics |
|---|---|
| id, label, unit | Unique signal identifier, human label and physical unit |
| ecu | Exact module, partNumber, softwareVersion, protocol (`synthetic`, `uds`, `kwp2000`) |
| responsePrefixHex | Expected reassembled application response prefix. UDS requires 62 followed by DID; this is a matching rule, not a send operation. |
| payloadBytes | Exact full payload length, 1–4095 |
| offset, width | Zero-based byte offset from start of full payload, width 1–4, entirely after prefix |
| byteOrder, signed | `big` or `little`, two's-complement if signed |
| factor, bias | Physical = decoded integer × factor + bias; finite, nonzero factor |
| bit | Optional bit position (0 = least significant bit of assembled integer); requires unsigned, factor 1, bias 0 |
| provenance | Original source/observation description; no copied proprietary definitions |
| validation | `synthetic` or `unverified`; no verified/live status in v1 |

Unknown JSON properties, duplicate IDs and invalid field ranges are rejected. Fingerprints compare exact strings. A mismatched ECU, prefix or length produces a missing value with a reason; this is not a negative switch result. Unverified definitions cannot become verified by decoding successfully. No OEM definitions or license-restricted datasets are bundled. Never send these bytes to a vehicle. Real definition promotion requires independently obtained and documented evidence, validation and a separate reviewed live layer. No KWP2000 transport is implemented merely because the format can describe its payloads.

## Comparison from a historical dossier reference

In **Diagnoseakte → Messwertplan**, enter the path of a local catalogue and choose **Katalog abgleichen**. The case needs a historical module reference. The comparison uses the symptoms and applicability already recorded in the case. For each relevant module it shows the reported identity and distinguishes a missing or incomplete identity, a contradiction in the reference, an absent module profile, a different fingerprint and an exact unverified match. All four identity fields must match exactly. A contradictory report is ineligible for matching even if the remaining fields agree. Synthetic profiles are counted separately and excluded.

Candidate descriptions show ID, label, unit, declared validation and provenance. The preview and HTML report carry the case revision, historic reference time and a SHA-256 fingerprint of the normalized catalogue. The fingerprint identifies the input content for reproducibility. The case file itself stays unchanged. Changing the path or reopening the case clears the preview. An exact match does not establish that a definition contains the GRA signal in question. The measurement plan still requires independently supported identities, definitions and routes for real work.

```powershell
dotnet run --project src/OBDetektiv.Cli -- dossier definition-match CASE CATALOG
dotnet run --project src/OBDetektiv.Cli -- acquisition-plan CASE CATALOG
dotnet run --project src/OBDetektiv.Cli -- dossier html CASE NEW_HTML CATALOG
```

The catalogue is optional for general acquisition review and HTML export. Comparison output includes descriptive fields from the chosen local file. Review provenance text for private information before sharing the report.

## Trace schema
`autodiag.uds-trace.v1`, `operation` (`part`, `software`, `version`, `faults`), `replies` (up to 64 objects with nondecreasing `elapsedMs` and `hex` application payloads). The evaluator never sleeps or calls hardware; elapsed times model receipt relative to the request. Stops at first matching final response, invalid reply, deadline or pending limit; unrelated responses retained. Traces are always offline-unverified, even for the demo. This is not a generic CAN log parser. Imported data may contain sensitive ECU information: keep private files outside the repository. No upload or telemetry.
