# Windows 0.9.27-preview.3 · Prüfung vom 17.12.2026

**Lokal geprüft, unsigniert und zur Veröffentlichung gesperrt.** Preview 1 und 2 bleiben unverändert zurückgestellt. Keine Adapter- oder Fahrzeugprüfung.

| Gegenstand | Ergebnis |
|---|---|
| Datei | `OBDetektiv-0.9.27-preview.3-win-x64.zip` mit 122.691.415 Bytes |
| SHA-256 | `446d6fcfc43d7ff842de8958a8763e975d845b9b8b243c1f55dd169f8ebadf12` |
| Build und Paketwerkzeug | Git `24201a37df4f56fd9c9a4f8fac0bfbe499e1838f`, Windows, .NET SDK 10.0.116, Python 3.13 |
| Inhalt | 665 Dateien. 627 Ausgabedateien mit SHA-256 in CycloneDX, davon 606 Fremddateien und 21 Buildausgaben. 38 Ergänzungen einschließlich Lizenztexten und Inventaren |
| Neu gegenüber Preview 2 | 19 ergänzende Originaldateien und `licenses/sources.json`. Keine Änderung des Anwendungsquellcodes oder der NuGet-Versionen. Eigene Programmdateien neu gebaut |

## Reproduzierbarkeit

Nach dem regulären Build mit `build-windows-preview.ps1 -Preview 3` erfolgte ein zweiter Build aus `git archive --format=zip 24201a3` in einem neuen Verzeichnis ohne Git-Metadaten. Drei Release-Publishes wie im [Buildskript](../build-windows-preview.ps1), mit `SourceRevisionId` auf der vollständigen Commit-ID, `PathMap` vom absoluten Quellverzeichnis einschließlich abschließendem Backslash auf `/_/` und `RestoreSources` auf einem leeren lokalen Ordner. Der Paketcache war bereits gefüllt. Das Buildprotokoll `build.json` enthielt Version und Revision. Der archivierte [Paketbau](../tools/pack_preview.py) erzeugte mit demselben Apache-Text ein ZIP mit identischer Größe und SHA-256. Das belegt Reproduzierbarkeit auf diesem Windows-Rechner mit denselben Werkzeugen und Cache-Dateien. Ein zweiter unabhängiger Rechner oder ein Neubau der Zulieferer-Bibliotheken wurde nicht geprüft.

## Was die Lizenzprüfung geändert hat

Die Angaben aus den NuGet-Metadaten waren für die Weitergabe unvollständig. Beim Abgleich der zugehörigen Quellstände fehlten insbesondere AvaloniaUI OÜ sowie frühere Mitwirkende von Tmds.DBus. Der Paketbau nimmt jetzt die unveränderten [Avalonia-Lizenz](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/544998eebf83ef4682b3201b40118a5554f9a69d/licence.md) und [Tmds.DBus-Hinweise](https://raw.githubusercontent.com/tmds/Tmds.DBus/5557e043025de2251128ab8048c9d3f0cf50495e/COPYING) zusätzlich auf. Die dort veröffentlichten Kontaktdaten gehören zum Urhebervermerk. Grundlage ist die [Hinweispflicht der MIT-Lizenz](https://opensource.org/license/mit).

Das [Herkunftsverzeichnis](preview/sources.json) verbindet 28 konkrete NuGet-Archive über SHA-256 mit den Angaben aus den Paketmanifesten. 27 nennen ein Repository, 26 einen Commit. Die Paketprüfung liest die Originalarchive separat, vergleicht ihre Metadaten und ordnet die Fremddateien anhand von Dateinamen und SHA-256 zu. Eine geänderte Paketmenge oder ein abweichender Hash blockiert den Bau bis zur erneuten Prüfung. Eine Testkopie mit verändertem Tmds-Hinweis und ein unbekannter Paketstand wurden abgewiesen. Die strengere Prüfung lehnt auch das alte Preview-2-ZIP ohne Herkunftsverzeichnis ab.

- 22 Pakete deklarieren MIT, vier Apache-2.0. ANGLE und SQLite liefern separate Lizenzdateien. 13 ursprüngliche Paketdateien einschließlich der Hinweise der .NET-Laufzeiten wurden bytegenau geprüft. Die ANGLE- und SkiaSharp-Hauptlizenzen stimmen nach Normalisierung von Leerraum mit den Originalen überein. Für SQLitePCLRaw entspricht der Lizenztext aus den überprüften Quellständen dem beigefügten [Apache-2.0-Text](https://www.apache.org/licenses/LICENSE-2.0.txt).
- SQLite 3.55.0 nennt im NuGet-Manifest kein Repository. Alle drei ausgelieferten SQLite-DLLs enthalten die vollständige [offizielle SQLite-Quellkennung](https://sqlite.org/releaselog/3_55_0.html). Das belegt die Kennung, nicht den ursprünglichen Buildprozess. Für `SQLitePCLRaw.bundle_e_sqlite3/3.0.5` fehlt die Commit-ID. Keine Zuordnung durch Raten anhand benachbarter Pakete.
- Für SkiaSharp und HarfBuzzSharp wurde das [Komponentenmanifest des Paketstands](https://github.com/mono/SkiaSharp/blob/ba5e49b756852a9038d9cec881b4f02f90a954f9/cgmanifest.json) herangezogen. Es umfasst mehrere Plattformen. Für mögliche eingebettete Bibliotheken wurden Lizenzdateien an den dort angegebenen Revisionen geprüft, auch bei Chromium- und Skia-Forks. Die ergänzenden Dateien decken unter anderem libpng, zlib, Brotli, Expat, HarfBuzz, Skia, libwebp, FreeType und libjpeg-turbo ab. Für Wuffs und SPIRV-Cross ist der geprüfte Apache-Text identisch und nur einmal enthalten. Die Hinweise im Paket erwähnen die Independent JPEG Group und das FreeType-Projekt.
- Die Zuordnung eingebetteter Komponenten zu konkreten Windows-Binärdateien bleibt offen. Über mehrere Plattformen gemeldete Komponenten sind keine bestätigte Windows-Stückliste. Insbesondere ANGLE, .NET, Skia, optionale Grafikpfade, abweichende Unterverzeichnislizenzen, zusätzliche NOTICE-Dateien und die tatsächlich verwendete FreeType-Lizenzvariante separat belegen. Die MIT-Lizenz von OBDetektiv gilt für den eigenen Code.

## Herkunft der Anwendung

- `git fsck --full --no-dangling` ohne Fehler. Vollständiges lokales Repository. Für alle 35 Einträge in [SNAPSHOT-HISTORY.json](SNAPSHOT-HISTORY.json) stimmen Tag, Commit und Dateizahl. Die Original-ZIPs lagen im Projektstamm nicht vor. Ein unabhängiger Vergleich mit deren Archivhashes bleibt offen. Die rekonstruierten Commit-Autoren sind Importmetadaten. Die MIT-Datei ist ab v0.4.0 nachweisbar. Die Herkunft der drei älteren Stände separat belegen.
- Bis einschließlich `24201a3` wurden 131 erreichbare Commits und 1.485 verschiedene Git-Dateiobjekte geprüft. Gezielte Suche mit `git rev-list --objects --all` und `git cat-file --batch` nach ausgewählten FIN-Präfixen, lokalen Windows-Profilpfaden, GitHub- und Schlüsselmustern, SQLite-Köpfen und auffälligen Dateinamen ohne Treffer. Nicht als UTF-8 lesbar waren das App-Symbol als PNG und ICO sowie der synthetische Screenshot in der Dokumentation. Das für das Projekt generierte App-Symbol ist im [Status](CODEX-STATUS.md) zu `438ecb8` dokumentiert. Der Screenshot wird nicht im ZIP ausgeliefert.
- Diese Stichproben können weder Urheberschaft noch die unabhängige Entstehung jeder Diagnosedefinition bestätigen. Vor der Freigabe die [Clean-Room-Belege](CLEAN-ROOM.md) einschließlich der früheren Importe, des Bildmaterials und der Protokollquellen unabhängig prüfen.

## Datenschutz und Laufzeit

[Prüfbefehle](WINDOWS-PREVIEW.md) und [Hinweise zu privaten Sicherungen](BACKUP-AND-PRIVACY.md). Die Ergebnisse beziehen sich auf das oben bezeichnete ZIP.

| Prüfung | Beobachtung |
|---|---|
| ZIP und Verzeichnis | SHA-256, Prüfsummendatei, lokaler Entwurf, 627 Nutzdateihashes, entpackte Inhalte und erlaubte Pfade geprüft. In 665 Dateien keine Treffer für geprüfte Projekt- und Profilpfade, Datenbankköpfe, Testmarkierung, ausgewählte Token- und FIN-Muster |
| Support | Beide ausgelieferten CLIs, je eine temporäre Datenbank. `support-info` meldete deaktivierte Protokollierung. Exakt erwartete JSON-Dateien für vier synthetische Einträge aus Fehlerspeicher, Referenz, Tempomat und Telemetrie. Keine Testnotiz, IDs, Zeitstempel, Kilometerstände, Rohdaten oder konkreten Fehlercodes in diesen Dateien. Bestehende Ziele blieben unverändert |
| Private Daten | Freigabe einer Wartungsnotiz abgewiesen. Rohdatenexport und manuelle Sicherung enthielten die Testnotiz. Nach dem Löschen war die Notiz aus der aktiven Historie verschwunden, aber im automatischen Sicherungsstand enthalten. Wiederherstellung der manuellen Sicherung in eine neue Datenbank lieferte die Notiz zurück. Die Kommandoquittung enthält den lokalen Dateipfad |
| Netzwerk | Gezielte Suche nach üblichen .NET-Netzwerkaufrufen und URLs im eigenen C#-Code ohne Treffer. Prozessstart für den lokalen Worker. Kein vollständiger Netzwerk- oder Schreibzugriffsmitschnitt. Keine Aussage über alle Codepfade oder Drittbibliotheken |
| Frische Windows-Sandbox | Netzwerk und Zwischenablage deaktiviert, Paket schreibgeschützt bereitgestellt. Kein dotnet im Suchpfad und keine .NET-10-Laufzeit in den Standardverzeichnissen. Gastprüfung bestätigte ZIP-Hash, Entpackung und Dateianzahl (100), Status, simulierten SET-Vergleich und SQLite-Profil auf x86 und x64 (200) |
| Avalonia im Gast | Gebündelte coreclr.dll geladen. UI-Automatisierung wählte den Signalvergleich und startete die Simulation. Eine abweichende, elf gleiche, null lückenhafte und null gesperrte Spuren. Regulär geschlossen mit Exit 0 (300). Gast beendet und leere Instanzliste bestätigt |

## Grenzen der Freigabe

NuGet-Prüfung aller sechs Projekte einschließlich indirekter Pakete ohne gemeldete Updates oder Schwachstellen. 28 NuGet-Signaturen mit lokalem Sperrlistenstand geprüft, 283 abgeglichene Versionsbereiche ohne Treffer. Das ist eine Momentaufnahme. Die Prüfung deckt nicht alle statisch eingebundenen Komponenten ab.

Vor einer Veröffentlichung bleiben die unabhängige Rechte- und Herkunftsprüfung, vollständige native Stückliste und Sicherheitsbewertung, Datenschutzprüfung weiterer GUI-Exporte und Protokolle, manuelle Bedienprüfung und die [weiteren Freigabekriterien](RELEASE-GATES.md) offen. Keine Codesignatur oder SmartScreen-Abnahme. Keine Hardwareprüfung. Keine Veröffentlichung ohne ausdrückliche Freigabe.
