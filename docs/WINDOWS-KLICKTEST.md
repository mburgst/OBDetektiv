# Klicktest unter Windows

Der automatische Oberflächentest (`tests/OBDetektiv.UiSmoke`, auch Teil von `validate-offline.ps1`) öffnet das Hauptfenster ohne Bildschirm. Er geht jeden Reiter in einfacher und Expertenansicht, auf Deutsch und Englisch, hell und dunkel durch und startet alle Beispiele ohne Auto. Er meldet Ausnahmen, Bindungsfehler und leere Seiten. Seine Daten landen in einem leeren temporären Ordner (`OBDETEKTIV_DATA_ROOT`), nie in deinen echten Daten.

Was er **nicht** sieht, prüfst du einmal von Hand. Dauer etwa 10 Minuten, **ohne Adapter und ohne Auto**.

## Vorbereitung

1. `.\validate-offline.ps1` muss mit „Offline checks completed“ enden (Windows PowerShell 5.1 oder PowerShell 7).
2. Programm starten: `dotnet run --project src\OBDetektiv.Desktop -c Release --no-build` oder die gebaute `OBDetektiv.Desktop.exe` unter `src\OBDetektiv.Desktop\bin\Release\net10.0\`.
3. GD101 **nicht** einstecken.

## Ablauf

| # | Schritt | Erwartung | OK? |
|---|---|---|---|
| 1 | Programm starten | Fenster erscheint in unter 5 s, Symbol in Titelleiste und Taskleiste, keine Fehlermeldung | |
| 2 | Fenster maximieren, dann auf halbe Bildschirmbreite ziehen | Text bricht um, nichts abgeschnitten, Rollbalken erscheint | |
| 3 | Windows-Skalierung 125 % oder 150 % (falls eingestellt) | Schrift scharf, Knöpfe nicht abgeschnitten | |
| 4 | Linke Leiste: alle 8 Reiter nacheinander anklicken | Jeder Reiter zeigt Inhalt, keine leere Seite | |
| 5 | Oben „Expertenansicht: aus“ klicken | Text wechselt auf „an“, 19 Reiter sichtbar | |
| 6 | Wieder ausschalten | 8 Reiter, Übersicht ist gewählt | |
| 7 | „Funktionssuche“, z. B. „Thermostat“ eingeben | Treffer führt zum passenden Reiter | |
| 8 | Live-Daten: „Anschlüsse suchen“ ohne Adapter | Meldung, dass kein Adapter gefunden wurde, kein Absturz | |
| 9 | Live-Daten: „Ohne Auto ausprobieren“ | Diagramme und Befunde erscheinen, oben „SIMULATION“ | |
| 10 | Thermostat-Beispiel „hängt offen“ | Befund mit Öl/Kühlmittel-Vergleich und Abhilfe | |
| 11 | Fehlerspeicher: Nachschlagefeld „P0128“ | Klartext zum Thermostat | |
| 12 | Berichte: Diagnosebericht erstellen und öffnen | HTML öffnet im Browser, als Simulation markiert | |
| 12a | Unter „Berichte & Replay“ einen Beispieltermin ohne Profil mit Notiz anlegen, ohne Klick auf „Termin speichern“ schließen, neu starten und „Termin öffnen“ wählen | Kurz-ID, Notiz, Messung und Simulationshinweis bleiben erhalten. Frühere Messungen sind gekennzeichnet. Die Verbindung bleibt getrennt. | |
| 12b | Notiz ändern, sofort das Profil wechseln, schließen und den ursprünglichen Termin nach einem weiteren Neustart öffnen | Dieselbe Kurz-ID und höhere Standnummer, geänderte Notiz, kein doppelter Eintrag. HTML-Export bleibt getrennt. | |
| 12c | In einem isolierten Testordner einen simulierten Termin speichern und nur den Testprozess unerwartet beenden. Neu starten und „Wiederherstellen“ wählen. | Die Übersicht bietet den richtigen Termin an. Erst nach Bestätigung erscheinen Profil, Notiz und Befunde. Keine Verbindung oder Freigabe. | |
| 12d | Den Test mit „Überspringen“ wiederholen, den Termin von Hand öffnen und die App normal schließen. | Der Termin ist unverändert. Beim nächsten Start bleibt der Hinweis aus. | |
| 12e | Einen gespeicherten Beispieltermin öffnen. Zwei unterschiedliche Notizen nacheinander speichern und jeweils die höhere Standnummer abwarten. Unter „Versionshistorie“ die erste Fassung auswählen, die Vorschau schließen und erneut öffnen. | Die Vorschau zeigt die erste Notiz. Das Eingabefeld und der aktuelle Stand bleiben bis zur Bestätigung unverändert. | |
| 12f | Den ersten Stand wiederherstellen. Neu starten, denselben Termin öffnen und in der Versionshistorie die zweite Notiz wiederherstellen. | Beide Wiederherstellungen erhalten Kurz-ID, Beginn und Profil. Die Nummer steigt jeweils. Die zwischenzeitlichen Stände bleiben wählbar. Messungen bleiben als früher erfasst gekennzeichnet. Keine Gerätefreigabe. | |
| 12g | Mit mindestens drei gespeicherten Fassungen die „Versionshistorie“ öffnen. „Stände vergleichen“ wählen, zuerst mit dem aktuellen Stand und anschließend zwei frühere Fassungen vergleichen. Zur Vorschau zurückkehren. | Links und rechts stehen die gewählten Stände. Nur Änderungen sind sichtbar. Gleiche Inhalte werden ausdrücklich gemeldet. Während des Vergleichs ist die Wiederherstellung ausgeblendet. Notizen und aktuelle Standnummer bleiben unverändert. | |
| 12h | Einen Termin mit Notiz speichern, im selben Termin eine simulierte Messreihe hinzufügen und erneut speichern. Beide Stände vergleichen und „Messdetails“ öffnen. Weiterblättern, zur letzten Seite springen, „Drehzahl“ auswählen und zur Übersicht zurückkehren. | Jede neue Messgröße erscheint mit Rahmennummer und Wert. Links fehlt der Rahmen. Der Filter beginnt auf Seite 1 und behält die ursprünglichen Rahmennummern. Die Übersicht und die Standnummer bleiben erhalten. | |
| 12i | Zwei Beispielmessungen mit unterschiedlichen Intervallen im selben Termin nacheinander speichern. Unter „Stände vergleichen“ die Messdetails öffnen, „Drehzahl“ auswählen und „Nur Zeitpaare“ umschalten. Unter „Zeitbezug“ zu UTC und Position wechseln. | Die Zuordnung zeigt Paare, fehlende Partner und Toleranz an. Die Rahmennummern beziehen sich auf die Originale. Der Filter blendet Einzelwerte aus. Die Messgröße bleibt beim Wechsel erhalten, sofern sie weiterhin abweicht. Die Standnummer bleibt gleich. | |
| 12j | Im selben Beispieltermin zunächst **Beispiel zu wenig Ladedruck**, dann **Beispiel Volllastfahrt** speichern. Die beiden Stände vergleichen und **Fahrmanöver und Betriebszustände** aufklappen. Den Zeitbezug wechseln. | Ein Paar mit gleichmäßiger Fahrt und hoher Last. Absoluter Saugrohrdruck links 110 kPa, rechts 230 kPa, Differenz +120 kPa. Der Wechsel des Zeitbezugs ändert die Zuordnung und die Standnummer nicht. | |
| 12k | Im Paar aus 12j die markierten Messgrößen lesen. Anschließend den Vergleich schließen und erneut öffnen. | Saugrohrdruck und Luftmasse sind mit **Auffällig** markiert. Beim Druck stehen eine Schwelle von 20 kPa, eine Mediandifferenz von +120 kPa und ein Hinweis auf die Gegenprüfung mit dem Umgebungsdruck. Die Standnummer bleibt unverändert. | |
| 12l | Drei synthetische Messreihen mit getrennten Aufnahmezeiten und demselben Lastmanöver in drei Termine desselben Testprofils importieren. In zwei Reihen liegen Saugrohrdruck und Luftmasse deutlich unter dem ersten Stand. Unter **Versionshistorie** die **Wiederkehrenden Auffälligkeiten** öffnen und **Fahrzeugprofil vergleichen** aktivieren. Dann die Messgröße wechseln und den Profilvergleich wieder deaktivieren. | Im Profil erscheinen für beide Messgrößen zwei Treffer mit Stand, Rahmen, Schwelle und Abweichung. Beim Druck sind mögliche Erklärung, Gegenbefunde und Prüfschritt sichtbar. Beim Wechsel zum einzelnen Termin verschwinden die Treffer. Kein neuer Stand entsteht. | |
| 12m | Im Beispiel aus 12l den Saugrohrdruck wählen. In der Rangliste **Ungewöhnliche Referenzmessung** auswählen, dann zur Luftmasse wechseln. | Begründung, Prüfschritt und erwartetes Ergebnis wechseln mit der Ursache. Bei der anderen Messgröße ist wieder Rang 1 ausgewählt. Stand und Messdaten bleiben unverändert. | |
| 12n | In der Testdatenbank dem ersten Vorschlag eine Notiz geben und **Spricht dagegen** wählen. App neu starten, denselben Vergleich öffnen. Dann **Unklar** speichern und **Ergebnis zurücksetzen** wählen. | Die Ursache bleibt beim Sortieren ausgewählt. Der gespeicherte Gegenbefund und die Notiz erscheinen nach dem Neustart. „Unklar“ stellt die Bewertung der Messwerte wieder her. Zurücksetzen entfernt Ergebnis und Notiz. Die Standnummer bleibt gleich. | |
| 12o | In der Testdatenbank die erste Ursache mit **Stützt die Ursache** bewerten. Unter **Nächster Prüfschritt** auf **Ursache auswählen** klicken. Die übrigen Ursachen mit **Unklar** bewerten. | Die Empfehlung nennt eine andere Ursache mit Begründung. Die Auswahl wechselt erst auf Klick. Die neue Eingabe enthält keine alte Notiz. Nach der letzten Prüfung stehen ein Vorschlag für zusätzliche Daten und keine weitere Auswahltaste im Feld. | |
| 12p | Einen Vergleich mit offenen Prüfungen wählen und den Prüfplan starten. Eine Notiz und ein Ergebnis speichern. App neu starten, denselben Vergleich öffnen und den Prüfplan fortsetzen. In der Ursachenliste einen Befund zurücksetzen und anschließend alle offenen Prüfungen bearbeiten. | Der Plan beginnt am nächsten offenen Schritt. Jede neue Eingabe startet ohne Ergebnis und Notiz. Das Zurücksetzen öffnet genau eine Prüfung. Am Ende erscheint eine Auswertung ohne weitere Eingabefelder. | |
| 12q | Einen offenen Prüfplan aufrufen. Messwerte und Begründung prüfen, eine Notiz eingeben und **Vorschlag übernehmen** wählen. Das Ergebnis ändern und speichern. In der Ursachenliste den Eintrag zurücksetzen. | Anfangs ist kein Ergebnis gewählt. Übernahme erhält die Notiz und bleibt beim selben Schritt. Nur die gespeicherte Auswahl zählt. Die nächste Prüfung hat ihren eigenen Vorschlag. Nach dem Zurücksetzen erscheint bei gleichem Schritt wieder der ursprüngliche Vorschlag. | |
| 12r | Bei einer offenen Messanforderung **Messung vorbereiten** und **Zur Erfassung** wählen. Eine unvollständige und anschließend eine passende getrennte JSON-Aufnahme prüfen. Bei einem manuellen Wertepaar eine Eingabe korrigieren. Mit **Vorschlag und Notiz aktualisieren** übernehmen und erst dann das Ergebnis auswählen und speichern. | Die App benennt die Lücke. Unpassende Angaben bleiben zur Korrektur offen. Zurück und Abbrechen funktionieren. Erst die bestätigte Notiz ergänzt den Entwurf. Keine Fahrzeugabfrage oder Änderung des Speicherstands. | |
| 12s | Bei einem vermuteten Luftmassenversatz nach oben 60 und 62 g/s mit Quelle und Zeit angeben. Vorschau prüfen, zurückgehen, 85 und 62 g/s prüfen. Abbrechen und erneut erfassen. Nach dem Aktualisieren **Vorschlag übernehmen** wählen und den Messblock in der Notiz entfernen. | Die Vorschau wechselt von **Spricht dagegen** zu **Stützt die Ursache**. Zurück und Abbrechen verwerfen die Vorschau. Die Übernahme befüllt nur die Auswahl. Nach Entfernen des Messblocks erscheint der ursprüngliche Vorschlag ohne Vorauswahl. | |
| 13 | Einstellungen: Sprache Englisch | Leiste und Kopfzeile auf Englisch, auch „Expert view“ | |
| 14 | Einstellungen: Hell/Dunkel umschalten | Alle Texte lesbar, kein weißer Text auf Weiß | |
| 15 | Einstellungen › Lokale Daten: „Als ZIP exportieren …“ | ZIP entsteht, vorhandene Datei wird nicht überschrieben | |
| 16 | Programm schließen und neu starten | Sprache, Thema und Ansicht sind gemerkt | |

## Ergebnis melden

Bei einem Fehler genügen Schrittnummer, ein Bildschirmfoto und die Meldung. Bitte keine Fahrgestellnummer und keine privaten Protokolle teilen.
