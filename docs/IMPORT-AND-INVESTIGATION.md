# CSV-Importassistent und nachvollziehbarer Prüfpfad (0.9.12)

## Import

1. Messwert-Workbench → CSV-Importassistent. Lokale CSV/TSV wählen.
2. Trennzeichen wählen, Spalten anzeigen. Vorschau: bis zu fünf Datenzeilen und acht sichtbare Spalten. Alle bis zu 128 Spalten können ausgewählt werden.
3. Dezimalzeichen, Zeitspalte und Zeitformat bewusst wählen. Relative Sekunden erfordern eine explizite ISO-Startzeit mit Offset (kein implizites Heute). Jede ausgewählte Messgröße benötigt eine explizite Einheit. Druck nur absolut. Nicht ausgewählte Messgrößen bleiben fehlend.
4. Vollständig prüfen. Erst ein erfolgreicher Import der gesamten eingefrorenen Textaufnahme ermöglicht Übernehmen oder Export der Zuordnung. Änderungen an der Zuordnung verwerfen das vorherige Prüfergebnis. Abbrechen verändert den Workspace nicht.
5. Optional Zuordnung als neue JSON-Datei speichern. Bestehende Datei wird nicht überschrieben. Bei relativen Zeitangaben enthält das Profil eine Startzeit: vor Wiederverwendung für eine andere Aufnahme ausdrücklich aktualisieren! Spaltennamen und Startzeit können privat sein.
6. Übernehmen lädt die Messwert-Workbench; vorherige ungespeicherte Messwertmarkierungen werden durch eine neue Aufnahme ersetzt. Externe Quelle bleibt `external-csv-unverified`.

Grenzen: 4 MiB Text, maximal 3.600 Messrahmen, acht standardisierte Messgrößen, 128 Spalten, einzeilige CSV-Datensätze. Vorschau ist keine Ganzdateiprüfung. Keine herstellerspezifische automatische Format- oder Einheiteninterpretation. Keine getestete VCDS-/OBDeleven-Exportkompatibilität.

CLI: `dotnet run --project src/OBDetektiv.Cli -- csv-preview examples/external-csv-demo.csv semicolon`. Vollständiger Import weiterhin über `csv-import CSV MAPPING NEW_JSON`.

## Diagnoseakte und Prüfpfad

In Adaptive Diagnose Thema `coolant` oder `battery` und passenden Kontext auswählen. Diagnoseakte → Neue Akte aus Messwert-Workbench übernimmt die gesamte Aufzeichnung, nicht nur den sichtbaren Zoom-Bereich. Vorherige Akte ggf. speichern. Keine automatische Übernahme von Fault Cases oder Event-Regeln.

Jeder Prüfschritt wird mit den Hypothesen verknüpft, deren Evidenz-IDs er referenziert. Ausstehende Primärdaten werden einzeln aufgeführt. Die fachlich vorhandene Prüfreihenfolge bleibt erhalten. Dokumentierte (auch blockierte oder zurückgestellte) Untersuchungen werden getrennt ausgegeben. Ein Gegenbefund schließt keine intermittierenden Fehler aus, eine Verknüpfung bestätigt keine Kausalität. Die Ansicht zeigt keine statistischen Wahrscheinlichkeiten.

`dotnet run --project src/OBDetektiv.Cli -- investigation examples/dossier-demo.json` liefert die strukturierte Liste inklusive Primärquelle, Revision, offenen/dokumentierten Untersuchungen und gemeinsamer IDs. Diese Funktion ist offline, nicht autorisierend und löst keine Hardwarebefehle aus.

## Lokaler UI-Smoke-Test (noch offen)
- Dialog mit Beispieldatei öffnen, Trennzeichen wechseln, Zuordnung prüfen, danach Einheit ändern: Übernahme muss wieder deaktiviert sein.
- Ungültige Zeile nach den ersten fünf Datenzeilen: vollständige Prüfung muss scheitern. Abbrechen muss bisherigen Workspace erhalten.
- Zuordnung exportieren, bestehende Datei nicht überschreiben, Zeitursprung beim neuen Import ändern.
- Importierte Messwertaufnahme als neue Akte öffnen; Quelle und vollständige Rahmenzahl prüfen. In Demo-Akte Prüfschritt blockieren, neue Evidenz übernehmen; alte Notiz nicht als aktuell zählen.
- Tastatur, Skalierung, Dark/Light-Mode und Dialog-Schließen während Prüfung manuell testen.
