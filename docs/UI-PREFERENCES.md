# Bedienung und lokale UI-Einstellungen (0.9.5)

## Bedienung

- Die Übersicht startet immer, auch nach einem Neustart. Das angezeigte Q5-Profil ist ein Beispiel und keine bestätigte Fahrzeugidentität.
- Über Einstellungen (auch direkt von der Übersicht erreichbar) können drei Schnellzugriffsgruppen ein- oder ausgeblendet werden. Alle 15 Seiten bleiben über die Navigation erreichbar.
- Dark/Light/System: Vorschau sofort. Der Schalter im Kopfbereich wechselt zwischen Hell und Dunkel, System ist in den Einstellungen auswählbar.
- Deutsch/English (shell): Navigation, Fensterkopf, Übersicht und Einstellungen wechseln. Detailseiten, Fehlertexte und CLI bleiben deutsch bzw. unverändert. Keine vollständige Übersetzung.
- Einstellungen und Fenstergröße speichern: explizite Speicherung. Bei maximiertem/minimiertem Fenster bleibt die zuletzt gespeicherte normale Größe erhalten. Keine Fensterposition, kein Maximierungszustand. Normale Größe wird auf 900–2400 × 650–1600 begrenzt; Start zentriert. Die tatsächlich nutzbare Größe bei verschiedenen DPI/Monitoren muss geprüft werden.
- Standardwerte laden stellt die Darstellungsoptionen wieder her, ohne sofort zu speichern. Die aktuelle normale Fenstergröße wird beim nächsten Speichern übernommen. Keine automatische Speicherung beim Schließen.

## Datenformat und Datenschutz

`%LOCALAPPDATA%/OBDetektiv/ui.user.json` (plattformabhängig LocalApplicationData). Maximal 8192 Bytes beim Lesen. Schema `autodiag.ui.v1`, alle Felder erforderlich; unbekannte Felder und ungültige Werte werden abgelehnt. Eine nicht vorhandene Datei nutzt Standards. Eine ungültige/unlesbare Datei wird beim Laden nicht verändert; die Oberfläche meldet den Rückfall auf Standards. Speichern schreibt zunächst eine neue Datei im selben Verzeichnis, flusht und ersetzt die Ziel-Datei. Gleichzeitige Instanzen: zuletzt erfolgreich gespeicherte Einstellungen gelten; keine Zusammenführung. Keine Synchronisation, keine personenbezogenen Daten und keine automatische Hardwarefreigabe. Nicht für Fahrzeugdaten benutzen.

## Fehlerspeicher

Die bisherige Demo-Liste bleibt sichtbar, getrennt von der letzten gültigen experimentellen Standard-OBD-Mode-03-Antwort. Die Suche filtert im Demo-Bereich nach Adresse, Code und Beschreibung, im Standard-Bereich ausschließlich nach Code. Es werden Treffer und Gesamtzahl angezeigt. Der Standard-Bereich zeigt die Erfassungszeit und den Antwortgeber, sofern ein gültiger Befund vorliegt. Eine ungültige oder fehlende Antwort wird nicht als fehlerfreies Fahrzeug dargestellt. Diese Ansicht löst keine Diagnoseanfrage aus. Für eine neue Abfrage zur Hardwareansicht wechseln und die bestehende stationäre Prüfsequenz befolgen. Kein vollständiger VAG-Fehlerscan.

## Implementierungsgrundlage

Eigenständige OBDetektiv-Implementierung, keine Übernahme fremder Diagnoseprogramme. Avalonia API-Referenz zur Theme-Steuerung: https://v11.docs.avaloniaui.net/docs/guides/styles-and-resources/how-to-use-theme-variants/ ; https://docs.avaloniaui.net/docs/styling/theme-variants . Keine neuen Abhängigkeiten.

## Manuelle Prüfung nach erfolgreichem Build

1. Start ohne Einstellungsdatei: Übersicht, keine Hardwareaktivität, drei Schnellzugriffsgruppen.
2. System/Light/Dark ändern, English aktivieren; prüfen, dass ausgewählte Sprache und Theme korrekt erhalten bleiben und Details weiterhin als deutsch erkennbar sind.
3. Schnellzugriff ausblenden; Navigation weiterhin möglich. Fenster normal skalieren, speichern, beenden, neu starten. Alle Optionen und Größe prüfen. Ohne Speichern geänderte Optionen dürfen beim Neustart nicht erhalten bleiben.
4. Ungültige Einstellungsdatei (nur in separatem Testprofil) einspielen. Standards und Warnung; Inhalt darf bis zur ausdrücklichen Speicherung unverändert bleiben.
5. Fehlerspeicher-Demo mit RESUME, Suche `resume`, `16`, `P0128`. Prüfen, dass 0 Treffer nicht mit 0 Gesamtcodes verwechselt wird. Ohne gültige Hardwareantwort muss der Standard-Bereich fehlende Evidenz anzeigen. Später ausschließlich nach freigegebenem Hardwaretest echte gültige/leere/fehlgeschlagene Antworten und Invalidierung testen.
6. 900 × 650, hohe DPI, Tastaturnavigation, Fensterwechsel und Sichtbarkeit des Hardwarestatus prüfen. Keine Hardwareabfrage zum reinen GUI-Smoke-Test auslösen.
