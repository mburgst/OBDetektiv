# Deklarative Diagnoseabläufe (v0.9.16)

Reine, lokale JSON-Daten (`autodiag.workflow.v1`). Sie lesen ausschließlich die normalisierte Primärevidenz einer ausgewerteten Diagnoseakte. Ein Paket kann keine CAN-Adresse oder DID angeben, keine Befehle ausführen, keine native Freigabe erteilen. Texte sind Vorschläge, keine ausführbaren Anweisungen. Herkunft und MIT-Lizenz sind Selbstangaben; externe Pakete vor Verwendung prüfen.

## Schema

Siehe `examples/q5-cruise-workflow.json`. Pflichtfelder: `schema`, `id`, `version`, `license` (MIT), `topic` (`cruise`, `coolant`, `battery`), `provenance`, `stages`. Jede Phase enthält `id`, `title`, `action`, `priority` (0–1000, kleiner zuerst), `requires` (IDs vorher deklarierter Phasen) und `conditions` (jeweils `evidenceId`, `state`). Nur bekannte Primärschlüssel; keine Wildcards. Zustände: `Missing`, `Expected`, `Unchanged`, `Unexpected`, `NotApplicable`, `Observed` (Groß-/Kleinschreibung beachten). Alle Bedingungen sind AND-verknüpft. 64 Phasen, je 16 Bedingungen und Voraussetzungen, 128 KiB UTF-8. Doppelte und unbekannte Felder, Zyklen/Vorwärtsreferenzen, unbekannte Schlüssel und ungültige Zustände werden abgelehnt.

- `applicable`: Bedingungen und Evidenz-Gates passen. Kein Nachweis einer absolvierten Prüfung.
- `waiting-evidence`: unbekannte Beobachtung verhindert konkrete Zuordnung.
- `blocked`: ein vorgeschaltetes Evidenz-Gate ist nicht anwendbar bzw. nicht entschieden.
- `not-matched`: mindestens eine bekannte Beobachtung oder ein Gate schließt diese Regel aus, nicht notwendigerweise eine Fehlerursache.

Explizite `Missing`-Regeln können Datenerfassung vorschlagen. Unbekannte Daten erfüllen keine konkrete andere Zustandsbedingung. Priorität und Abhängigkeiten sind vom Paketautor vorgegeben, keine berechnete Wahrscheinlichkeit. Die Ergebnisse enthalten die Aktenrevision und einen SHA-256-Fingerabdruck der normalisierten Paketdaten (keine Signatur). Die Aktenauswertung und ihr Prüfjournal bleiben unabhängig.

In Avalonia: Diagnoseakte öffnen; bei GRA wird das mitgelieferte Standardpaket angezeigt. Externe Pakete können per Dateiauswahl geladen werden und bleiben nur in der laufenden Anwendung für Akten desselben Themas aktiv. Ein Themenwechsel verwirft das Paket. Nicht Bestandteil der Akte, ihres HTML-Berichts oder der dauerhaften Historie. Kein visueller Regeleditor.

## Wiederholungsvergleich

`repeat-signals BEFORE AFTER` vergleicht normalisierte GRA-Beobachtungen bei gleicher Quelle und gleichem Getriebekontext. Änderungen (auch verschiedene bekannte Bitfolgen mit gleichem Zustand), gleiche bekannte Beobachtungen, unzureichende Daten und nicht anwendbare Signale werden unterschieden. Im vorhandenen Aktenvergleich erscheint diese Auswertung zusätzlich für vergleichbare GRA-Akten. Kein Nachweis intermittierender Defekte oder Reparaturerfolg; Fahrzeug, Zeitpunkt und Definition sind nicht verifiziert.

```powershell
dotnet run --project src/OBDetektiv.Cli -- workflow-validate examples/q5-cruise-workflow.json
dotnet run --project src/OBDetektiv.Cli -- workflow-review examples/q5-cruise-workflow.json examples/dossier-demo.json
dotnet run --project src/OBDetektiv.Cli -- repeat-signals examples/dossier-demo.json examples/dossier-demo.json
```

Der letzte Befehl vergleicht absichtlich dieselbe Demo als Kontrolle. Alle Funktionen offline, keine neuen Bibliotheken oder ECU-Anfragen.
