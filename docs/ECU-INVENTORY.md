# ECU inventory and gateway evidence — 0.9.3

This is an offline inventory workbench, not a gateway scanner. It is a preparatory step toward the Q5 8R cruise diagnosis. The existing logical module candidates remain unchanged. No CAN routing table, automatic module discovery, new native read or gateway service has been introduced.

## Use

- Desktop: Steuergeräte → Manuelle Inventardaten / JSON. Use Beispieldaten to see the synthetic fixture; Leeren starts a new manual capture. Paste or edit a capture, then Auswerten; alternatively use Öffnen… for a local file, or Privat speichern… for an explicit local export. Search by address, name, protocol, part or version. Changes invalidate the previous view.
- CLI: `dotnet run --project src/OBDetektiv.Cli -- inventory-template` creates an empty JSON template on stdout.
- CLI: `dotnet run --project src/OBDetektiv.Cli -- inventory-review examples/inventory-synthetic.json` reviews a local capture.
- Keep manual evidence outside the repository. No upload or auto-save. Preserve source, original capture time and provenance; do not include VIN, serial numbers or personal details. Review before sharing.

## Capture format

`autodiag.inventory.v1`; source `manual-unverified` or `simulation`; ISO timestamp `capturedAt`, short `provenance`, array `modules`. One entry per known Q5 candidate. The GUI/CLI never use these entries to authorize live commands.

| Field | Accepted values |
|---|---|
| address | exact candidate logical address, e.g. 01 or 16; not a CAN ID |
| gatewayStatus | unknown, reported-present, reported-absent |
| protocol | unknown, uds, kwp2000 |
| identityStatus | not-tested, no-response, negative, response |
| partReply / softwareReply / versionReply | optional single positive UDS application payloads for existing F187 / F188 / F189 fields; no headers; only when protocol=uds and identityStatus=response |

Non-ASCII records remain unknown as text, not guessed. A response may be incomplete as a fingerprint. KWP identity raw records are not imported by this schema; use the existing offline KWP decoder separately. Negative and no-response statuses are externally reported labels, not independently verified. An omitted module is unknown, not absent. Contradictions (e.g. reported absent with an identity response) remain visible and are excluded from the identity-candidate count. A manual source becomes `offline-unverified` in the output, including when its content resembles real ECU data.

Implementation is based on the project's existing documented identity read operations and logical candidate catalog, not on copied competitor code, routing tables or data files. See PROTOCOLS.md and CLEAN-ROOM.md. For the navigation layout, the public Avalonia API documents `TabStripPlacement=Left`: https://docs.avaloniaui.net/docs/how-to/tabcontrol-how-to (API usage only; original XAML). Native dialogs use the public Avalonia 11 storage provider API documented at https://v11.docs.avaloniaui.net/docs/concepts/services/storage-provider/ . No new dependencies.

## Still required

Local build and smoke test, installed GD101 verification, approved stationary standard-route tests, actual evidence of the Q5 engine and steering ECU identity and gateway protocol, independently documented mappings, then separately reviewed real GRA acquisition. No guessed route or DID enumeration.
