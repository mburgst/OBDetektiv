# OBDetektiv

**[Preview releases](https://github.com/mburgst/OBDetektiv/releases)** · [Project page](https://mburgst.github.io/projects/obdetektiv/) · [All projects](https://mburgst.github.io/)

[![Build and offline checks on Windows and Ubuntu](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml)
[![MIT](https://img.shields.io/badge/license-MIT-19766b)](LICENSE)
[![Windows 11 x64](https://img.shields.io/badge/Windows-11%20x64-1565c0)](docs/WINDOWS-PREVIEW.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-593bb0)](global.json)
[![In development](https://img.shields.io/badge/status-in%20development-916013)](docs/RELEASE-GATES.md)

**Local OBD-II diagnostics for Windows.** Why does cruise control work on some trips and fail on others? OBDetektiv compares signals across two ignition cycles, highlights the difference and explains what to check next. You can also investigate trouble codes, coolant temperature and battery voltage offline.

[Deutsch](README.de.md) · [Quick start](#quick-start) · [Demo](#reproduce-the-cruise-control-problem) · [Features](#features) · [Compatibility](#adapters-and-vehicles) · [Documentation](#documentation)

**Free and read-only.** Your data stays local. No account, ads, telemetry, mandatory cloud services or AI. Vehicle communication is experimental. Reading cruise and brake signals directly from the Audi Q5 remains unverified. The interface and most guides are in German.

## Quick start

**Try it without a car** · [Watch the short animation](docs/images/obdetektiv-demo.gif) or [jump to the signal comparison](#reproduce-the-cruise-control-problem). All example data is simulated.

**Windows download** · The preview is still unpublished. Approved builds will appear under [Releases](https://github.com/mburgst/OBDetektiv/releases). For now, you can build the app from source. [Windows preview guide](docs/WINDOWS-PREVIEW.md)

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

For faster local startup on Windows x64, run `.\start.ps1 -Prepare` once. Then open `artifacts\desktop-local\win-x64\OBDetektiv.Desktop.exe` directly. The `.\start.ps1` launcher also checks the source files and falls back to the SDK after changes. [Measure startup times](docs/DEVELOPMENT-CHECKS.md#windows-x64-startup).

![The OBDetektiv overview with four diagnostic steps and the overall picture of a simulated visit. The most urgent findings come first.](docs/images/obdetektiv-overview.png)

*Overview with simulated data. The examples run without a vehicle, adapter or driver.*

### Reproduce the cruise control problem

**Use your own observations** · Open **Tempomat → Start dokumentieren**. Save the lever position before ignition and the reported outcome for each start. **Standprotokolle vergleichen …** finds a working start and a failed start with the same lever position among up to 32 [stand logs](docs/Q5-STANDPROTOKOLL.md). To try it without a car, select **Vier Starts simulieren**.

**Guided checks** · Open **Mögliche Ursachen und Gegenbelege** to see how OBDetektiv ranks possible explanations. In the example, select **Ja** for the first question and **Nein** for the SET check. The guide flags the conflict and asks about another pair of starts. Choose **Unklar** if you have no evidence. The HTML report includes the check history.

**Resume after restarting** · Select your vehicle profile under **Tempomat** to reopen its last check. Choose an earlier comparison under **Gespeicherte Tempomatprüfungen**. The first answer saves the selected logs and check history in your private, unencrypted database and upgrades it to schema 8. [Back up the database](docs/HISTORY.md) first if you may need an older version. Simulations stay temporary.

**Recurring findings** · When you open a check, OBDetektiv uses [the age and reliability of earlier results](docs/HISTORY.md) to break ties. Expand **Mögliche Ursachen und Gegenbelege** to see the start pairs, times and evidence behind each finding. Results at least 90 days old stay visible without affecting priority.

The first use case is a **2010 Audi Q5 8R 2.0 TDI quattro** with a **GODIAG GD101**. Cruise control works on some trips and ignores the controls on others. How can you tell whether the engine control unit receives the SET command?

![OBDetektiv comparing two simulated ignition cycles. The engine control unit shows different states when SET is pressed.](docs/images/obdetektiv-signal-comparison.png)

The steps below use the labels you will see in the app.

1. Open **Tempomat** (cruise control) in the sidebar and click **Signalmonitor und Zündzyklen** (signal monitor and ignition cycles). You can also search for **Signalmonitor** with **Ctrl+K**.
2. Select **SET fällt im Motor aus** and click **Vergleich simulieren**.
3. Compare the three samples taken before, during and after the button press.
4. Select **Nur Auffälligkeiten, Lücken und Sperren** to isolate the one SET trace that differs.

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

## Features

[Visits, measurement quality and follow-up checks](docs/TERMINE-UND-NACHPRUEFUNG.md) covers profile selection, comparing cruise control cycles and using a reference drive. For a simulation, choose **Tempomat prüfen** on the overview and simulate a missing SET signal.

| Area | What you can do |
| --- | --- |
| **Trouble codes** (Fehlerspeicher) | See confirmed, pending and permanent codes in plain language with their urgency. OBDetektiv names a suitable check and prepares a text you can copy for the workshop. |
| **Vehicle data** (Fahrzeugdaten) | Review the malfunction indicator lamp, emissions self-tests, freeze frame and distance since codes were cleared in a used-car check. |
| **Live data** (Live-Daten) | Start an ELM327 recording while parked. Only a separately confirmed passive Mode 01 recording may continue while driving. The analysis covers boost pressure, air mass, fuel mixture, the electrical system and more. |
| **[Thermostat](docs/THERMOSTAT.md) and battery** | Assess warm-up and operating temperature, compare two thermostat tests and measure the voltage during engine start. |
| **Reports** (Berichte) | Visit changes are saved automatically in the local, unencrypted database. After an unexpected exit, the app offers to reopen the last active visit at startup. Use **Versionshistorie** to compare two saved versions side by side or restore an earlier one as a new revision. Recordings are automatically aligned by elapsed time. Choose UTC or stored order under **Zeitbezug**. Open **Messdetails** to filter by channel or show matched samples only. Open **Fahrmanöver und Betriebszustände** to compare similar driving segments, channel means and differences. Open **Wiederkehrende Auffälligkeiten** to review ranked causes, counterevidence and targeted checks across three or more comparable recordings. Select **Prüfplan starten** to follow a guided plan that adapts after each saved result. Each step shows a suggested outcome, the measurements behind it and any missing evidence. When data is missing, choose **Messung vorbereiten** to check a separate recording or document independent readings. The preview updates the suggestion from the new readings and explains why. Review or change the outcome before saving. For unclear or conflicting results, the plan recommends a follow-up and explains how each outcome could affect the ranking. OBDetektiv saves the time per check and available data sources under **Zeit und Messquellen** for each vehicle profile and applies them to future visits. Open **Im Profil erkannt** to see previously observed measurement sources. For equally informative checks, the plan favors channels recorded together recently and repeatedly. If readings are intermittent or the last complete sample is at least 90 days old, **Kontrollmessung empfohlen** identifies the channels to check in a fresh recording. The preview shows the change in reliability. Saving the result automatically updates the vehicle profile from an eligible control recording. For unassigned visits, the selection lasts only for the open comparison. Select **Gegenprobe öffnen** to review a check, even after completing the plan. You can include other visits for the same vehicle profile. Review the overall findings, copy a short summary or print the HTML report. |
| **Vehicle history** (Fahrzeughistorie) | Follow trouble codes, vehicle data and battery tests across visits. This includes a maintenance plan and a vehicle file. |
| **Cruise control and expert view** | [Compare signals from two ignition cycles](docs/GRA-ZYKLEN.md), [test hypotheses](docs/ADAPTIVE-DIAGNOSIS.md) and [analyze CSV files from other programs](docs/EXTERNAL-MEASUREMENTS.md). |

Trouble codes, vehicle data, live data, thermostat, battery and history each include an example that needs no car.

![The trouble code page shows four simulated codes sorted by urgency.](docs/images/obdetektiv-fault-codes.png)

*Trouble code page with four simulated codes.*

## Adapters and vehicles

**Where do I connect the GD101?** Click **OBD-Adapter verbinden** in the header. Under **Hardware → ELM327 · GD101 über USB**, select **Anschlüsse suchen** to list matching Windows ports. Discovery leaves ports closed. An adapter check and a vehicle query each require their own confirmation.

| Adapter or feature | Status | Scope |
| --- | --- | --- |
| Desktop, CLI and examples | Available offline | Analysis and simulation without an adapter or driver. |
| [ELM327 over USB](docs/ELM327.md) | Experimental | **Kennung und Spannung lesen** requests the adapter ID and supply voltage. This path does not require the J2534 DLL. |
| [Read trouble codes](docs/ELM327.md#fehlerspeicher-auslesen) | Experimental | **Fehlerspeicher auslesen** on the overview opens the preparation screen. The experimental ELM327 path reads emissions-related OBD-II codes from responder `7E8`: confirmed (Mode 03), pending (Mode 07) and permanent (Mode 0A). Verification on the Q5 is pending. |
| [Record live values](docs/ELM327.md#live-werte-aufzeichnen) | Experimental | Standard OBD values of the engine control unit over ELM327. With separate confirmation, a recording may continue while driving. Verification on the Q5 is pending. |
| [J2534 Pass-Thru](docs/FIRST-HARDWARE-TEST.md) | Open unverified | **Hardware → Treiberdatei offline prüfen** compares a DLL with the recorded loader check. Windows Sandbox resolved all ten inspected exports in the GD101 V2.3 image. Two earlier attempts to open the adapter timed out. |
| [Audi gateway 19, ABS 03 and steering column 16](docs/Q5-DIAGNOSEWEGE.md) | Offline only | Review KWP2000 and TP 2.0 traces offline, simulate exchanges and compare [module findings](docs/GRA-MODULBEFUNDE.md). Direct requests remain disabled until each diagnostic route is verified. |

An empty response only covers the requested scope. Other modules may still hold codes. A timeout tells you nothing about stored codes.

### Prepare for hardware tests

If you need the [local Windows package](docs/LOCAL-PACKAGE.md), build it with `.\package-windows.ps1`. Extract the ZIP from `artifacts` into a new directory. Launch `OBDetektiv.Desktop.exe` and choose **Hardware → Worker vorab offline prüfen** to check that the bundled worker processes start. Obtain adapter drivers separately.

Read the [GD101 guide](docs/GD101-STANDTEST.md) before any real query. Work with a stationary vehicle, stable power and one diagnostic client. The only exception is live recording over ELM327: start it while parked and do not operate anything on the road. Use individually confirmed read operations on verified routes. Stop if communication fails or device release is uncertain. OBDetektiv does not clear codes, change ECU coding, actuate components or flash firmware.

## Documentation

Some guides are in German. GRA is the German abbreviation for cruise control.

| Goal | Start here |
| --- | --- |
| Investigate a symptom | [Diagnostic case file](docs/DIAGNOSTIC-DOSSIER.md) · [Hypotheses and counterevidence](docs/ADAPTIVE-DIAGNOSIS.md) · [Repair comparison](docs/REPAIR-COMPARISON.md) |
| Analyze measurements | [CSV and TSV import](docs/EXTERNAL-MEASUREMENTS.md) · [Measurement workbench](docs/MEASUREMENT-WORKBENCH.md) · [Time series and triggers](docs/RECORDER-AND-TRIGGERS.md) |
| Test on the car | [First test on the Q5](docs/Q5-ERSTTEST.md) · [Thermostat check](docs/THERMOSTAT.md) · [Record live values](docs/ELM327.md#live-werte-aufzeichnen) |
| Document cruise control checks | [Stationary checks](docs/Q5-STANDPROTOKOLL.md) · [Signal capture](docs/GRA-CAPTURE.md) · [Ignition cycles](docs/GRA-ZYKLEN.md) |
| Manage vehicle data | [SQLite history](docs/HISTORY.md) · [Reference scans](docs/REFERENCE-SCANS.md) · [Backups and privacy](docs/BACKUP-AND-PRIVACY.md) |
| Follow development | [Roadmap](docs/ROADMAP.md) · [Changelog](docs/CHANGELOG.md) · [Validation log](docs/CODEX-STATUS.md) · [Earlier version notes](https://github.com/mburgst/OBDetektiv/blob/f0c2a9899eacade2897669c13da228a1b4d6646e/README.md) |

**Privacy** · Local case files, databases and exports can contain vehicle identifiers and unencrypted raw data. Store them outside the repository. Use synthetic reproductions for public bug reports. [Safety and security](SECURITY.md)

## Development and license

OBDetektiv combines an Avalonia desktop app, a JSON CLI, a shared C# diagnostic core, local SQLite history and separate Windows processes for adapter access. [CI](https://github.com/mburgst/OBDetektiv/actions/workflows/build.yml) builds and runs offline checks on Windows and Ubuntu. Hardware access targets Windows.

```powershell
dotnet test OBDetektiv.slnx -c Release
.\validate-offline.ps1
```

The first command runs both C# suites. The Windows script also checks CLI rejections, file handling and privacy. [Tests and coverage](docs/DEVELOPMENT-CHECKS.md) · [Manual Windows checks](docs/WINDOWS-KLICKTEST.md)

> OBDetektiv was called **AutoDiag** until December 2026. On first start, existing data from `%LocalAppData%\AutoDiag` is copied to `%LocalAppData%\OBDetektiv`; the old folder is left unchanged. Saved files in the `autodiag.*` formats still open.

[Contribute](CONTRIBUTING.md) · [Report a bug](https://github.com/mburgst/OBDetektiv/issues) · [Clean-room policy](docs/CLEAN-ROOM.md) · [Release criteria](docs/RELEASE-GATES.md)

OBDetektiv is available under the **[MIT License](LICENSE)**. Dependencies and separately obtained drivers have their own licenses. OBDetektiv is an independent project with no affiliation to Audi or GODIAG.

The preferred Windows ZIP uses a separately installed .NET runtime. See `licenses/` in the archive for the included components and [runtime comparison](docs/WINDOWS-RUNTIME-REVIEW.md) (German) for previous self-contained builds.
