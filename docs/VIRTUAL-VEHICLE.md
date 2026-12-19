# Virtuelles Gesamtfahrzeug (GRA)

## Zweck und Grenzen

Ein reproduzierbarer, deterministischer Offline-Teststand für den gesamten Diagnoseablauf von der ersten Stichprobe über die Diagnoseakte bis zu Hypothesen und Folgetests. Alle sieben Modelle sind erfunden, keine tatsächlichen Q5-Messungen. Die Getriebevariante Automatik ist ausschließlich eine Laborannahme. Keine CAN-Frames, kein TP2.0-Transport, kein J2534-Treiber, keine OEM-Messwertdefinitionen, keine Hardwarefreigaben. Keine neue Fahrzeugabfrage. Keine externe Implementierung oder Diagnose-Datenbank übernommen.

## Bedienung

Im virtuellen ECU-Labor zusätzlich das Gesamtfahrzeug wählen. Szenario auswählen, einzelne Beobachtungen erfassen, Ergebnisse und noch offene Labormodellpaare prüfen. Szenariowechsel oder Reset verwerfen die aktuelle Laborsequenz. Mit expliziter Bestätigung kann die synthetische Akte in die Diagnoseakte übernommen werden (ggf. bestehende Akte vorher speichern). Keine automatische Speicherung.

CLI:

```powershell
dotnet run --project src/OBDetektiv.Cli -- vehicle-lab list
dotnet run --project src/OBDetektiv.Cli -- vehicle-lab run combined resume brake-pedal faults modules
dotnet run --project src/OBDetektiv.Cli -- vehicle-lab run engine-unavailable resume faults modules
dotnet run --project src/OBDetektiv.Cli -- vehicle-lab dossier combined resume brake-pedal faults | Set-Content -Encoding utf8 lab-case.json
dotnet run --project src/OBDetektiv.Cli -- investigation lab-case.json
```

`run` liefert Beobachtungen, kompatible Modelle, verbleibende Prüfungen, Akte, Review, Hypothesen und Investigation. `dossier` liefert ausschließlich die kompatible bestehende Aktenstruktur. Prüfungsschlüssel werden einmal pro Lauf angenommen. Vorab nicht abgefragte Werte bleiben unbekannt. Die neun digitalen Prüfungen erfassen drei normalisierte Stichproben; Fehlerbefund und Modulbeobachtung sind separate Schritte. Modul-Erreichbarkeit 01/03/16/19 wird nur im Laborbericht ausgegeben, nicht als Bestandteil der Akte oder verifizierte Verbauliste. Ein fehlender Motorfehlerbefund ist kein leerer Fehlerspeicher.

## Modelltrennung

Nach jeder Beobachtung bleiben alle Modelle kompatibel, deren synthetische Antwortsignatur mit sämtlichen bisherigen Beobachtungen identisch ist. Für einen noch offenen Test werden die kompatiblen Modelle nach der erwarteten Signatur gruppiert. Bei N Modellen ist die Anzahl aller Paare N*(N-1)/2. Die unterscheidbaren Paare sind diese Zahl abzüglich der Summe n*(n-1)/2 je Antwortgruppe. Sortierung absteigend nach dieser Zahl, bei Gleichstand nach ID. Die bestehende Diagnose-Priorität bleibt separat unverändert. Die Zahl ist ausschließlich ein Maß für dieses endliche erfundene Modellset, keine Wahrscheinlichkeitsrechnung und keine reale diagnostische Empfehlung.

## Qualitätsprüfung

C#-Checks umfassen Quellen, leeren Ausgangszustand, kombinierte Fehler, fehlende Antworten, Schaltersemantik, JSON-Roundtrip, Modelltrennung, Determinismus und ungültige Prüfungen. Die CI ruft außerdem zwei komplette CLI-Szenarien auf. Lokalen Build und tatsächliche Tests ausführen; statische Prüfungen sind kein Ersatz.
