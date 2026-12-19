# Offline protocol analysis (v0.9.1)

The new decoders are original source implementations of documented wire-format facts. No external diagnostic source code, OEM measurement labels, protocol specification PDFs or sample captures are distributed. All new fixtures are synthetic and use invented record bytes. No change to native J2534 or to live request scope.

## KWP2000

`kwp-offline local ID_HEX HEX` interprets a single application response to service 0x21. It checks the echoed local identifier in a positive response and keeps the remaining record opaque. `kwp-offline identity ID_HEX HEX` interprets the 0x1A response envelope; generic 0x5A does not require an echoed identification option, so a structurally positive answer is explicitly `positive-option-unverified`. In both modes negative response, pending, unrelated and malformed are distinct. Negative response cannot prove that a specific local identifier is unsupported (not echoed). No record formulas, manufacturer meanings or ECU identity are inferred. This is not K-line communication, a VAG session, or a full KWP2000 stack.

## VW TP2.0

`tp20-offline FILE` imports a deliberately narrow format: exactly one message, one direction, starting with its first data frame. One hex line per classic CAN data frame (1–8 bytes), no CAN IDs, timestamps, ACKs or other control messages. Example: `examples/tp20-synthetic.txt`. Reassembly checks the initial big-endian length, four-bit sequence continuity including wrap, final-frame flag, exact final length and bounds. `assembled` indicates only successful structural reassembly, not a valid acknowledged channel or an authenticated diagnostic reply. ACKs, retransmissions, channel setup, routing, timing, session handling and live transmission are not implemented. Captures spanning multiple messages need to be manually separated first. Pass the resulting application payload to `kwp-offline` for envelope classification.

## OBD freeze frame

`freeze-offline PID_HEX FRAME_HEX HEX` decodes exactly one application-level Mode 02 response; no transport headers, no padding, no multi-PID responses. PID 02 is the trigger DTC; zero indicates no stored frame for the supplied reply. Other accepted PIDs use the existing standard Mode 01 numeric scaling when present in Mode 02, with no assumption that a particular car supports them. Wrong PID/frame, missing bytes, negatives and pending are not measurements. A valid freeze-frame measurement stays offline/unverified, not a current reading. Different responders/times/frames are not automatically merged. No history import or live Mode 02 request was added.

## Examples (synthetic only)

```powershell
dotnet run --project src/OBDetektiv.Cli -- kwp-offline local 06 6106AABB
dotnet run --project src/OBDetektiv.Cli -- tp20-offline examples/tp20-synthetic.txt
dotnet run --project src/OBDetektiv.Cli -- freeze-offline 02 00 4202000128
dotnet run --project src/OBDetektiv.Cli -- freeze-offline 05 00 42050082
```

Avalonia: select **Protokolle** from the navigation. Enter hex identifier/PID and frame number where relevant, then paste raw application data or directional TP2 frames. Output is structured JSON, not a live diagnosis. Do not share real captures without reviewing identifiers and raw bytes.

## Sources for protocol requirements (not code)

- ISO/DIS 14230-3 draft, 1996, sections 6.6.2 and 7.1.2: https://www.internetsomething.com/kwp/KWP2000%20ISO%2014230-3.pdf (printed pp. 35, 38). Draft, not a guarantee of implementation by Audi.
- ACTIA overview of TP1.6/TP2.0 and KWP2000: https://www.ime-actia.de/en/vehicle-diagnostics/tp1-6-2-0/
- TP2.0 community protocol description, data transmission section: https://icanhack.nl/knowledge-base/diagnostics/vw-tp20/ . Reverse-engineered wire description, not a normative Volkswagen standard; no implementation repository consulted for coding.
- SAE J1979 Mode 02 response framing, publicly available protocol summary: https://phprell.github.io/obd-diag/en/technik/dienste.html . Numeric scaling reused from existing OBDetektiv code, not copied from this reference.

No new supported vehicle is asserted. Full independent provenance audit remains a release gate. All three decoders require compilation, regression execution and validation against legitimate evidence before production use.
