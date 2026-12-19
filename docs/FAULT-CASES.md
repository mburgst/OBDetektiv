# Werkstattbefunde (0.9.7)

Offline-Auswertung bereits vorliegender Standard-OBD Mode-03-Nutzdaten und manuell zugeordneter Mode-02-Antworten. Kein neuer Transport, keine Live-Abfragen, keine VAG-Vollscan- oder Reparaturfreigabe.

## Bedienung

1. Tab **Werkstattbefund** öffnen. Demo laden oder eine lokale JSON-Datei nach `examples/fault-case-demo.json` öffnen. Alle Demo-Werte sind synthetisch.
2. Alternativ einen bereits erfassten gültigen Mode-03-Befund übernehmen. Für einen historischen Vergleich zuerst in der Fahrzeughistorie die frühere und spätere Fehlersitzung desselben Profils auswählen und dann **Historienvergleich übernehmen**. Dies erzeugt nur eine lokale Kopie. Kein automatischer Import von Freeze Frames oder Live-Messwerten.
3. Freeze-Frame-Nutzdaten nur ergänzen, wenn die Zuordnung zum selben Fahrzeug, Antwortgeber und Erfassungszusammenhang nachvollziehbar ist. JSON bearbeiten und **Auswerten**. Die manuelle Zuordnung bleibt unbestätigt.
4. Ergebnis prüfen, dann HTML lokal speichern. HTML enthält Zeitstempel, nominellen Antwortgeber, Fehlercodes und dekodierte Messwerte; keine Roh-Hexdaten oder Fahrzeugprofil-ID. Es ist kein anonymisierter Support-Export. Keine automatische Übermittlung. Drucken bzw. als PDF drucken im Browser möglich.

## CLI

```powershell
dotnet run --project src/OBDetektiv.Cli -- fault-case-demo
dotnet run --project src/OBDetektiv.Cli -- fault-case-review examples/fault-case-demo.json
dotnet run --project src/OBDetektiv.Cli -- fault-case-html examples/fault-case-demo.json Befund.html
dotnet run --project src/OBDetektiv.Cli -- history fault-case BEFORE_ID AFTER_ID
```

Der letzte Befehl erzeugt ein Eingabeobjekt aus zwei gültigen Historieneinträgen. Optional `--db PATH` wie bisher. CLI-HTML überschreibt keine bestehende Datei. GUI-Speichern verwendet einen nativen Dialog mit Überschreibbestätigung. Keine Änderung der Datenbank durch Befunderstellung.

## Format und Grenzen

- `schema`: `autodiag.fault-case.v1`. `source`: `simulation` oder `manual-unverified`. Alle importierten Angaben sind nicht unabhängig verifiziert; ein globales Quelllabel garantiert keine Echtheit. Der Bediener muss Demo und reale Daten getrennt halten.
- `current`, optional `previous`: `capturedAt` ISO 8601 mit expliziter Zeitzone, `responder` nominelle Standard-OBD-11-Bit-Antwort-ID 7E8–7EF, `outcome` entweder `positive-response` mit reassembliertem Mode-03-Payload `raw` oder `unavailable` ohne `raw`. Kein VAG-Adressen-Mapping. Negative/ungültige Rohantworten sind keine positive Antwort; fehlgeschlagene Messung als unavailable erfassen.
- Vergleich nur bei gleichem Antwortgeber, strikt früherem Datum und zwei gültigen positiven Antworten. In der Historie zusätzlich gleiche Profil-ID, Art und Quelle. Nicht erneut gemeldet ist kein Reparaturnachweis. Positive leere Liste ist nicht dasselbe wie fehlende Daten.
- `freeze`: optional bis 128 eindeutige Kombinationen aus numerischem `pid`, `frame` und Hex-`raw` (reassemblierte Mode-02-Nutzdaten). PID 02 identifiziert den gespeicherten DTC. Gruppierung ausschließlich innerhalb des manuell gewählten Datensatzes anhand der Frame-Nummer. Code-Treffer ist nur ein nomineller Vergleich, kein Beweis von Gleichzeitigkeit, Ursache oder identischem ECU-Speicherzustand. Ein fehlender/negativer Trigger bleibt unbekannt; 0000 meldet keinen gespeicherten Trigger. Einzelne positive Werte können angezeigt werden, ohne ihnen einen Code zuzuschreiben. Keine automatische Zusammenführung von Live-Messungen.
- JSON maximal 128 KiB, exakte Feldnamen, keine unbekannten oder doppelten Felder, Pflichtfelder und begrenzte Schachtelung. Freeze-Frame-Decoder nutzt den vorhandenen begrenzten PID-Katalog; keine vollständige SAE-/OEM-Datenbank. Nicht erkannte Codes bleiben sichtbar, ohne erfundene Beschreibung.
- Berichte enthalten getrennte Befunde, Prüfvorschläge und Einschränkungen. Kein Bauteilwechsel allein aufgrund des Fehlercodes. HTML ist selbständig, ohne externe Ressourcen; dynamische Textinhalte werden HTML-kodiert.

## Provenienz der kleinen Prüfhinweis-Matrix

Nur die Code-Zuordnung zu einem Themenbereich wurde anhand öffentlich verfügbarer Diagnoseinformationen überprüft. Die Prüfhinweise sind eigenständig formuliert und beziehen sich auf die bestehenden OBDetektiv-Prüfpläne. Keine Kopie von Code, UI oder einer Fehlercodedatenbank, keine fahrzeugspezifische Messwertdefinition übernommen.

- P0571: Bremssignal – https://wiki.ross-tech.com/wiki/index.php/16955/P0571/001393
- P0562: Versorgungsspannung – https://wiki.ross-tech.com/wiki/index.php/16946/P0562/001378
- P0125: Kühlmitteltemperatur – https://wiki.ross-tech.com/wiki/index.php/16509/P0125
- P2181: Kühlsystem – https://wiki.ross-tech.com/wiki/index.php/18613/P2181/008577

Diese Hinweise sind keine Bestätigung der jeweiligen ECU-Diagnosestrategie im konkreten Q5. Quellen geprüft am 2026-12-12. Formale unabhängige Provenienzprüfung vor Veröffentlichung weiterhin offen.
