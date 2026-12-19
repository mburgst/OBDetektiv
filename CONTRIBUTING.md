# Contributing (before public release)

Build using .NET 10; run `dotnet build OBDetektiv.slnx` and `dotnet run --project tests/OBDetektiv.Checks`. Contributions must keep diagnostic data provenance, include offline tests and cite documented signal definitions and ECU compatibility. Never commit proprietary ODX/ASAM, VCDS labels, manufacturer DLLs, logs from real cars, VINs, addresses, serial numbers or customer data. Share synthetic reproductions instead. No coding, adaptation, DTC clearing, actuation, security access, flashing or emission-system modifications. Do not copy competitors' code, translations, databases or assets. Hardware tests require explicit operator approval and a stationary vehicle. No remote execution or cloud dependencies by default.

## Release gate

MIT is selected. Follow `docs/CLEAN-ROOM.md`; confirm all contribution rights, source provenance and dependency notices before publishing. Build/test on Windows and Linux; test the Avalonia UI manually; verify the precise driver ABI and vehicle protocol before marking hardware support as verified. Publish only reproducible supported capabilities. No claim of affiliation with Audi, VCDS, Ross-Tech or GODIAG.
