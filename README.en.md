# OBDetektiv

**Local vehicle diagnostics for Windows · OBD-II, trouble codes and signal comparison**

> OBDetektiv was called **AutoDiag** until December 2026. On first start, existing data from `%LocalAppData%\AutoDiag` is copied to `%LocalAppData%\OBDetektiv`; the old folder is left unchanged. Saved files in the `autodiag.*` formats still open.

[Deutsch](README.md) · [Quick start](#quick-start) · [Adapters and vehicles](#adapters-and-vehicles) · [Documentation](#documentation) · [MIT license](LICENSE)

[![Build and offline checks on Windows and Ubuntu](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml)

OBDetektiv helps you investigate intermittent vehicle faults. Compare measurements, interpret diagnostic trouble codes (DTCs) and record evidence for and against each possible cause. The diagnostic case file helps you choose the next check that could tell those causes apart.

The first use case is a **2010 Audi Q5 8R 2.0 TDI quattro** with a **GODIAG GD101**. Cruise control works on some trips and ignores the controls on others. How can you tell whether the engine control unit receives the SET command?

![OBDetektiv comparing two simulated ignition cycles. The engine control unit shows different states when SET is pressed.](docs/images/obdetektiv-signal-comparison.png)

*The signal monitor shows synthetic data. You can reproduce this example without a vehicle, adapter or driver.*

> **Development status** · Offline analysis is available. Vehicle communication is experimental. Reading cruise stalk and brake pedal signals directly from the Q5 remains unverified. OBDetektiv is free and open source. It runs locally without accounts, ads or mandatory AI or cloud services. It sends no usage data.

## Quick start

**Without an SDK** · Once a Windows preview is approved, look under [GitHub Releases](https://github.com/mburgst/OBDetektiv/releases). Under **Assets**, choose the ZIP ending in `-win-x64.zip`, select **Extract All** in Explorer and run **OBDetektiv-Start.cmd**. The launcher checks for the [.NET 10 Runtime for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0) locally. This covers the desktop and ELM327. Only 32-bit J2534 drivers need the additional x86 runtime. Continue with the cruise control example below.

### Build from source

For the desktop app, use Windows 11 and the [stable .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). This repository provides source code. The first build needs NuGet packages. [Download the source ZIP](https://github.com/mburgst/OBDetektiv/archive/refs/heads/main.zip), extract it and open PowerShell in the project directory, or clone with Git.

```powershell
git clone https://github.com/mburgst/OBDetektiv.git
cd OBDetektiv
```

Run these commands from the directory containing `OBDetektiv.slnx`.

```powershell
dotnet build OBDetektiv.slnx -c Release
dotnet run --project src/OBDetektiv.Desktop -c Release --no-build
```

### Reproduce the cruise control problem

The interface is primarily in German. The steps below use the labels you will see in the app.

1. Open **Signalvergleich** (signal comparison) in the sidebar. You can also search for **Signalmonitor** with **Ctrl+K**.
2. Select **SET fällt im Motor aus** and click **Vergleich simulieren**.
3. Compare the three samples taken before, during and after the button press.

| SET input | Ignition cycle A | Ignition cycle B |
| --- | --- | --- |
| 16 · Steering column electronics | off → **on** → off | off → **on** → off |
| 01 · Engine control unit | off → **on** → off | off → **off** → off |

In cycle B, the steering column detects SET while the engine input stays off. First check the signal definitions and the sequence of actions in both recordings. Then investigate how the command reaches the engine and what might inhibit cruise control. The comparison alone cannot establish that the stalk is faulty. [Compare your own recordings](docs/GRA-ZYKLEN.md)

### Run the same example as JSON

After building, run this command from the project directory.

```powershell
dotnet run --project src/OBDetektiv.Cli -c Release --no-build -- gra-cycle demo set
```

The CLI and desktop app share the same diagnostic core. The command opens no device. Look for `source` set to `simulation`. Of the twelve signal traces, one differs (`changed`) and eleven match (`same`). The `nextCheck` field suggests what to investigate next.

## Adapters and vehicles

**Where do I connect the GD101?** Click **OBD-Adapter verbinden** in the header. Under **Hardware → ELM327 · GD101 über USB**, select **Anschlüsse suchen** to list matching Windows ports. Discovery leaves ports closed. An adapter check and a vehicle query each require their own confirmation.

| Task | Current scope |
| --- | --- |
| [ELM327 over USB](docs/ELM327.md) | **Kennung und Spannung lesen** requests the adapter ID and supply voltage. This path does not require the J2534 DLL. |
| [Read trouble codes](docs/ELM327.md#fehlerspeicher-auslesen) | **Fehlerspeicher auslesen** on the overview opens the preparation screen. The experimental ELM327 path reads confirmed, stored emissions-related OBD-II codes via Mode 03 from responder `7E8`. Verification on the Q5 is pending. |
| [J2534 Pass-Thru](docs/FIRST-HARDWARE-TEST.md) | **Hardware → Treiberdatei offline prüfen** compares a DLL with the recorded loader check. Windows Sandbox resolved all ten inspected exports in the GD101 V2.3 image. Two earlier attempts to open the adapter timed out. |
| [Audi gateway 19, ABS 03 and steering column 16](docs/Q5-DIAGNOSEWEGE.md) | Review KWP2000 and TP 2.0 traces offline, simulate exchanges and compare [module findings](docs/GRA-MODULBEFUNDE.md). Direct requests remain disabled until each diagnostic route is verified. |

An empty Mode 03 response only covers the requested scope. Other modules may still hold codes. A timeout tells you nothing about stored codes.

### Prepare for hardware tests

If you need the [local Windows package](docs/LOCAL-PACKAGE.md), build it with `.\package-windows.ps1`. Extract the ZIP from `artifacts` into a new directory. Launch `OBDetektiv.Desktop.exe` and choose **Hardware → Worker vorab offline prüfen** to check that the bundled worker processes start. Obtain adapter drivers separately.

Read the [GD101 guide](docs/GD101-STANDTEST.md) before any real query. Work only with a stationary vehicle, stable power and one diagnostic client. Use individually confirmed read operations on verified routes. Stop if communication fails or device release is uncertain. OBDetektiv does not clear codes, change ECU coding, actuate components or flash firmware.

## Documentation

Some guides are in German. GRA is the German abbreviation for cruise control.

| Goal | Start here |
| --- | --- |
| Investigate a symptom | [Diagnostic case file](docs/DIAGNOSTIC-DOSSIER.md) · [Hypotheses and counterevidence](docs/ADAPTIVE-DIAGNOSIS.md) · [Repair comparison](docs/REPAIR-COMPARISON.md) |
| Analyze measurements | [CSV and TSV import](docs/EXTERNAL-MEASUREMENTS.md) · [Measurement workbench](docs/MEASUREMENT-WORKBENCH.md) · [Time series and triggers](docs/RECORDER-AND-TRIGGERS.md) |
| Document cruise control checks | [Stationary checks](docs/Q5-STANDPROTOKOLL.md) · [Signal capture](docs/GRA-CAPTURE.md) · [Ignition cycles](docs/GRA-ZYKLEN.md) |
| Manage vehicle data | [SQLite history](docs/HISTORY.md) · [Reference scans](docs/REFERENCE-SCANS.md) · [Backups and privacy](docs/BACKUP-AND-PRIVACY.md) |
| Follow development | [Roadmap](docs/ROADMAP.md) · [Changelog](docs/CHANGELOG.md) · [Validation log](docs/CODEX-STATUS.md) · [Earlier version notes](https://github.com/mburgst/OBDetektiv/blob/f0c2a9899eacade2897669c13da228a1b4d6646e/README.md) |

**Privacy** · Local case files, databases and exports can contain vehicle identifiers and unencrypted raw data. Store them outside the repository. Use synthetic reproductions for public bug reports. [Safety and security](SECURITY.md)

## Development and license

OBDetektiv combines an Avalonia desktop app, a JSON CLI, a shared C# diagnostic core, local SQLite history and separate Windows processes for adapter access. [CI](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml) builds and runs offline checks on Windows and Ubuntu. Hardware access targets Windows.

```powershell
dotnet run --project tests/OBDetektiv.Checks -c Release --no-build
.\validate-offline.ps1
```

The first command runs the C# regression tests after a build. The PowerShell script performs full offline validation, including a build and CLI checks. Neither requires an adapter.

[Contribute](CONTRIBUTING.md) · [Report a bug](https://github.com/mburgst/OBDetektiv/issues) · [Clean-room policy](docs/CLEAN-ROOM.md) · [Release criteria](docs/RELEASE-GATES.md)

OBDetektiv is available under the **[MIT License](LICENSE)**. Dependencies and separately obtained drivers have their own licenses. OBDetektiv is an independent project with no affiliation to Audi or GODIAG.

The preferred Windows ZIP uses a separately installed .NET runtime. See `licenses/` in the archive for the included components and [runtime comparison](docs/WINDOWS-RUNTIME-REVIEW.md) (German) for previous self-contained builds.
