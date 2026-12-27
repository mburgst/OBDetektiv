# Roadmap

## Nach v0.9.26 — aktive Prioritäten

- **Testabdeckung** · Die [Offline-Prüfungen](DEVELOPMENT-CHECKS.md) decken auch verspätete Dialogereignisse, ausstehende Prozessantworten, Messlücken, defekte lokale Verläufe und die Trennung von Terminen und Fahrzeugprofilen ab. Bei wiederkehrenden Auffälligkeiten prüfen sie zeitliche Überschneidungen, Gegenbefunde und geänderte Messbedingungen. Die lokale Coverlet-Datei `coverage.json` ordnet offene Verzweigungen einzelnen Methoden zu. Noch offen sind unter anderem Fehler beim nativen Fensterstart und Abbrüche der Gateway-Simulation. Native Treiberfreigabe und tatsächliches Fahrzeugverhalten bleiben eigene Abnahmeschritte.

- **Offline umgesetzt** aus der [Codeprüfung](REVIEW-2026-12-26.md). [Termine und adaptive Nachprüfung](TERMINE-UND-NACHPRUEFUNG.md) mit automatischer lokaler Speicherung geänderter Termine, einer Versionshistorie mit Vorschau, Vergleich zweier Stände einschließlich automatischer zeitlicher Zuordnung von Messreihen, Filter und Seitenwahl sowie Wiederherstellung als neuem Stand, Prüfung beim Schließen und einem Wiederherstellungsangebot nach unerwartetem Programmende, getrennter Einwilligung, profilbezogenen Verläufen, gemeinsam genutzten Auswertungen, Intervallverbrauch, Messqualität, Gegenbefunden, Betriebsbedingungen und Zyklusserien.
- **Fahrmanöver und Betriebszustände** · Die Versionshistorie und die CLI erkennen vergleichbare Abschnitte und bewerten Abweichungen anhand von Mittelwert und Median. [Wiederkehrende Auffälligkeiten](TERMINE-UND-NACHPRUEFUNG.md#wiederkehrende-auffälligkeiten) liefern [priorisierte Ursachen und gezielte Prüfschritte](TERMINE-UND-NACHPRUEFUNG.md#ursachen-nach-plausibilität-prüfen) für einen Termin oder ein Fahrzeugprofil. [Manuelle Prüfergebnisse](TERMINE-UND-NACHPRUEFUNG.md#prüfergebnisse-erfassen-und-rangfolge-aktualisieren) aktualisieren die Rangfolge für genau diesen Vergleich und bestimmen den [nächsten Prüfschritt](TERMINE-UND-NACHPRUEFUNG.md#nächster-prüfschritt). Der [geführte Prüfplan](TERMINE-UND-NACHPRUEFUNG.md#geführter-prüfplan) wertet je Schritt die zugeordneten Messwerte aus, [schlägt ein Ergebnis vor](TERMINE-UND-NACHPRUEFUNG.md#messwerte-im-prüfplan) und lässt sich anhand gespeicherter Ergebnisse fortsetzen. Als Nächstes die [Zuordnung](TERMINE-UND-NACHPRUEFUNG.md#fahrmanöver-und-betriebszustände-vergleichen) und die [Vergleichsschwellen](TERMINE-UND-NACHPRUEFUNG.md#auffällige-unterschiede-einordnen) an unabhängig markierten privaten Aufnahmen prüfen. Dabei den Einfluss einer ungewöhnlichen Referenz, kurzer Lastwechsel und wechselnder Abtastraten dokumentieren.
- **Nächste Abnahme** an privaten Referenzaufnahmen prüfen, wie viele Druckpaare mit echten Einzelzeiten tatsächlich nutzbar sind. Vor einer Änderung der strengen Zeitgrenze die konkrete Messfrage und die beobachteten Abstände dokumentieren. Eine belastbare GRA-Aussage setzt unabhängig belegte Identitäten, Definitionen und Bedienphasen voraus. Freigabe für echte Hardware vorher einholen.

- **Qualitätssicherung** · Die [Prüfanleitung](DEVELOPMENT-CHECKS.md) verbindet beide C#-Programme, CLI-Beispiele, Windows-Prüfungen und Abdeckung. Die [lokale Messung](CODEX-STATUS.md) erfasst jetzt auch die CLI separat und die Neustarts der Terminverwaltung. Unter Windows x64 steht ein [lokaler ReadyToRun-Build](DEVELOPMENT-CHECKS.md#windows-x64-startup) bereit. Direktstart mit leerem Profil, Beispieldaten und Wiederherstellungshinweis unter fünf Sekunden gemessen. Als Nächstes den Start mit großer Historie, die vollständige Wiederherstellung und den ersten Aufruf großer Seiten separat messen. Weitere Tests für Datei- und Abbruchfehler sowie alternative Bedienfolgen priorisieren.

- **Windows-Vorschau** · [Preview 7](WINDOWS-PREVIEW-7-REVIEW.md) liegt als unveröffentlichter Entwurf vor. In isolierten Windows-Umgebungen bestanden fünf Laufzeitkonfigurationen sowie der Desktoptest mit installierten Laufzeiten, Sicherung und Wiederherstellung. Die neueren lokalen Korrekturen gehören nicht zum ZIP. Als Nächstes folgt die manuelle [Windows-Abnahme](WINDOWS-KLICKTEST.md) des konkreten Pakets. [NuGet-Aktualität](../tools/check-nuget.ps1), Paketinhalt, native Komponenten und Offline-Abläufe vor jedem Kandidaten erneut prüfen. Unabhängige Lizenzprüfung, manuelle Abnahme, Hardwarebelege und [Freigabekriterien](RELEASE-GATES.md) bleiben offen. [Preview 4](WINDOWS-RUNTIME-REVIEW.md) mit eingebetteter Laufzeit bleibt zurückgestellt. Veröffentlichung nur mit ausdrücklicher Freigabe.

- **GD101 nativ** · Alle zehn Ziele am echten V2.3-Abbild im isolierten Gast geprüft und im [Dateiabgleich](Q5-DIAGNOSEWEGE.md) berücksichtigt. Nächster praktischer Nachweis ist eine ausdrücklich freigegebene Geräteprobe mit Version, Versorgung und bestätigtem Abschluss. Bei erneutem Timeout dort stoppen. Roh-CAN und die einmalige Identifikation am belegten Audi-Kanal separat qualifizieren.

- **Gateway 19** · [Zwei Fremdspuren](Q5-DIAGNOSEWEGE.md) mit gleichem Aufbau, unterschiedlichen ersten Diensten und abweichenden Teilenummern ausgewertet. Überwachte Einzelanfrage mit 1A 9B im Testprozess simuliert. Nächster Schritt ist der Abgleich mit einem belegten Audi-J533-Kanal einschließlich erster Anfrage, Antwort und Abschluss. Für die Standardsitzung ist auch der Zustand vor dem Aufbau relevant. Keine Freigabe aus der Übereinstimmung der beiden VW-Ziele ableiten.

- **TP-Ziele 19, 03 und 16** · [Vergleichsmitschnitte](Q5-DIAGNOSEWEGE.md), lokaler Aufbauabgleich und [J2534-Aufrufsimulation](DRIVER-LIFECYCLE.md) vorhanden. Nächster Nachweis ist ein unabhängiger Mitschnitt eines passenden Audi-J533 mit konkreter TP-Adresse und erstem Identitätsdienst. Die Paare aus einem fremden Gateway bleiben Hypothesen. Keine automatische Ableitung von Verbau oder ausführbaren Routen.

- **Erstidentifikation ohne Pflichtreferenzprogramm** · [KWP2000 über TP 2.0](Q5-DIAGNOSEWEGE.md) für 19, 03 und 16 offline geprüft. Zuerst für 19 die TP-Zielnummer und lesbare Identitätsoption in der Standardsitzung belegen. Das konkrete GD101-Verhalten bei J2534-CAN, Filterwechsel und Abschluss separat mit Freigabe prüfen. Erst dann überwachte Einzelabfrage mit eigener Freigabe im Stand. 03 und 16 getrennt qualifizieren. Bei 03 fehlt auch der Protokollnachweis für Variante M. Fehlerabfrage und Verbauliste bleiben getrennte Aufgaben.

- Die [direkte UDS-Abfrage im Offline-Test](GRA-MODULBEFUNDE.md) prüft 03 und 16 einzeln mit virtueller Gegenstelle und normalisierten CAN-Aufzeichnungen. Nächster Nachweis ist eine unabhängig zugeordnete Aufnahme mit tatsächlichem Verbau, Protokoll, Identität und Diagnoseweg. KWP2000 getrennt behandeln. Keine Übernahme der Testkennungen in den Live-Pfad.

- [GRA-Modulbefunde](GRA-MODULBEFUNDE.md) für 03 und 16 offline verfügbar. Für den Q5 zuerst Verbau und Identitäten einschließlich Gateway 19 dokumentieren. Pro Modul die tatsächliche Diagnoseverbindung, den lesenden Dienst und die Eignung des GD101 nachweisen. Erst nach separater Freigabe am stehenden Fahrzeug prüfen. Fehlerspeicher und tatsächliche Schalterzustände getrennt bewerten.

- [ELM327-Fehlerspeicher](ELM327.md) über die Übersicht und den Reiter Fehlerspeicher. Nächster Nachweis nach separater Freigabe am stehenden Q5 mit stabiler Versorgung. Bestätigung der Adaptereinstellungen, PID 00, zweite Spannungsprobe, Mode 03 und Portabschluss im privaten Protokoll prüfen. Bei einem Stopp die konkrete Phase auswerten. Kein automatischer Wechsel zu einer anderen Adresse oder zu J2534.

- [GD101 direkt öffnen](ELM327.md) über die neue Schaltfläche in der Kopfleiste. Beim nächsten einzeln freigegebenen Standtest die tatsächliche USB-Auswahl, Anzeige der Adapterantwort und bestätigtes Schließen prüfen. Die Live-Erfassung von Hebel und Bremse bleibt offen.

- [Standprotokoll](Q5-STANDPROTOKOLL.md) ordnet Abbrüche nach Prüfbedarf. Der [Signalvergleich](GRA-ZYKLEN.md) zeigt Auffälligkeiten im Ausfallzyklus und Gegenbefunde getrennt. Beim nächsten Termin die aktuelle Versorgung separat klären und pro Start Hebelstellung, tatsächlich bekannte Funktion und eventuellen Abbruch dokumentieren. Für die spätere Signalprüfung fehlen weiterhin bestätigte Kennungen, Routen und unabhängige Definitionen.

- [ELM327-Einzelbefund](ELM327.md) mit Offline-Prüfung, privatem Prüfblatt und Übernahme in die Standdokumentation. Beim nächsten ausdrücklich genehmigten Versuch zuerst die Originalantwort sichern. Wenn keine gültige Spannung vorliegt oder das Schließen ungeklärt bleibt, die erfassten Phasen getrennt beurteilen. Kein automatischer Wechsel zu J2534.

- [Worker-Startprüfung](GD101-STANDTEST.md) für beide Verbindungswege und Sperre bei einem Stopp in der aktuellen Messreihe. Für den nächsten Termin Statusprüfung, Adapterantwort und Kommunikation mit dem Fahrzeug getrennt dokumentieren. Eine messbare Startverzögerung allein erklärt keinen vom Treiber gemeldeten Fehler.

- Das optionale J2534-Probenjournal und die direkte Übernahme einer Spannungsreihe sind offline umgesetzt. Beim nächsten separat freigegebenen Versuch den Originalfehler neben der letzten dokumentierten Phase aufbewahren. Bei fehlendem Abschluss keine Treiberlaufzeit oder Ursache unterstellen. Aus dem Standprotokoll lässt sich später gezielt eine Gegenprobe für denselben Q5 auswählen.

- [Digitales Standprotokoll](Q5-STANDPROTOKOLL.md) und [leeres Druckblatt](Q5-STANDPROTOKOLL.html) ergänzen die Auswertung von Spannungsreihen und GRA-Zyklen. Die manuelle Zuordnung zu lokaler Profil-ID und Zündzyklus wird auf Widersprüche geprüft. Die physische Fahrzeugidentität bleibt offen. Als Nächstes nach Freigabe den tatsächlichen Versorgungs- und Adapterbefund dokumentieren. Keine automatische Verknüpfung über Uhrzeit oder ähnliche Werte.

- [GD101-Standtest](GD101-STANDTEST.md) mit geführter Freigabe, Treiberbindung, Spannungsreihe und Motorvorschau offline umgesetzt. Die Kombination aus GD101, Treiber und Q5 bleibt nach gesonderter Freigabe praktisch zu validieren. Die beiden bisherigen Timeouts kamen vom Treiber beim Öffnen. Keine automatischen Wiederholungen. Bei Erfolg die einzelne Probe und die Rückkehr aus dem Treiber prüfen, erst danach über den nächsten Zugriff entscheiden.
- [Signalmonitor und Zündzyklen](GRA-ZYKLEN.md) unterstützen eine oder zwei getrennte [GRA-Aufnahmen](GRA-CAPTURE.md) offline. Nächster fachlicher Schritt ist der Abgleich der tatsächlichen Motoridentität mit unabhängig belegten Signaldefinitionen. Für die spätere Gegenprobe zwei getrennte Standaufnahmen mit unterschiedlicher gemeldeter Funktion und denselben Bedienphasen sichern.

- [Steuergeräteidentifikation und GRA-Aufnahme](GRA-CAPTURE.md) sind in Desktop und CLI offline auswertbar. Als Nächstes stehen stabile Versorgung und eine getrennt freigegebene Adapterprüfung an. Erst nach belastbarer Routenklärung und eigener Freigabe die Identität von 01 erheben. Mit genau passendem, unabhängig belegtem Messwertprofil zunächst beide Bremskanäle und den Hauptschalter prüfen, dann SET und weitere Hebelfunktionen. Bei sporadischen Ausfällen getrennte Aufnahmen aus unterschiedlichen Zündzyklen vergleichen.

- [ELM327 über USB](ELM327.md) ergänzt den J2534-Weg in Desktop und CLI. Anschlussauswahl, Kennung und Spannungsanzeige wurden mit synthetischen Daten geprüft. Die getrennten seriellen Einzeltests vor der Integration ergaben `ELM327 v1.3a` und 11,79 V. Die integrierte Erkennung und Einzelprobe am GD101 benötigen noch eine eigene Freigabe und Validierung. Vor Fahrzeugabfragen die Versorgung prüfen. Der externe J1979-Tester zeigt eine ISO15765-Antwort. Die OBDetektiv-Route und die beiden J2534-Timeouts bleiben ungeklärt. [Befund und Grenzen](CODEX-STATUS.md)

- Windows-Offline-Baseline ausgeführt. Release-Build der vollständigen Solution, C#-Suite, Offline-CLI und die zentralen Avalonia-Abläufe auf Mindestgröße wurden praktisch geprüft. Prüfumfang und offene UI-Szenarien stehen im [Entwicklungsstand](CODEX-STATUS.md).
- Die geführte GRA-Erfassung unterstützt die gezielte Auswahl offener Schritte, UTC-Eingabezeiten und ausdrücklich gemeldete Nichtunterstützung. Standprüfungen bleiben an die ursprüngliche Aktenrevision gebunden. Diagnoseakten können ausdrücklich einer stabilen lokalen SQLite-Profil-ID zugeordnet werden. Die physische Fahrzeugidentität erfordert unabhängige Evidenz.
- Unabhängige Referenzaufnahmen lassen sich ausdrücklich demselben lokalen Profil zuordnen. In der Fahrzeughistorie sind ein symptombezogener Plan aus einer Aufnahme und ein zeitlicher Vergleich bei gleichem Werkzeug, Kontext und gleicher Provenienz verfügbar. Der Ablauf verwendet die dokumentierte Originalzeit und bindet keine Live-Routen.
- Eine manuelle Diagnoseakte kann einen historischen Referenzstand desselben Profils festhalten. Der Prüfplan weist widersprüchliche Modulbefunde sowie vollständige, unvollständige und fehlende gemeldete Identitäten aus. Die noch offene Messwertdefinition wird dadurch nicht ersetzt.
- Der Akteneditor und die CLI prüfen manuelle Signalkorrekturen vor der Übernahme. Bekannte Phasen und unveränderte digitale Aufnahmen bleiben erhalten. Die Vorschau zeigt ersetzte Aufnahmen und einen ausdrücklich gewählten Getriebekontext.
- Der Messwertplan gleicht die historischen ECU-Angaben mit einem ausgewählten lokalen Definitionskatalog ab. Exakte unbestätigte Profile, abweichende Fingerabdrücke und fehlende Identitäten sind unterscheidbar. Die reale GRA-Messwertdefinition bleibt ein eigener Nachweis.
- Der GRA-Nachprüfplan verknüpft zwei Aktenstände, separat dokumentierte Standbedingungen und die markierten Signalphasen. Er priorisiert klärungsbedürftige Bedingungen, auffällige Beobachtungen und die eigenständige Wiederholung. Die Freigabe und der Sperrgrund bleiben als eigener Prüfpunkt sichtbar.
- Die GD101-Vorbereitung kann eine DLL vor der Installation auf Architektur, SHA-256 und deklarierte Probe-Exporte prüfen. Fehlende Pflichtnamen sperren die Adapterprobe vor dem Laden des Treibers. Die lokale Build-Probe lässt sich ohne Registry-Suche ausführen.
- Der erste Adapterbefund lässt sich privat erfassen und offline auswerten. API- und Spannungsstatus, fehlende oder abgebrochene Worker-Phasen und die Zuordnung zum optionalen Journal sind sichtbar.
- Die Adapterprobe lässt sich mit synthetischen Antworten durchspielen. Die Trockenübung prüft dieselbe Phasenfolge einschließlich Fehlern beim Öffnen, Lesen und Schließen. Die native GD101-Bindung steht als eigener Test aus.
- Die Desktop-Vorbereitung bindet die erste Adapterprobe an die statisch geprüfte registrierte DLL. Ein Wechsel von Treiber oder Worker-Pfad setzt die Vorbereitung und Zustimmung zurück. CLI und Desktop können dieselbe vorab geprüfte Datei anhand ihres Fingerabdrucks nachverfolgen.
- Ein privates portables x64-Windows-Paket wurde auf dem Entwicklungsrechner entpackt und gestartet. Die mitgelieferten x86- und x64-Worker haben Offline-Status, virtuelles Adapterlabor und SQLite durchlaufen. Tests auf einem sauber installierten Windows und am GD101 stehen aus.
- Reale GRA-Diagnose nach Freigabe und in einzelnen stationären Schritten vorbereiten. Adapterprobe, Standard-OBD und unabhängige ECU-Identifikation gehen verifizierten OEM-Routen und Messwertdefinitionen voraus. Hardware- und Veröffentlichungsgates bleiben offen.

## 0.1 — delivered as source, awaiting local build
- Avalonia overview, modules, guided cruise, synthetic faults, driver discovery, JSON reports.
- Four demo cases, one-step and full-run CLI, simple static report replay.
- Minimal J2534 04.04 version probe, explicit user confirmation, matching bitness.

## 0.2 — delivered as source; bench validation pending
- Delivered: bounded worker, adapter voltage, experimental Mode-01 snapshot, telemetry UI, replay and CSV, structured hypothesis output. Pending: build, smoke-test, native API mocks, GD101 bench validation.
- Define `IDiagnosticTransport` and read-service allowlist, separate protocol implementations and mock tests. Confirm actual Q5 engine code, ECU identifiers, transmission, installed modules.

## 0.3 — real stationary cruise diagnostic
- Confirm transport and gateway routing from documentation and ECU identification. Read-only DTCs from supported modules, decoded with documented definitions.
- Identify validated signal definitions for on/off, SET, RESUME, CANCEL, +/- (where separately available), brake and clutch if applicable. Compare idle and actuated samples; support polarity, timestamps, quality, unknowns. No assumed values from Ross-Tech generic group numbers.
- Compare Lenksäule and motor ECU where available. Check inhibition conditions, not just individual switch transitions. Report possible causes and verification steps, never an automatic parts replacement.

## 0.4 — other diagnostics
- Extend v0.2 simulated plotting and recording to validated continuous live readings, SQLite, HTML export, and actual-time replay. Cooling/temperature, battery, engine sensors; extend only with verified data definitions.
- For any future road-data recording: configure while stationary; driver must not operate software while driving; separate approved passive workflow, not implemented in this version.

## 0.4.0 checkpoint (source only)
- Delivered: MIT/Clean-room policy, typed UDS allowlist and evidence classification, offline UDS GUI/CLI, candidate module catalog, experimental fixed-engine-route UDS read and preflight, stricter J2534 envelope handling. No verified live VAG diagnosis.
- Next hardware-independent tasks: explicit transport interface and mock timing harness, ECU-definition registry with source/version/quality, offline trace import and replay, independent KWP2000 and TP2.0 requirements. Keep route bindings disabled until proven.
- First real hardware gate: compile and run checks; validate installed GD101 DLL architecture, version, power and ISO15765 envelope on a parked vehicle after explicit approval. Confirm motor code, gearbox, ECU identity and gateway protocol; then implement actual GRA signal definitions. Do not equate 7E0/7E8 with VAG logical 01 without evidence.
- Later: SQLite/local history, richer plots and reports, adaptive plans; public release only after build, UI and hardware checks, license/provenance/dependency and privacy audit.

## 0.5.0 checkpoint (source only)
- Delivered: strict offline signal definition catalog and decoder, ECU identity matching, synthetic examples, typed offline UDS trace harness with response classifications and bounds, two synchronized plots with independent scales, three presets, user-saved preset file, comparison statistics and CLI/CI fixtures. Hardware transport unchanged. No real GRA mappings or verified scan.
- Next (0.6): local vehicle profiles, session/history store (prefer SQLite with reviewed permissive dependency), chronological DTC evidence, before/after measurement comparison with explicit source separation, portable export/import and privacy-safe support bundles. Keep storage outside repository. Do not claim DTC disappearance from a failed read.
- Parallel hardware gate remains priority: build + checks, GUI smoke test, GD101 version/voltage, standard OBD in confirmed stationary workflow; identify exact ECU/gearbox and gateway protocol. KWP2000/TP2.0 requirements review, verified routing and native transport abstraction still open. No speculative OEM requests.
- 0.7: adaptive deterministic diagnosis rules and optional Codex control, based only on available evidence. 1.0: independent provenance/dependency audit, reproducible builds, tested hardware compatibility, privacy review, owner-approved GitHub publication.

## 0.6.0 checkpoint (source only)
- Delivered: independent SQLite history module, explicit manual profiles, local chronological entries, demo/OBD separation, mode-03 capture time and positive-response validation, descriptive before/after comparison, manual maintenance notes, private single-payload export/import, allowlisted support summary, CLI and history tab. Schema tested separately with Python SQLite; C# integration not run here.
- Not delivered: full backup/restore UI, encrypted storage, editing/paging/async history UI, independently authenticated vehicle identity, OEM DTC history or verified OEM measurement acquisition. Native diagnostic request code unchanged.
- Next 0.7: adaptive evidence-based workflow for GRA and coolant/battery, typed next-step suggestions and Codex offline orchestration; no automatic native query execution. Build and actual GD101 gate remain highest priority. Only after exact ECU fingerprint and verified route/definitions may the GRA acquisition layer proceed.

## 0.7.0 checkpoint (source only)
- Delivered: offline typed evidence/next-step engine, GRA signal-origin/transfer/pedal checks and gearbox applicability, separate GRA demo, coolant and battery coverage/context, historical single-entry review (including positive standard DTC), Avalonia tab and JSON CLI. Rules prioritize evidence gathering and verification, not probabilities or replacement instructions. No autonomous vehicle queries, no cross-session merge. Tests added, not run without SDK.
- Next 0.8: prioritize a real local build, regression suite and UI smoke tests; GD101 driver/ABI and bench validation, then documented ECU route/identity and exact GRA definitions. No speculative gateway requests, KWP/TP2 still open. Improve reproducible hardware handoff and explicit capture gates.
- 0.9: reliability, installer, license/SBOM/provenance and privacy review, backup/restore. 1.0: owner-approved publication after verified hardware scope. Keep MIT and upstream permanently free.

## 0.8.0 checkpoint (source only)
- Delivered: offline PE inspection and SHA-256, single standard PID-00 route test with explicit outcome, GUI prerequisite gate, stricter native read handling and Windows build/worker preflight script. No new OEM service or route. Offline decoder and tests added.
- Still pending: .NET compilation and all C# tests, UI smoke test, vendor ABI validation and real GD101 evidence. Do not treat 0.8 as completed hardware validation. No real GRA signals, VAG gateway, KWP2000 or TP2.0.
- Next: use FIRST-HARDWARE-TEST.md locally, resolve build issues first. Review each observed response before extending. In parallel, quality work (backups, release packaging, privacy, dependency/license/SBOM) may proceed without hardware. Public release only after verified scope and owner approval.

## 0.9.0 checkpoint (source only)
- Delivered: local SQLite backup/structural verification/restore into new file, pre-delete backup, opt-in worker operation metadata, allowlisted support info, local portable packaging script and dependency inventory command. Release gate checklist. No new ECU requests.
- Pending: build/tests, package execution, GUI smoke tests, full SBOM/license audit, installer, translations, periodic backup/retention, GD101 bench and actual ECU route/measurement validation. Prioritize actual GRA diagnosis next; 1.0 is blocked until verified scope and owner approval.

## 0.9.1 checkpoint (source only)
- Delivered: offline KWP local/identity response classification, one-message TP2 directional data-frame reassembly, Mode 02 single-response freeze-frame decoder, GUI tab, CLI, synthetic fixtures and additional CI commands. No new native requests or verified VAG routes. See LEGACY-PROTOCOLS.md.
- P0 remains: successful build and C# checks on Windows, GD101 bench test and standard engine response evidence, exact Q5 engine/transmission and ECU identity. See FIRST-HARDWARE-TEST.md and Q5-EVIDENCE.md.
- Next: use actual evidence to identify documented gateway/ECU route and safe read services; design TP2 control/ACK/timing using independently verified requirements only if needed. Implement GRA acquisition once exact route/definitions are supported. No speculative OEM scan. Release remains blocked.

## 0.9.2 checkpoint (source only)
- Delivered: bounded host-side PID 00 event timeline in existing experimental route result, GUI private export and offline analysis, narrow scripted offline transport contract, validation and CI fixtures. No additional ECU requests. Native instrumentation still untested; no complete timeline on driver exceptions or watchdog termination.
- P0: run local .NET build/Checks and UI smoke test, confirm GD101 and existing route evidence. Next 0.9.3: establish documented ECU identities and gateway route evidence; only extend real queries after independently verified requirements. General native transport abstraction, gateway scanner, GRA definition/measurement acquisition and TP2 live state machine remain open. No speculative OEM address scanning. Release blocked.

## 0.9.3 checkpoint (source only)
- Delivered: manual ECU/gateway evidence inventory (no live gateway scan), strict single-DID identity field validation, offline search and evidence labels, CLI template/review, single left tab navigation, dashboard shortcuts, hardware busy controls, fewer repeated telemetry allocations and one-pass descriptive statistics. New offline regression fixtures. No added ECU requests or dependencies.
- P0: build and run C# checks; validate GUI at 900×650 and with Windows display scaling; GD101 and actual route/protocol evidence. The inventory cannot confer transport permission. Actual OEM routing, live GRA measurement acquisition and native TP2 channel handling remain open. Next: use observed hardware evidence; improve guided capture and import/export ergonomics, then packaging/localization and independent license/provenance audit.

## 0.9.4 checkpoint (source only)
- Delivered: manual digital signal capture, ordered phase markers, explicit unknowns and non-applicable pedal channel, sample chart with zoom/pan, JSON import/export, CLI review/demo and regression fixtures; numeric telemetry drawing allocation reductions. No new dependencies or native requests.
- Not delivered: live GRA signal acquisition, verified OEM definitions, gateway/TP2 native transport, continuous capture. Actual SDK/build/test, GUI and GD101 validation still P0. Next: local build/hardware evidence, improved localization/settings, fault search, scalable charts and portable package checks. No publication before license/dependency/provenance audit and owner approval.

## 0.9.5 checkpoint (source only)
- Delivered: local explicit-save UI preferences, three theme variants, German/English shell and dashboard, configurable dashboard shortcut groups, window size persistence, global hardware busy notice, separate experimental Mode-03 and synthetic fault views, search and count, more targeted preference notifications. No new native requests or package dependencies. Full detail-page localization, arbitrary widget arrangement and auto-save remain open.
- P0: build, C# Checks and desktop smoke test on Windows; GD101 and actual Q5 communication/identity. Next offline 0.9.6: multiple synchronized numeric plots, zoom, cursor and event annotations; then reports and release prerequisites. Hardware work must be based on verified evidence, no guessed routes/DIDs. MIT/free/independent implementation unchanged.

## 0.9.6 checkpoint (source only)
- Delivered: independent snapshot measurement workspace, 1–4 numeric channels, common timestamp axis, frame-based zoom/pan, A/B cursor deltas with missing-value preservation, manual reference for primary channel, local markers and private JSON review, GUI/CLI fixtures. No new ECU requests or dependencies.
- Pending: SDK build and C# checks, visual validation, profiling, persistent annotations, real ECU target values. Next 0.9.7: workshop reports and evidence-based fault analysis. P0 remains GD101 bench, actual Q5 routes and verified GRA data. No 1.0 until validated scope, provenance/dependency audit and owner approval.

## 0.9.7 checkpoint (source only)
- Delivered: offline Mode-03 fault-case input, explicit unavailable state, chronological nominal responder comparison, manual Mode-02 frame grouping with trigger match/mismatch, four code-to-topic checks with documented provenance, private print-ready HTML report, history bridge, Avalonia page, JSON CLI and offline test fixtures. No added native requests or package dependencies.
- Still pending: .NET build, regression suite and UI verification; full OEM diagnosis, live freeze-frame acquisition and confirmed ECU/GRA definitions; richer unified reports with independently linked telemetry; independent license/provenance audit.
- Next 0.9.8: release/build reproducibility, executable checks and performance profiling, package manifest/license inventory, SBOM, documentation and smoke-test workflow. P0 remains local build, GD101 bench and actual Q5 routes; no release claim until verified.

## 0.9.8 checkpoint (source only)
- Delivered: unified private offline dossier (GRA, coolant, battery), explicit related fault evidence, latest digital capture per step, review journal bound to evidence/rule revision, recommended vs next undocumented step, GUI/CLI and private HTML. Central version fixes in both Windows scripts, shared one-pass statistics, benchmark harness, source verification, additional CI inventory/report steps and smoke checklist.
- P0: run real .NET build and all C# checks, GUI smoke tests, GD101 bench and verified Audi routing/measurement evidence; never add guessed CAN routes or DIDs. Delivered also: case revision diffs for normalized observations and recommendations. Remaining offline work: further UI ergonomics and complete localization, import/validation hardening, full SBOM and audit. No artificial release increments in place of hardware validation; 1.0 remains gated.

## 0.9.9 checkpoint (source only)
- Delivered: virtual application-layer UDS lab with 49 deterministic combinations, structured malformed-hex result, expected/actual outcome, suite CLI exit codes and CI commands. Dossier-linked qualitative hypothesis review, source and revision, counterevidence and open hypotheses filter; dashboard lab shortcut and compact navigation.
- Still pending: .NET build and C# checks, visual validation, GD101 bench and verified Audi routing/GRA definitions; full CAN/TP2 simulator, fault evidence correlation within hypotheses, import mapping, persisted workspaces, full SBOM and provenance audit. No actual ECU validation or public release yet.
- Next offline priorities: configurable CSV import with explicit source/units and missing values; robust replay/persistent workspace; local build and smoke checks. Keep release gates independent from simulated test success.

## 0.9.10 checkpoint (source only)
External CSV/TSV import with explicit mapping, persistent measurement workspaces, qualitative DTC/topic associations with freeze-frame context, and duplicate type fix. Runtime build/test outstanding. Next: versioned offline diagnosis packages with validation and provenance, robustness tests and quality gates. Real GD101 and Q5 GRA evidence remains P0; no further speculative live requests or 1.0 until verified.

## 0.9.11 checkpoint (source only)
Delivered: declarative MIT-labelled offline JSON packages, bounded multi-condition measurement events with explicit provenance and gap handling, GUI import/review/marker/export, CLI and synthetic fixtures. No scripts, executable rules, ECU addresses, native commands or hardware permissions. Package and recording hashes are normalized serialization fingerprints, not authenticity proofs. P0 remains actual .NET build, regression checks, GUI smoke test and GD101 bench / verified Audi route and GRA measurements. Next offline: guided CSV mapping UI, configurable dashboard and multi-module scenario simulator; avoid further release claims until verified.

## 0.9.12 checkpoint (source only)
Delivered: modal graphical CSV mapper, bounded snapshot/preview and full validation, optional explicit mapping export, optimized per-frame parsing, direct Workbench-to-dossier bridge, investigation cross-reference UI/CLI and 20 new assertions. Existing native communication unchanged. P0: real build/Checks and Windows GUI smoke test; then GD101 bench and documented routes/actual GRA evidence. Next offline: multi-module virtual vehicle with consistent synthetic evidence, evidence-linked event review, import profiles with per-recording start confirmation, keyboard/accessibility checks and release readiness. No 1.0 or hardware success claim.

## 0.9.13 checkpoint (source only)
Delivered: seven deterministic synthetic GRA scenarios, eleven individually collected observations, shared dossier and hypotheses evaluation, closed-model pair discrimination, GUI lab and CLI dossier export, tests and CI steps. Logical module reachability is separate; no real routes, gateway scan or CAN simulator. P0: build/Checks/UI smoke test, GD101 bench and verified GRA data. Next offline: evidence-linked event review, repair comparison, configurable dashboard and parser robustness; no new speculative native queries. MIT/free/independent implementation unchanged.

## 0.9.14 checkpoint (source only)
Delivered: same-package before/after comparison with source, label, chronology and coverage gates; event packages embedded in numeric dossiers, recomputed from original frames, linked to hypotheses and checks; Avalonia and CLI integration. No new native requests. Next offline: keyboard/accessibility, configurable dashboard and parser/ingress hardening; P0 is still an actual build, C# checks, GD101 bench and verified GRA definitions. No release claim.

## 0.9.15 checkpoint (source only)
Delivered: four instrument profiles, configurable up-to-four cursor-B instrument tiles in existing workspace, descriptive time-series analysis of missing samples, time gaps, duplicate timestamps, exact constant runs and largest adjacent delta; GUI and JSON CLI. Native path unchanged. Next offline: bounded parser robustness, accessibility/keyboard audit, declarative diagnostic sequences and simulated coolant/battery cases. P0 remains actual .NET build and Checks, GUI smoke tests, GD101 bench and verified GRA definitions. No release claim.

## 0.9.16 checkpoint (source only)
Delivered: bounded data-only workflow schema with known evidence keys, forward/self/cyclic reference rejection, explicit missing evidence, dependency gates, stable package fingerprint, Q5 RESUME example, Avalonia case panel and CLI; repeat-signal quality comparison for same source and gearbox context. Native path unchanged. Next: structured workflow packages for coolant/battery, virtual vehicle multi-topic scenarios, data provenance, keyboard/accessibility, local build and all checks. P0 remains actual .NET build, GUI smoke tests, GD101 bench and verified GRA definitions. No release claim.

## 0.9.17 checkpoint (source only)
Delivered: descriptive pairwise level/rate correlation, grouped bilingual function search, six deterministic numeric lab scenarios for coolant/battery, shared workbench/dossier, stricter standalone telemetry import, CI and reference tests. No additional native operations. Next: persist workflows in case files with validated revision semantics, support structured repeated observations, improve accessibility and keyboard navigation, add more targeted offline transport regression tests. P0 remains full .NET build and Checks, Avalonia smoke test, GD101 bench and verified GRA definitions. No release claim.

## 0.9.18 checkpoint (source only)
Delivered: case-owned persisted workflows with applicable journal steps and revision-aware notes; bounded normalized repeat observation archive, discrepant observations linked to their own hypotheses and follow-up checks; coolant/battery sample workflows; non-overwriting staged case/report writes; Ctrl+K navigation. No new native operations. Next: per-observation acquisition metadata and explicit removal/editing, guided stationary acquisition with verified routes, actual build and checks, GUI smoke tests, GD101 bench, OEM GRA mapping; independent license/SBOM review. Do not equate synthetic or static tests with runtime success.

## 0.9.19 checkpoint (source only)
Delivered: shared internal engine receive loop, virtual J2534-envelope/status lab with 16 cases, deadline and status/count hardening, worker compatibility handshake, stationary setup checklist and CI/preflight integration. No additional ECU services or addresses. P0 remains actual .NET build, Checks, UI smoke, GD101 bench, then verified OEM routes and GRA mappings. Further work: native test double covering open/connect/filter/close, reliable cancellation and bounded error traces, controlled stationary recording with documented routes, provenance of observations, SBOM/license audit. Never treat virtual test results as live permission.

### v0.9.20 — lifecycle and acquisition preparation

Source implementation: shared lifecycle helper, 11 virtual lifecycle cases, bounded worker output, cancellation and direct-child exit check, opt-in phase journal, configurable simulated acquisition intervals. CI/preflight tests updated. Real .NET build and hardware validation remain open.

Next combined package: first fix any actual build/test failures, then evidence capture metadata and crash recovery for local workspaces; develop native acquisition only after verified GD101 communication and explicit bounds/approval. Consider a Windows Job Object supervisor, staged cancellation, verified OEM definition import and end-to-end UI smoke tests. Do not claim real GRA support or add unverified routes. No public 1.0 until validated.

### v0.9.21 — guided capture and recovery (source only)
Delivered: manual signal completeness plan and revision-bound transfer; prevent replacing known phases with missing observations; strict digital JSON and non-overwriting exports; opt-in two-slot session recovery; bounded offline journal review. No new native requests. P0: actual local build and all Checks, UI smoke test (guided transfer, checkpoints, journals), GD101 bench validation and documented OEM routes. Next: structured acquisition provenance and actual stationary polling only after validated definitions, local recovery chooser and retention policy, case-level identity and safe explicit handling of unsupported signals; release dependency/license and UI accessibility review. No public release before validation.

### v0.9.22 — reference comparison and offline validation (source only)
Delivered: manual normalized reference capture/compare, offline UI/CLI, strict parser and staged inventory export, independent-tool test procedure, separate offline build and test script. No new native queries. Next P0: run local .NET build, Checks, UI smoke and first GD101 checks. Obtain actual Q5 module identities and verified route/measurement definitions; implement real stationary GRA acquisition only after those checks. Further offline work: acquisition provenance in individual dossier observations, recovery chooser and retention, dependency/license audit. CarPort optional; no copied code/data or required license.

### v0.9.23 — selective diagnostic workflows (source only)
Delivered: symptom-specific reference documentation plan, offline Readiness/MIL decoder (compression/spark), separate confirmed/pending/permanent DTC membership and qualified next-check hints; integrated into existing views and offline CI. No native changes. Keep feature selection aligned with adaptive diagnosis; do not clone commercial scanners. Next: build and actual checks first; verified GD101 routing and stationary GRA acquisition, acquisition provenance, focused workflow consolidation. See SELECTIVE-DIAGNOSIS.md.

### v0.9.24 — symptom-driven acquisition (source only)

- Derived dossier measurement plan, source and last known frame timestamp, missing/partial/unsupported/definition-required states, exact offline ECU profile grouping. Strict definition JSON import and shared evaluation for GUI/CLI; no new native calls.
- P0: run `validate-offline.ps1` with .NET 10 SDK before real hardware; validate UI and GD101 driver/adapter, then independent Q5 reference observations and exact OEM mappings.
- Further selective work: reconcile explicitly documented non-supported OEM observations without treating them as false, integrate verified identities and capture provenance, then bounded recording and protocol development with hardware evidence. No 1.0 until validated.

### v0.9.25 — targeted recorder and electrical diagnosis preparation (source only)
- Delivered: multi-rate virtual scheduler, offline trigger windows and marker integration, electrical guidance from acquisition plan, CLI and preflight checks. No extra native queries, no live continuous recording.
- P0: run real build/tests and UI smoke; then actual GD101 adapter verification and documented routes/identities for Q5 GRA. Do not accumulate more unverified native features.
- Next selective work: integrate repeatable, documented stationary measurement capture with per-observation source/timestamps and support states after hardware evidence; trigger export and measured scheduler performance; usability and license/SBOM review.

### v0.9.26 — unified session view, module history and import parity (source only)
- Single revision-bound session projection in existing dossier, separate journal and acquisition suggestions, explicit pending/reviewed/blocked/deferred counts, temporal context and repair-verification boundary; shared report/CLI output.
- Same-tool chronological module history (GUI pair, CLI up to 32 captures). Adjacent known observations only; never infer installation, ECU replacement or vehicle identity from absent replies. No database auto-association or native routing.
- Shared telemetry JSON shape checks for nested dossiers, explicit nulls, duplicate rejection; offline test and CI coverage extended.
- Next P0: actual .NET build, regression checks, GUI smoke test and GD101 communication; source-only changes do not replace these gates. Next offline milestones: persistent module-history integration with verified vehicle IDs, consolidated capture workflow, trigger-based digital capture, and package editor only where it improves the diagnosis. No public 1.0 until verified.
