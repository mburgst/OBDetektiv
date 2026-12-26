# Contributing

Read our [community guidelines](CODE_OF_CONDUCT.md) and [clean-room policy](docs/CLEAN-ROOM.md). Start with a synthetic reproduction. Use the stable .NET 10 SDK from the repository root.

```powershell
dotnet test OBDetektiv.slnx -c Release
```

This runs both console suites. For the full Windows checks, run `.\validate-offline.ps1`. See [development checks](docs/DEVELOPMENT-CHECKS.md) for CLI examples, reference checks and coverage. Include the commands and actual results in a pull request against `main`. Windows and Ubuntu must pass. If you change a user workflow, update both READMEs.

Contributions must keep diagnostic data provenance, include offline tests and cite documented signal definitions and ECU compatibility. Never commit proprietary ODX/ASAM, VCDS labels, manufacturer DLLs, logs from real cars, VINs, addresses, serial numbers or customer data. Share synthetic reproductions instead. No coding, adaptation, DTC clearing, actuation, security access, flashing or emission-system modifications. Do not copy competitors' code, translations, databases or assets. Hardware tests require explicit operator approval and a stationary vehicle. See [SECURITY.md](SECURITY.md) for the single exception. No remote execution or cloud dependencies by default.

## License and releases

Contributions are published under the [MIT License](LICENSE). Follow the [clean-room policy](docs/CLEAN-ROOM.md); confirm all contribution rights, source provenance and dependency notices. A release also has to pass the [release gates](docs/RELEASE-GATES.md). Build/test on Windows and Linux; test the Avalonia UI manually; verify the precise driver ABI and vehicle protocol before marking hardware support as verified. Publish only reproducible supported capabilities. No claim of affiliation with Audi, VCDS, Ross-Tech or GODIAG.
