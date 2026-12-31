# Änderungen

## Unveröffentlicht nach v0.9.26

- **Tempomat · Aktualität und Zuverlässigkeit** · [Frühere Ergebnisse](Q5-STANDPROTOKOLL.md#wiederkehrende-auffälligkeiten) werden bei jedem Öffnen neu eingeordnet. Bei Gleichstand zählen zuerst das Alter und dann die Art des Nachweises. Zu alte und zukünftige Angaben bleiben als Hintergrund sichtbar.

- **Offline-Tests zum Alter früherer Befunde** · Die Tests prüfen beide Reihenfolgen der Zeitangaben, die Grenzen bei 30 und 90 Tagen sowie den Unterschied zwischen einem bestätigten Gegenbefund und einem Widerspruch. Eine fehlende Aufnahmezeit darf nicht durch die Zündzeit ersetzt werden.

- **Tempomat · wiederkehrende Auffälligkeiten** · Bei gleichem Befundrang berücksichtigt die geführte Prüfung [frühere Gegenproben](Q5-STANDPROTOKOLL.md#wiederkehrende-auffälligkeiten) des Fahrzeugs. Oberfläche, HTML-Bericht und CLI zeigen die beteiligten Startpaare. Bestehende Antworten bleiben erhalten.

- **Offline-Tests zu wiederkehrenden Hinweisen** · Beschädigte Einträge, doppelte Aufnahmezeiten und geänderte Signaldefinitionen dürfen die Rangfolge nicht beeinflussen. Die Tests prüfen außerdem die Wiederaufnahme vorgezogener Fragen und verspätete Ergebnisse bei einem Wechsel der Auswahl.

- **Tempomatprüfung fortsetzen** · [Prüfverläufe](Q5-STANDPROTOKOLL.md) werden ab der ersten Antwort im gewählten Fahrzeugprofil gespeichert. Nach dem Neustart öffnet die Profilwahl die zuletzt bearbeitete Gegenprobe. Andere Vergleiche bleiben einzeln abrufbar. Die erste Speicherung aktualisiert die lokale Datenbank auf Schema 8. Für eine Rückkehr zu älteren Versionen vorher eine Sicherung erstellen.

- **Offline-Tests zum Prüfverlauf** · Neue Prüfungen decken beschädigte Verlaufsdaten, Größenlimits und das nachträgliche Zuordnen zum passenden Fahrzeug ab. Nach einem Neustart öffnet der Test einen älteren Vergleich über die gespeicherte Liste. Ein verspäteter Ladefehler darf die aktuelle Auswahl nicht verwerfen.

- **Geführte Tempomatprüfung** · Aus einer [Gegenprobe am Q5](Q5-STANDPROTOKOLL.md) ordnet OBDetektiv mögliche Ursachen nach Hinweisen und Gegenbelegen. Antworten ändern die nächste Frage. Bei Widersprüchen wird nach einem weiteren Paar gefragt. Die Antworten lassen sich zurücknehmen und mit der aktuellen Einordnung als privates HTML-Blatt sichern.

- **Tempomat** · [Starts mit und ohne Ausfall vergleichen](Q5-STANDPROTOKOLL.md). OBDetektiv wertet 2 bis 32 Standprotokolle aus, schlägt ein Paar mit gleicher Hebelstellung vor und zeigt, welche Beobachtung noch fehlt. Der Vergleich lässt sich als privates HTML-Blatt sichern. Für eine erste Gegenprobe reichen Fahrerangaben.

- **Offline-Tests zum Startvergleich** · Geprüft werden jetzt auch die Auswahl bei unvollständigen Signalen und unbekannten Zündzeiten, die Trennung von Fahrzeugprofilen, mehrere Stopps und der Schutz vorhandener HTML-Dateien. Im Desktop decken die Tests verspätete Dialogergebnisse und den Wechsel zum Standprotokoll ab. Die geführte Prüfung unterscheidet beim Test ein verspätetes Loslassen der SET-Taste von einem fehlenden Signalwechsel und berücksichtigt widersprüchliche Gegenproben. Die Tests prüfen außerdem die Rücknahme jeder zulässigen Antwortfolge in sieben Szenarien und den Umgang mit fehlenden SET-Spuren.

- **Windows-Startmessung** · Die externe Prüfung liest die acht Reiter der Hauptnavigation und ihren Aktivierungszustand gemeinsam aus. Eine zusätzliche Zeitmarke zeigt, wann Windows UI Automation das Fenster dem gestarteten Prozess zugeordnet hat.

- **Diagnoseübersicht** · Die vier Hauptaktionen stehen jetzt mit Erklärung und Status untereinander. Das Hauptfenster benötigt weniger Elemente für die erste Anzeige. Fenstersymbol, Logo und weitere Termindetails folgen nach der Navigation.

- **Offline-Abdeckung** · Neue Prüfungen simulieren die Port- und Treibererkennung auf unterstützten und nicht unterstützten Systemen. Sie unterscheiden fehlerhafte Zugriffe von leeren Listen. Weitere Tests prüfen die Auswahl von JSON-Konvertern, die Trennung gleichnamiger Steuerelemente in mehreren Ansichten, die Zeitabfrage beim Desktopstart und die Längengrenzen von ELM-Antworten. Die Maskierung synthetischer Fahrzeugkennungen wird für alle druckbaren ASCII-Zeichen an jeder der 17 Positionen geprüft. Für alle fünf ELM-Befehle prüfen die Tests außerdem, dass nur vollständige, passende Argumente zur richtigen Operation gelangen. Beim Desktopstart prüfen sie, dass die Windows-Speicherabfrage auf anderen Systemen ausbleibt.

- **Start von .NET und Avalonia** · Der vorbereitete Windows-x64-Desktop verschiebt die zweite Optimierungsstufe von .NET und richtet Win32, Skia und HarfBuzz direkt ein. Die Startpriorität nutzt die Prozesserstellungszeit in UTC. Die JSON-Metadaten für gespeicherte Oberflächeneinstellungen entstehen schon beim Build. Der Starttest erkennt ein ungültiges Fensterhandle nach Ablauf der Wartezeit.

- **Navigation beim Start** · Die Reiter verwenden eine einfachere Vorlage. OBDetektiv lädt das Logo nach der ersten Eingabemöglichkeit und berechnet die Treffer der Funktionssuche erst bei Bedarf. Der neue [Sandbox-Test](DEVELOPMENT-CHECKS.md#cold-start-in-windows-sandbox) trennt den ersten Start von Wiederholungen im selben Gast. Das Fünf-Sekunden-Ziel ist dort weiterhin offen.

- **Kaltstart unter Windows** · Bei vorhandener Datenbank lädt OBDetektiv die Chronik beim Start nur einmal. Die Übersicht und der Batterieverlauf verwenden denselben Speicherstand. Die Zeilen der Chronik werden beim Anzeigen formatiert, die Hilfsprogramme erst bei Bedarf gesucht. Der [Starttest](DEVELOPMENT-CHECKS.md#investigate-slow-windows-launches) erfasst auf Wunsch auch CPU-Zeit, Seitenfehler und die systemweite Ein- und Auslagerung von Speicherseiten.

- **Start bei knappem RAM** · Unter Windows nutzt OBDetektiv bei höchstens 2 GiB verfügbarem physischem Speicher oder einem festen Arbeitsspeicherlimit bis 160 MiB für diesen Start die Softwaredarstellung. Die Frist für die erhöhte Startpriorität beginnt jetzt mit der Prozesserzeugung durch Windows. Der [Lasttest](DEVELOPMENT-CHECKS.md#startup-with-limited-ram) kann den Arbeitsspeicher des Testprozesses begrenzen und misst dessen Speicherbedarf.

- **Navigation bei hoher CPU-Last** · Die acht Standardreiter und die vier Diagnoseaktionen sind vor den Detailkarten der Übersicht bedienbar. Wer gleich die Seite wechselt, lädt die Karten erst bei der Rückkehr zur Übersicht. Die erhöhte Windows-Startpriorität bleibt bis zur ersten Bedienung oder bis zum Ablauf des Fünf-Sekunden-Timers aktiv. Der optionale [Lasttest](DEVELOPMENT-CHECKS.md#windows-x64-startup) misst die CPU-Auslastung während jedes Starts und prüft auch den langsamsten Lauf.

- **Start unter Windows x64** · Die Navigation und die Übersicht verwenden kompilierte Datenbindungen. Die Funktionssuche und der Wiederherstellungshinweis entstehen erst beim Einblenden. Die Simulation des virtuellen Fahrzeugs und die JSON-Vorlagen werden erst beim ersten Zugriff berechnet. Auch die Windows-x64-Pakete enthalten jetzt vorkompilierten Desktop-Code.

- **Lokale Sicherungen** · Die schreibgeschützte Prüfung erkennt verletzte Wertebereiche in den Schemata 1 bis 7. Ungültige Datentypen in Kontrollmessungen, auch bei Zeitangaben und Kontext, verhindern das Anlegen einer Sicherung.
- **Standtest-Simulation** · Ein späterer erwarteter Stopp kann eine widersprüchliche erste Adapterprobe nicht mehr verdecken.
- **Import und Desktop** · Elf Lesewege nutzen dieselbe begrenzte Momentaufnahme. Wächst oder schrumpft eine Datei beim Einlesen, bricht der Import ab. Der Desktop verwirft auch dann eine verspätete Antwort, wenn sich die Treiberregistrierung unter derselben Kennung geändert hat.
- **Offline-Tests** · Die neue CLI-Suite prüft Bestätigungen, Bindungen, Messgrenzen, serielle Rahmen und die Verarbeitung von Antworten im Speicher. Die Windows-Prüfung zählt alle fünf Module zusammen. Die [Zweigprüfung](CODEX-STATUS.md) dokumentiert die Grenzen der Simulation.
- **Offline-Fehlerfälle** · Neue Tests prüfen die feste PID-00-Abfrage mit simulierten Treiberfunktionen. Sie kontrollieren Filter, ungültige Antwortgrenzen und die Freigabe nach Fehlern. Weitere Fälle betreffen unbewertbare Verläufe, fehlende Berichtsgrundlagen, die Trennzeichenauswahl beim CSV-Import und bereits abgeschlossene Datenbankabfragen.
- **Offline-Abdeckung** · Weitere Tests prüfen Zeit- und Rechengrenzen, fehlende Phasen und unvollständige Messwertpaare. Der Desktop prüft die Zuordnung von Entwürfen, Berichten und Fahrzeugprofilen sowie die Auswahl der Darstellung bei fehlenden Windows-Speicherauskünften.
- **Offline-Grenzfälle** · Neue Tests prüfen Druckpaare mit fehlenden oder versetzten Zeitstempeln, unterbrochene Messkurven und unvollständige Identitätsantworten. Die Desktop-Tests unterscheiden fehlende Empfehlungen, leere Befunde und nicht verfügbare Zusatzdaten. Die Treiberliste wird mit einem simulierten Schlüsselbaum geprüft.
- **Offline-Prüfungen** · Verkürzte Antworten liefern auch bei einer fehlerhaften Längenangabe für eine bekannte Mode-01-Kennung keinen Messwert. Beim Tempomatvergleich bleibt eine fehlende Spur als Lücke sichtbar. Neue Tests prüfen unter anderem Zeitstempel, beschädigte lokale Einträge, den Wechsel des Termins während des Berichtsexports und die Portauswahl anhand synthetischer Registrierungen.
- **Offline-Sonderfälle** · Neue Prüfungen simulieren eine belegte oder verwaiste Adaptersperre, verschwindende Treibereinträge, unvollständige Gateway-Antworten und ungültige Messwertlisten. Ein Neustarttest stellt sicher, dass ein später erfasster Freeze Frame im Werkstattbericht nicht einem früher gelesenen Fehlerspeicher zugeordnet wird.
- **Testprofile und Prozessfehler** · Die C#-Prüfungen verwenden einen eigenen temporären Datenordner. Die Tests prüfen die Zuordnung eines Timeouts zum Prozessjournal, fehlerhafte Statusprozesse mit gültiger Ausgabe und den Erhalt der beim Desktopstart vorgegebenen Prozesspriorität.

- **Lokale Belegdateien** · OBDetektiv weist Windows-Freigabepfade und benannte Datenströme auch unter Linux zurück.

- **Warmlaufanalyse** · Liegt im abschließenden Fünf-Minuten-Fenster nur ein Messzeitpunkt vor, bleibt der Temperaturanstieg offen. Eine Messlücke kann damit kein vermeintliches Temperaturplateau begründen.
- **Offline-Tests** · Neue Prüfungen decken unter anderem fehlende Signalphasen, Aussetzer beim Aufzeichnen, die Tagesgrenze der Demoaufnahme und Konflikte beim Speichern von Profileinstellungen ab. Die lokale Messung erfasst alle 13 Neustartphasen.

- **Automatische Neubewertung** · Nach einer aktuellen Kontrollmessung zeigt der Prüfplan die bisherige und die erwartete Zuverlässigkeit. Beim Speichern des Ergebnisses übernimmt das Fahrzeugprofil die bestätigten Kanäle. Auch Druckpaare lassen sich direkt aus einer passenden Datei prüfen. Die erste gespeicherte Kontrolle erweitert die Datenbank auf Schema 7. Vor einem Wechsel zurück zu einer älteren Version ist eine Sicherung aus der Zeit vor dem Upgrade erforderlich.

- **Kontrollmessung im Prüfplan** · Bei Lücken oder einem mindestens 90 Tage alten Beleg benennt der Prüfplan die betroffenen Messwerte und führt durch eine separate Kontrollmessung. Für ein Druckpaar weist er auf den Zeitbezug beider Werte hin. Das Prüfergebnis bleibt bis zur eigenen Entscheidung offen.

- **Messmöglichkeiten im Fahrzeugprofil** · Der Prüfplan erkennt Basiswerte, Zusatzwerte und zeitgleiche Druckpaare aus passenden Messreihen. Bei gleichem Nutzen zählen Aktualität und Wiederholbarkeit der benötigten Kanäle. Kopien, überlappende Aufnahmen und wiederhergestellte Stände erhöhen die Anzahl nicht. Historische oder lückenhafte Belege geben keinen Vorrang. Desktop und CLI zeigen den Speicherstand und den Messrahmen. Manuelle Auswahl und Zeitbudget bleiben verbindlich.

- **Offline-Prüfungen** · Zusätzliche Tests prüfen unter anderem Zeitschranken beim Adapteraufbau, unvollständige Bordprüfungen, widersprüchliche Signalphasen, fehlende Verlaufsdaten und die Zuordnung von Messreihen im Desktop. Die Profiltests lesen alle 64 Kombinationen der Messquellen erneut ein und prüfen, dass unzulässige Eingaben die gespeicherten Werte unverändert lassen.

- **Kurzbericht und Werkstatttext** · Ist die Zwischenablage nicht verfügbar, ersetzt ein Hinweis die frühere Erfolgsmeldung. Bei einem Schreibfehler zeigt der Desktop den Grund für den betroffenen Text an.

- **Prüfplan je Fahrzeugprofil** · Zeitbudget und Messquellen bleiben über Termine und Neustarts hinweg erhalten. Die erste gespeicherte Abweichung von den Standardwerten erweitert die lokale Historie auf Schema 6. Vor dem Wechsel kann eine private Sicherung für ältere Programmstände sinnvoll sein. Die CLI unterstützt `history countercheck-settings` zum Anzeigen, Ändern und Zurücksetzen.

- **Gegenproben in der CLI** · `--available` weist auch unbekannte numerische Werte in Quellenlisten zurück. Eine ungültige Auswahl lässt gespeicherte Prüfergebnisse unverändert.

- **Batterietest** · Bei einer unterbrochenen Verbindung bleibt der Abbruch auch ohne Antwortbytes erkennbar. Frühere Messwerte bleiben erhalten. Eine leere Messreihe nach erfolgreicher Adapterprüfung oder ein unbekannter Antwortstatus kann keinen erfolgreichen Test mehr vortäuschen.

- **Prüfzeit und verfügbare Messquellen** · Der Prüfplan schätzt den Aufwand für jede Gegenprobe. Er empfiehlt die passende Gegenprobe mit dem größten diagnostischen Nutzen und bevorzugt bei gleichem Nutzen die kürzere. Zurückgestellte Aufgaben bleiben mit Begründung sichtbar. Desktop und CLI verwenden dieselben Regeln.

- **Gegenproben nach Nutzen ordnen** · Der Prüfplan empfiehlt die nächste Gegenprobe und zeigt, wie sich die beiden möglichen eindeutigen Antworten auf die Rangfolge auswirken würden. Fehlende Vergleichswerte und gleichwertige Alternativen bleiben sichtbar. Die CLI liefert Priorität, Begründung und die Kennung der Empfehlung.

- **Gezielt nachprüfen** · Bei unklaren oder widersprüchlichen Ergebnissen schlägt der Prüfplan weitere Gegenproben vor. Du siehst den Anlass, die Messaufgabe und die passende Erfassung. Du kannst einen abgeschlossenen Schritt erneut prüfen und sein Ergebnis nach Bestätigung ersetzen. Die CLI unterstützt dieselben Gegenproben.

- **Gegenproben auswerten** · Der Prüfplan aktualisiert den Ergebnisvorschlag bereits in der Vorschau. Bei einer zusätzlichen Messreihe oder einem manuellen Wertepaar zeigt er die entscheidenden Differenzen und Vergleichsschwellen. Zurückgehen oder Abbrechen stellt den vorherigen Vorschlag wieder her. Die CLI liefert die Einschätzung unter `review.suggestion`.

- **Gezielte Messung** · Fehlen Messwerte, zeigt der Prüfplan die benötigten Kanäle, Einheiten und Betriebszustände. Eine zusätzliche JSON-Aufnahme kann direkt geprüft werden. Unabhängige Messwerte und Vergleichsbedingungen lassen sich paarweise dokumentieren. Erst nach deiner Prüfung wird die Gegenprobe als Notiz zum Ergebnis gespeichert. Die CLI unterstützt `history visit-capture`.

- **Messwerte im Prüfplan** · Für den aktuellen Schritt schlagen Desktop und CLI ein Ergebnis vor und zeigen Messwertdifferenzen, Schwellen und fehlende Belege. Im Desktop füllt **Vorschlag übernehmen** die Auswahl aus. Erst beim Speichern ändert sich der Prüfplan.

- **Gegenproben im Desktop und in der CLI** · Die Offline-Prüfungen verwenden dieselben synthetischen Messreihen für beide Oberflächen. Sie prüfen unter anderem fehlende Laststufen, widersprüchliche Druckwerte, doppelte Notizen und den Abbruch der Dateiauswahl. Ein Abgleich mit zwei SQLite-Verbindungen sichert den Schutz vor zwischenzeitlich geänderten Daten ab.
- **Start und Wiederherstellung** · Neue Tests prüfen die Prozesspriorität bei einem Startfehler, den Erhalt eines gespeicherten Termins bei blockierter Wiederherstellungsdatei und einen erneuten Migrationsversuch nach einem Pfadkonflikt.
- **Statische Dateiprüfung** · Für x86, x64 und ARM64 unterscheiden die Tests fehlende Exporte, ungültige Tabellen und ungültige Einzelziele. Die synthetischen Testdateien enthalten keine aufrufbaren Funktionen.

- **Manuelle Prüfergebnisse und Messlücken** · Verlässt man einen Profilvergleich, verschwinden Notiz und Speicherstatus auch bei einer anschließenden leeren Auswahl. Der Warmlaufhinweis für einen ganzen Zehn-Minuten-Abschnitt setzt jetzt vollständige Kühlmittelwerte voraus. Desktop und HTML-Bericht benennen einen einzelnen weiteren Prüfpunkt korrekt.
- **Offline-Tests** · Neue Fälle prüfen die Rangfolge und den Prüfplan bei gemischten Ergebnissen, konkurrierende Änderungen, den Abbruch der Gateway-Simulation und unvollständige Signalfolgen. Für Vorschläge aus Aufzeichnungen prüfen die Tests auch uneinheitliche Gegenproben und fehlende Vergleichswerte. Die Abdeckungsmessung verlangt eine Abschlussmeldung von beiden Testsuiten.

- **Geführter Prüfplan** · Für wiederkehrende Auffälligkeiten zeigt die Versionshistorie jeweils eine Prüfung mit Begründung und Auswertungshilfe. Nach dem Speichern passt sich die Reihenfolge automatisch an. Desktop und CLI zeigen Fortschritt, bisherige Ergebnisse und offene Prüfungen auch nach einem Neustart.

- **Nächster Prüfschritt** · Desktop und CLI empfehlen zu jeder wiederkehrenden Auffälligkeit eine offene Prüfung mit Begründung. Sind alle Ergebnisse erfasst, zeigen sie, welche zusätzlichen Belege zur Eingrenzung fehlen.

- **Prüfergebnisse** · In der Versionshistorie und per `history visit-check` lassen sich stützende, widersprechende und unklare Ergebnisse mit einer Notiz speichern, korrigieren oder zurücksetzen. Die Rangfolge wird neu berechnet. Der erste gespeicherte Befund erweitert die lokale Datenbank auf Schema 5. Ältere Programmstände bis Schema 4 können sie danach nicht mehr öffnen.

- **Offline-Tests** · Neue Prüfungen unterscheiden fehlende, abgebrochene und vollständige Messungen. Sie prüfen außerdem das Verhalten bei Profilwechseln, beim Wiederöffnen gespeicherter Termine und bei widersprüchlichen Messreihen. Weitere Fälle betreffen unvollständige Gateway-Spuren, die CSV-Vorschau, beschädigte Datenbanken und ungültige CLI-Eingaben.

- **Ursachen nach Plausibilität** · Für wiederkehrende Auffälligkeiten ordnen Desktop und CLI die Erklärungen nach Beleglage. Jede Ursache hat eine Begründung, einen gezielten Prüfschritt und eine Einordnung des Ergebnisses. Gleich gut belegte Ursachen teilen sich einen Rang.

- **Wiederkehrende Auffälligkeiten** · Die Versionshistorie erkennt gleichgerichtete Abweichungen beim selben Referenzmanöver in mehreren Messreihen. Sie zeigt mögliche Ursachen, Gegenbefunde, Treffer und nächste Prüfschritte. Optional lassen sich die letzten Stände mehrerer Termine desselben Profils vergleichen. Die CLI unterstützt `history visit-recurrences`.

- **GRA-Zyklen** · Wird die Bestätigung während der Dateiauswahl zurückgezogen oder der Entwurf ersetzt, schreibt der Desktop die alte Datei nicht mehr. Eine neue Bestätigung bleibt für den aktuellen Entwurf erhalten.
- **Offline-Prüfung** · Zusätzliche Desktop-Tests prüfen unter anderem Terminwechsel während eines Exports, Abbrüche während der CSV-Prüfung, Messlücken in Diagrammen, beschädigte lokale Verläufe und ausbleibende oder widersprüchliche Antworten des Diagnoseprozesses.

- **Diagnostischer Manöververgleich** · Die Versionshistorie hebt auffällige Messgrößen hervor und zeigt die Vergleichsschwelle, die Mediandifferenz und den nächsten Prüfschritt. Hinweise unterscheiden veränderte Fahrbedingungen und mögliche Einzelspitzen von einer Verschiebung beider Kennwerte. Die CLI liefert dieselbe Bewertung mit `--maneuvers NUMBER`.
- **Fahrzeugprofil** · Die Hubraumerkennung liest jetzt auch Angaben wie `1968 cm³ TDI`. Unlesbare Zahlenfolgen bleiben unbekannt.
- **Offline-Prüfung** · Neue Tests prüfen widersprüchliche Referenzscans, beschädigte Terminversionen, den Vergleich von Fahrmanövern und den Umgang mit abgebrochenen Messungen. Die Oberfläche behält eine vollständige frühere Lesung mit einem Hinweis auf den fehlgeschlagenen Folgeversuch.
- **Diagnosedaten** · Unvollständige ELM-Antworten und widersprüchliche Zeitangaben werden beim Einlesen abgewiesen. Nach einer ungültigen Mode-03-Antwort bleibt sichtbar, dass keine Aussage über Fehlerfreiheit möglich ist.
- **Wartungsplan und Berichte** · Nicht darstellbare Folgetermine werden beim Bearbeiten erkannt. Das Fahrdiagramm entfällt bei unbrauchbarer Achsenskalierung. Die gespeicherten Werte bleiben erhalten.
- **Offline-Tests** · Synthetische Antworten prüfen die Desktop-Freigaben, den Abbruch und die feste Reihenfolge der Motorabfragen. Weitere Tests decken unter anderem fehlende Messwerte, Zündzyklen, lokale Datenbankeinträge, Archivgrenzen und die CLI ab.

- **Start unter Windows** · Beim Öffnen entsteht zunächst nur die Übersicht. Weitere Seiten werden beim ersten Aufruf erstellt und behalten ihren Zustand. Für Windows x64 bereitet `.\start.ps1 -Prepare` einen lokalen ReadyToRun-Build vor. [Startzeiten messen](DEVELOPMENT-CHECKS.md#windows-x64-startup).
- **Fahrzeughistorie** · Fehlt der letzte Status der Motorkontrollleuchte, bleibt er unbekannt. Ein Zähler an seiner Messgrenze liefert keinen Beleg für einen Rückgang oder eine Abweichung vom Kilometerstand.
- **Freigaben** · Abwählen und Wechseln des ELM-Anschlusses verwerfen auch die Zustimmung zu Live-Messung, Batterietest und Fahrzeugdaten. Die Offline-Prüfungen decken den Bindungswechsel, fehlerhafte gespeicherte Beobachtungen, unterbrochene Antworten, CSV-Grenzen, fehlende Signalphasen und ungültige CLI-Argumente ab.

- **Datenqualität und Dateischutz** · Beim Wechsel des Historieneintrags verfällt eine Löschbestätigung. ZIP-Export, Messwertanalyse und Werkstattbericht lassen bestehende Ziele unangetastet. Die ELM-Anzeige kennzeichnet auch simulierte Fehler als Simulation.
- **Messungen und CLI** · Fehlende Anfangswerte beim Batterietest ergeben keinen Spannungsbefund. Relative CSV-Zeiten gehen in die Erkennung des Dezimalzeichens ein. Die CLI erstellt leere Referenzvorlagen ohne erfundene Aufnahmezeit und schreibt umgeleitete Hilfe in UTF-8.
- **Offline-Prüfung** · Zusätzliche Tests für Arbeitsabläufe, Datei-Dialoge, Ablehnungen und Neustarts. Die [Prüfanleitung](DEVELOPMENT-CHECKS.md) beschreibt die separate CLI-Abdeckung, die lokale Prüfung der Git-Historie und das vollständige Dateiinventar des Windows-ZIPs.

- **[Termine und Nachprüfung](TERMINE-UND-NACHPRUEFUNG.md)** trennen den aktuellen Befund vom Adapterzustand. Beim Profilwechsel, bei einer Teillesung oder nach einem Abbruch bleibt die bisherige vollständige Lesung dem richtigen Termin zugeordnet. Neue Batterie-Verläufe sind profilbezogen. Geänderte Termine mit und ohne Profil werden automatisch lokal gesichert. Beim Schließen wartet die App auf ausstehende Schreibvorgänge und warnt bei Fehlern. Nach einem unerwarteten Ende bietet die App beim nächsten Start den zuletzt aktiven gespeicherten Termin zur Wiederherstellung an. Überspringen belässt den Termin in der Liste unter „Berichte & Replay“. Beim nächsten Speichern eines Termins wechselt die Fahrzeugakte auf Schema 4. Die Versionshistorie bietet eine Vorschau und zeigt die Unterschiede zwischen zwei Ständen nebeneinander. Die CLI unterstützt `history compare-visit` mit optionalen Detailwerten. Wiederherstellen erzeugt einen neuen Stand im selben Termin. Unveränderte Datenblöcke werden im Archiv eines Termins nur einmal gespeichert. Frühere Messungen bleiben gekennzeichnet. Die CLI kann gespeicherte Termine auflisten, zusammenfassen und nach ausdrücklicher Bestätigung mit vorheriger Datensicherung einzeln löschen.
- **Zeitlicher Vergleich** · Die Versionshistorie ordnet Messrahmen automatisch nach der Zeit seit Messbeginn zu. Alternativ sind UTC und die ursprüngliche Reihenfolge wählbar. Bei unterschiedlichen Messintervallen lassen sich Einzelwerte über **Nur Zeitpaare** ausblenden. Die CLI unterstützt `--align` und `--paired`.
- **Fahrmanöver und Betriebszustände** · Die Versionshistorie erkennt vergleichbare Abschnitte auch bei unterschiedlicher Reihenfolge und Abtastrate. Beginn, Dauer, Tempo und Mittelwerte stehen nebeneinander. Abschnitte ohne Gegenstück und fehlende Werte bleiben erkennbar. Die CLI unterstützt `--maneuvers [NUMBER]`.
- **Messdetails** zeigt im Standvergleich alle geänderten, hinzugekommenen und entfallenen Messwerte mit Zeit und Qualität. Ein Filter und die Seitenwahl helfen bei langen Aufzeichnungen. Die CLI liefert mit `history compare-visit` und `--series PAGE` bis zu 20 Unterschiede je Seite.
- **Übersicht und Signalmonitor** zeigen den nächsten Prüfschritt, Gegenbefunde, fehlende Phasen und die Vergleichbarkeit mehrerer Zündzyklen. Zeitversetzte Druckwerte bilden kein gemeinsames Paar. Vorhandene Antwortzeiten und der Grund einer unterbrochenen ELM-Reihe bleiben im Messformat erhalten.
- **Verbrauch und Nachprüfung** nutzen Zeitintervalle, belegte Lastbereiche und passende Betriebsbedingungen. Eigene Referenzfahrten und Chronikfilter ergänzen die Auswertung. Ein bestandener Bordtest gilt nicht als Reparaturbeweis.
- **Oberfläche und CLI** verwenden getrennte Analyse- und Berichtsansichten, gemeinsame Optionsprüfung für Berichte und Thermostat sowie gruppierte Hilfe. Neue Berichts- und Messungsexporte überschreiben keine Dateien. Der CSV-Export aus der App und der CLI ersetzt die Rohdatenspalte durch die optionale UTC-Antwortzeit.

- **Fehlerverlauf und Chronik** zeigen bei fehlenden Vergleichslisten einen offenen Befund. Unvollständige Abfragen bleiben in den Berichten sichtbar. Beim Laden der privaten Verläufe werden dort abgelegte Simulationen und ungültige Einträge übersprungen.
- **Messwertauswertung** verarbeitet kurze Spannungsreihen ohne Ausnahme und vergleicht nur zusammengehörige Druckpaare. Die Messwertprüfung verwendet einen indizierten PID-Katalog. Der größte Temperaturabfall nach dem Warmlaufen wird in einem Durchgang bestimmt.
- **Thermostat und Bericht** zeigen einen Gegenbefund, wenn die Temperaturkurve einen gespeicherten Hinweis nicht bestätigt. Bei unvereinbaren Vorher-/Nachher-Messungen bleiben die Einzelwerte sichtbar und der Trend entfällt. Übersicht und HTML-Bericht verwenden dieselbe fachliche Auswertung.
- [Windows-Prüfung und Produktvergleich vom 26. Dezember](REVIEW-2026-12-26.md) mit Laufzeitmessungen, Grenzen der Terminzuordnung und nächsten Schritten für die Fehlereingrenzung.

- **Einstieg und Tests** · Zweisprachiger Schnellstart mit animiertem SET-Beispiel und Kompatibilitätsübersicht. `dotnet test` startet alle drei Offline-Programme. CI prüft die Anleitungen, zusätzliche CLI-Fälle, den Windows-Ablauf und die Codeabdeckung. [Entwicklungsanleitung](DEVELOPMENT-CHECKS.md)
- **Paketprüfung** · Lokaler Standard und Workflow verwenden Preview 7. Der [geprüfte Entwurf](WINDOWS-PREVIEW-7-REVIEW.md) bleibt unveröffentlicht. Pull Requests prüfen das Paket ohne Schreibrechte oder ZIP-Upload.

- **GitHub-Auftritt:** README auf Deutsch und Englisch mit Funktionsübersicht und neuen Bildschirmfotos. Die Anleitungen zum Tempomatbeispiel führen jetzt auch in der einfachen Ansicht zum Ziel. SECURITY und CONTRIBUTING an das öffentliche Repository angepasst.
- **Windows-Vorschau über GitHub Actions:** Ein [Workflow](WINDOWS-PREVIEW.md#mit-github-actions-bauen) baut und prüft das ZIP. Einen Release-Entwurf legt er nur nach ausdrücklicher Auswahl an.
- **Sensorabgleich bei Zündung an:** Enthält eine Aufzeichnung Messungen mit stehendem Motor, prüft die Auswertung, ob Saugrohrdruck und Luftdruck gleich sind und ob Kühlmittel, Ansaugluft, Außen- und Öltemperatur nach langer Standzeit zusammenpassen. Tipp: Aufzeichnung mit Zündung an starten, kurz warten, dann den Motor anlassen.
- **Diagnosebericht: Kurve Kühlmittel und Geschwindigkeit:** Bei Aufzeichnungen während der Fahrt zeigt der Bericht zusätzlich eine Kurve mit vergrößerter Kühlmittelskala neben der Geschwindigkeit. So sieht man sofort, ob die Temperatur bei schneller Fahrt fällt (typisch für ein offen hängendes Thermostat). Fehlende Werte unterbrechen die Linie, sie werden nicht als 0 gezeichnet.
- **Helles Design korrigiert:** Die Knöpfe der vier Schritte auf der Übersicht waren im hellen Design kaum lesbar (dunkle Schrift auf dunklem Grund); jetzt in beiden Designs weiße Schrift auf eigenem Grund, auch beim Überfahren. Die Seitennavigation links hat in beiden Designs mehr Kontrast.
- **Kurzbericht zum Kopieren:** Auf der Berichtsseite kopiert „Kurzbericht kopieren“ das Wichtigste des Termins als Text: was zuerst zu tun ist (mit nächstem Schritt), die Fahrt, was unauffällig war, fällige Wartung, was nicht geprüft wurde, und deine Notizen. Fahrgestellnummern werden ausgeblendet.
- **Mehr Fehlercodes mit Klartext:** 17 neue allgemeine Codes, vor allem rund ums Kühlsystem (P0217 Überhitzung, P2181 Kühlsystem, P0597–P0599 Thermostat-Heizung, P0526 Lüfter) und Diesel (Partikelfilter P2003, P244A/P244B, Abgastemperatur P2032/P2033/P2080/P2081, Glühkerzen P0382, AGR P0409, Wasser im Kraftstoff P2264, Zylinder 1 P0263). Partikelfilter-Codes mit Buchstaben (P244A …) bekommen jetzt auch Dringlichkeit und passende Prüfung.
- **Fehlercode nach Stichwort suchen:** Im Feld „Fehlercode nachschlagen“ geht jetzt auch ein Wort, etwa „Thermostat“ oder „Lambda Bank 2“. Groß-/Kleinschreibung und ä/ae sind egal; gezeigt werden nur Codes mit eigenem Text.
- **Aktuelle Werte als Kacheln:** Über den Diagrammen zeigt die Live-Seite jeden Messwert als große Kachel (Kühlmittel, Geschwindigkeit, Drehzahl und Spannung zuerst), deutsch formatiert, farbig markiert bei Kühlmittel und Spannung. Fehlende Werte stehen als „—“ mit Grund da.
- **Fahrtübersicht wie ein Bordcomputer:** Bei Aufzeichnungen während der Fahrt stehen Strecke, Fahr- und Standzeit, Schnitt- und Höchstgeschwindigkeit, Anteil Stadt/Landstraße/Autobahn, Kühlmittel nach dem Warmlaufen und mit PID 5E der verbrauchte Kraftstoff. Lücken in der Aufzeichnung werden nicht geschätzt, sondern genannt.
- **Diagnosebericht mit Wartung:** Überfällige und bald fällige Punkte aus dem Wartungsplan stehen im Bericht; ohne Einträge entfällt der Abschnitt.
- **Fehlercode-Karten mit Verlauf:** Ist ein Code schon bei früheren Lesungen aufgetaucht, sagt die Karte, ob er neu ist, bleibt, wiedergekommen ist oder sich verfestigt hat.
- **Datenschutz:** Fahrgestellnummern, die in eigenen Texten stehen (Profilname, Archivtitel, Wartungseinträge, Notizen), werden in Diagnosebericht, Fahrzeugakte, Fallbericht, Standprotokoll und Werkstattnotiz durch „[Fahrgestellnummer ausgeblendet]“ ersetzt.
- **Hinweis beim Eintippen:** Steht im Profilnamen, im Fahrzeugfeld oder in den Notizen des Berichts eine Fahrgestellnummer, erscheint ein Hinweis, dass sie beim Speichern ausgeblendet wird.
- **Übersicht:** Die Knöpfe der vier Schritte stehen auf gleicher Höhe.
- **Übersicht:** Jeder der vier Schritte zeigt, was bei diesem Termin schon erledigt ist (✓ mit Uhrzeit, ◐ nur Beispiel, ○ noch offen).
- **Fahrzeugakte als HTML:** Wartungsstand, Chronik, Fehlerspeicher-Verlauf und Fahrzeugdaten-Verlauf eines Profils in einer Datei zum Aufheben oder Weitergeben (Fahrzeughistorie → „Fahrzeugakte speichern“). Ohne Fahrgestellnummer.
- **Kilometerstand-Plausibilität:** Fahrzeugdaten prüfen, ob die Strecke seit dem Löschen oder mit Motorleuchte größer ist als der Kilometerstand des Motorsteuergeräts (PID A6). Ohne A6 wird der Abgleich mit dem Tacho genannt.
- **Vergleich mit OBDeleven (Lese-Seite), übernommen nur als Idee:**
  - „Mein Fahrzeug“ auf der Übersicht statt der Demo-Karten: gewähltes Profil, letzte Fahrzeugdaten mit Kilometerstand, letzter Fehlerspeicher, letzter Batterietest, fällige Wartung.
  - Wartungsplan je Fahrzeug mit Erinnerungen (überfällig, bald fällig, in Ordnung) nach Kilometern und Monaten; Kilometerstand aus der letzten Lesung (PID A6) oder von Hand; „Heute erledigt“. Intervalle sind Beispielwerte, keine Herstellerangaben.
  - Chronik je Fahrzeug: Fahrzeugdaten, Fehlerspeicher (mit neu/nicht mehr gespeichert), Batterietests, Wartungsnotizen und Archiv in einer Liste, neueste zuerst.
  - Nicht übernommen: Scan aller Steuergeräte (erst nach Nachweis am Q5), Fahrgestellnummer-Abfrage, Codierung, Anpassungen, One-Click-Apps, Fehler löschen.
- **Bedienung:** Profilfelder beschriftet, Sprungleiste auf der Fahrzeughistorie.
- **Vergleich mit anderen Programmen (Car Scanner, OBD Auto Doctor, Carly), übernommen nur als Idee:**
  - Dringlichkeit je Fehlercode: „Sofort anhalten“, „Bald in die Werkstatt“, „AU-relevant“, „Kann warten“; Herstellercodes „unbekannt“, nie geraten. Im Fehlerspeicher als farbige Karten, dringendste zuerst; auch im Gesamtbild und Bericht.
  - „Text für die Werkstatt kopieren“: Codes mit Status und Dringlichkeit, Freeze Frame in Worten und passende Messungen als Klartext, ohne Fahrgestellnummer.
  - Verbrauch wie ein Bordcomputer während einer Fahrtaufzeichnung: gemessen mit PID 5E (neu im erweiterten Live-Satz), beim Benziner ohne 5E aus der Luftmasse geschätzt, beim Diesel ohne 5E bewusst nicht. CSV-Import erkennt „fuel rate“ in l/h.
- **Bedienung:** Sprungleisten auf den langen Seiten Live-Daten und Fehlerspeicher; Diagramm-Kennzahlen im deutschen Zahlenformat statt „88.00“.
- **Fehlercode-Verlauf über mehrere Termine** · Jede echte Fehlerspeicher-Lesung wird lokal beim Fahrzeugprofil abgelegt (ohne Fahrgestellnummer, nie Simulationen). Der Vergleich zeigt je Code: neu, bleibt, nach dem Löschen wiedergekommen, von anstehend zu bestätigt verfestigt, verschwunden. Eine nicht gelesene Liste zählt nie als „kein Fehler“. Im Reiter Fehlerspeicher, im Gesamtbild und im Bericht; Beispiel ohne Auto über vier Termine.
- **Freeze Frame verständlich** · Der Freeze Frame wird jetzt gedeutet statt nur aufgelistet: Motor kalt, im Warmlauf oder warm; Leerlauf, Fahrt mit wenig, mittlerer oder hoher Last; dazu Hinweise passend zum Code (z. B. P0128 bei zügiger Fahrt unter 80 °C → passt zu offenem Thermostat; P0171 mit starker Anfettung im Leerlauf → eher Falschluft, unter Last → eher Kraftstoffversorgung) und wie man die Bedingungen nachstellt. Fehlende Werte werden nicht geraten. CLI `freeze-story`.
- **Vom Fehlercode zur passenden Prüfung** · Zu gelesenen Codes nennt der Reiter Fehlerspeicher die Messung in OBDetektiv, die den Fehler eingrenzt (z. B. P0128 → Thermostat-Prüfung, P0299/P0101/P0401 → Volllastfahrt, P0171/P0087/P0300 → Leerlauf mit erweiterten Werten, P0562 → Batterietest, P0571 → Tempomat), mit Knopf „Einstellen“, der die Messung nur vorbereitet. Auch im Gesamtbild, im Nachschlagefeld und im Bericht. Herstellercodes bekommen keine geratene Prüfung. Beispiel ohne Auto mit vier Codes; CLI `dtc-guide`.
- **Thermostat vorher/nachher** · Zwei Thermostat-Tests nebeneinander, etwa vor und nach dem Tausch: Warmlaufzeiten, Endtemperatur, Ergebnis, Urteil besser/gleich/schlechter mit Hinweis auf abweichende Bedingungen. Reiter Live-Daten, Beispiel ohne Auto, CLI `thermostat-compare`.
- **Gesamtbild** · Die Übersicht zeigt oben alles dieses Termins in einer Liste, das Dringendste zuerst: Fehlercodes (bestätigt/permanent auffällig, anstehend zu beobachten), Fahrzeugdaten, Live-Auswertung, Thermostat, Batterie und Verlauf. Darunter, was geprüft wurde und was noch fehlt, damit eine leere Liste nie als „alles gut“ missverstanden wird. Der Diagnosebericht hat dazu den Abschnitt „Was zuerst zu tun ist“.
- **Messprotokolle anderer Apps** · Der CSV-Import erkennt Spalten an ihren Namen (Deutsch/Englisch, mit Einheit) und schlägt die Zuordnung vor; Prüfen und Übernehmen bleibt beim Nutzer. Jetzt auch erweiterte Werte (Gemischkorrektur, Öl, Raildruck, AGR, Luftdruck, Außentemperatur) und weitere Einheiten. Ladedruck, GPS-Geschwindigkeit und Sollwerte werden nie als OBD-Werte übernommen. CLI `csv-suggest`.
- **Luftmassen-Prüfung** · Vergleicht die gemessene Luftmasse mit dem, was der Motor bei Drehzahl, Saugrohrdruck, Ansauglufttemperatur und Hubraum ansaugen müsste (Liefergrad, übliche Faustregel 65–110 %). Erkennt einen verschmutzten oder falsch messenden Luftmassenmesser und Falschluft. Hubraum kommt aus dem Fahrzeugprofil (z. B. „2.0 TDI“), ohne Hubraum keine Bewertung. Beim Diesel mit offener Abgasrückführung nur grobe Einordnung, genau bei Volllast.
- **Ladedruck unter Last** · Bei Fahrtaufzeichnungen: Saugrohrdruck über Umgebungsdruck bei hoher Last (ab 80 %, ab 1800 1/min). Für aufgeladene Motoren (TDI, TFSI, TSI, Diesel) unter 30 kPa auffällig, unter 60 kPa Hinweis, mit Hinweis auf Ladeluftschläuche und P0299. Bei unbekannter Aufladung keine Bewertung.
- **Beispielfahrten** · Im Reiter Live-Daten „Beispiel Volllastfahrt“ und „Beispiel zu wenig Ladedruck“; `elm-live-lab` jetzt 21 Fälle. CLI `live-review DATEI --motor "2.0 TDI"`.
- **Fix Thermostat-Prüfung** · Eine nur kurze Messung mit warmem Motor ergab „Kein Hinweis auf einen Thermostatfehler“. Das Regelverhalten wird jetzt erst ab 3 Minuten warmer Messung bewertet.
- **Automatischer Oberflächentest** · `tests/OBDetektiv.UiSmoke` öffnet das echte Hauptfenster ohne Bildschirm und geht alle Reiter in einfacher und Expertenansicht, Deutsch/Englisch und hell/dunkel durch, startet alle Beispiele und meldet Ausnahmen, Bindungsfehler und leere Seiten. Eigene Daten bleiben unberührt (temporärer Ordner über `OBDETEKTIV_DATA_ROOT`). Läuft in `validate-offline.ps1` und in der CI. Anleitung für den restlichen Klicktest von Hand: [Klicktest unter Windows](WINDOWS-KLICKTEST.md). **Fix:** Der Knopf „Expertenansicht“ wechselte bei Sprachwechsel nicht ins Englische.
- **`validate-offline.ps1` auch mit Windows PowerShell 5.1** · Programme werden über `System.Diagnostics.Process` gestartet, Fehlertexte auf stderr brechen das Skript nicht mehr ab, alle Protokolle und Testdateien sind UTF-8 ohne BOM. Das Skript nennt zu Beginn die PowerShell-Version.
- **Einfache Ansicht** · Standardmäßig zeigt die App nur noch acht Reiter: Übersicht, Tempomat, Fehlerspeicher, Hardware, Berichte, Live-Daten, Fahrzeughistorie, Einstellungen. Experten- und Entwicklungsansichten blendet die „Expertenansicht“ (oben rechts oder unter Einstellungen) ein; die Funktionssuche schaltet sie bei Bedarf selbst ein. Die Wahl wird gespeichert.
- **Erweiterte Live-Werte** · Die ELM-Live-Aufzeichnung liest auf Wunsch (Standard, ab 2 s Abstand) zusätzlich Gemischkorrektur kurz/lang je Bank, Raildruck, AGR-Soll und -Abweichung, Luftdruck, Außentemperatur und Öltemperatur. Neu: Gemisch-Check (Falschluft, zu fett, Bankunterschied), Öltemperatur-Bewertung und beim Thermostat-Test der Vergleich Öl/Kühlmittel. Drei neue Simulationsfälle (`elm-live-lab` 18). CLI `elm-live … --extended`.
- **Verlauf je Fahrzeug** · Der Verlauf über mehrere Besuche liegt jetzt im Reiter Fahrzeughistorie und wird je Fahrzeugprofil getrennt gespeichert.
- **Fahrzeugprofil in der Bewertung** · Motorart aus dem Profil (z. B. „2.0 TDI“ → Diesel). Der Leerlauf-Saugrohrdruck wird passend bewertet; ein Profil, das nicht zum Steuergerät passt, wird gemeldet. **Fix:** Benziner wurden bisher im Leerlauf fälschlich als auffällig gemeldet, weil nur Diesel-Werte galten.
- **Lokale Daten** · Unter Einstellungen: was gespeichert ist, Export als ZIP, Löschen nach ausdrücklicher Freigabe, Schalter für automatisches Speichern (wird gemerkt).
- **Offene Punkte** mit fehlender Voraussetzung sind in [OFFENE-PUNKTE](OFFENE-PUNKTE.md) beschrieben.
- **Fahrprogramm für offene Selbsttests und Vorcheck Abgasuntersuchung** · Zu jedem offenen Selbsttest (Bereitschaft) ein eigener Hinweis, wie er meist fertig wird, dazu ein zusammengesetztes Fahrprogramm (Kaltstart, Stadt, gleichmäßige Fahrt, Ausrollen) und eine Einschätzung, ob das Fahrzeug aus Sicht der Standarddiagnose zur AU kann. Allgemeine Hinweise, nichts wird zurückgesetzt oder erzwungen. Reiter Fehlerspeicher, Diagnosebericht, CLI `readiness-guide`.
- **Batterie-Verlauf** · Jeder echte Starttest wird lokal gespeichert (Ruhe-, Start- und Ladespannung, Außentemperatur). Die Auswertung erkennt eine über Wochen sinkende Startspannung, wiederholt geringen Ladezustand und wiederholt niedrige Ladespannung. Reiter Live-Daten, CLI `battery-history`.
- **Verlauf über mehrere Besuche** · Jede echte Fahrzeugdaten-Lesung wird lokal im Datenordner abgelegt (abschaltbar, ohne Fahrgestellnummer, Simulationen nie). Die Auswertung erkennt Löschen zwischen Besuchen, sinkenden Kilometerstand (PID A6), auseinanderlaufende Zähler, Leuchte an/aus, nach dem Löschen wiederkehrende Fehler, Selbsttests, die ohne Löschen wieder offen sind, wandernde Gemischkorrektur und Bordprüfungen (Mode 06), die sich über mehrere Besuche ihrer Grenze nähern. Reiter Fehlerspeicher, eigene HTML-Seite und Abschnitt im Diagnosebericht, CLI `vehicle-history`, `history-lab` (5 Fälle).
- **Mehr Fehlercodes im Klartext** · Jetzt 248 allgemeine Codes mit eigenem Text, darunter Tempomat-Bedienung (P0565–P0568, P0576/P0577), Bremslichtschalter, Fahrpedal, Lambdasonden, Glühkerzen, AdBlue/SCR, Öldruck, Generator und Datenbus. Nachschlagefeld im Reiter Fehlerspeicher.
- **Live-Werte über ELM327** · Der Reiter Live-Daten zeichnet über den GD101 bis zu 300 Messungen der Standard-OBD-Werte des Motorsteuergeräts auf (1–10 s Abstand). Rohantworten werden im Supervisor erneut dekodiert. Stopp ohne Wiederholung bei der ersten Störung. 15 Simulationsfälle, CLI `elm-live`, `elm-live-lab`.
- **Automatische Auswertung** · Verständliche Befunde zu Bordnetz/Ladung, Kühlmittel-Warmlauf, Leerlaufruhe, Saugrohrdruck und Datenqualität mit nächstem Prüfschritt (CLI `live-review`). Heuristische, dokumentierte Grenzen, keine Bauteilaussage.
- **Thermostat-Prüfung** · Bewertet einen Kaltstart im Leerlauf: Plausibilität des Kühlmittelgebers (Vergleich mit Ansaugluft und Außentemperatur, −40 °C, Sprünge), Warmlaufzeiten bis 40/60/75/80 °C, Stehenbleiben unter Betriebstemperatur, Abfall im warmen Zustand (bei importierten Fahrdaten mit Geschwindigkeit), Überhitzung und kühlungsbezogene Fehlercodes aus dem letzten Fehlerspeicher-Lesen. Ergebnis als Klartext mit Abhilfe. Voreinstellung 180 × 10 s, vier neue Simulationsfälle, CLI `thermostat-review`, Anleitung [Thermostat prüfen](THERMOSTAT.md).
- **Gebrauchtwagen-Check und Übersicht** · Fahrzeugdaten enden mit einem Satz im Stil eines Gebrauchtwagen-Checks (auffällig / nachfragen / keine Auffälligkeiten im Motorsteuergerät), auch im Bericht. Die vier Schritte der Übersicht führen jetzt zu Fehler und Fahrzeugdaten, Live-Werten mit Thermostat- und Batterietest und zum Diagnosebericht.
- **Fehlercodes im Klartext** · Eigene deutsche Texte mit Hinweis für über 80 häufige allgemeine Codes (Motor, Diesel, Partikelfilter, Bremslicht/Tempomat, Bordnetz, Datenbus). Herstellerspezifische Codes werden nur eingeordnet, nie geraten. In Fehlerspeicher, Fahrzeugdaten und Diagnosebericht, CLI `dtc-info`.
- **Batterie- und Starttest** · Misst 30 s lang etwa fünfmal pro Sekunde nur die Adapterspannung (ATRV), während der Motor gestartet wird: Ruhespannung, Einbruch beim Anlassen, Ladespannung. Kein Steuergerät wird abgefragt. Reiter Live-Daten, Diagnosebericht, CLI `elm-battery`, `battery-lab` (6 Fälle).
- **Vorher/Nachher** · Fahrzeugdaten privat als JSON speichern und später vergleichen: Leuchte, Bereitschaft, zwischenzeitliches Löschen, Bordprüfungen, Softwarestand. CLI `vehicle-data-compare`.
- **Fahrzeugdaten (Standard-OBD)** · Ein Lesevorgang über den GD101 holt alles, was das Motorsteuergerät über die Standarddiagnose anbietet: Motorkontrollleuchte und Bereitschaft der Abgasprüfungen, Strecke, Warmläufe und Zeit seit dem Löschen, über 50 Messwerte aus einem eigenen Katalog (u. a. Raildruck, AGR, Außentemperatur, Öltemperatur, Kraftstoffverbrauch), Freeze Frame zum gespeicherten Fehler, Bordprüfungsergebnisse (Mode 06) und Software-Kennungen (CALID, CVN, Steuergerätename). Die Fahrgestellnummer wird nie abgefragt. Komplexe Werte wie Partikelfilter bleiben Rohdaten, bis ein geprüfter Decoder vorliegt. Abfrageplan aus vorherigen Antworten, Supervisor spielt ihn nach. Klartext-Auswertung inkl. Hinweis auf kürzlich gelöschten Fehlerspeicher. Reiter Fehlerspeicher, Diagnosebericht, CLI `elm-data`, `elm-data-lab` (9 Fälle).
- **Aufzeichnung während der Fahrt** · Die ELM327-Live-Messung kann nach Freigabe des Eigentümers während der Fahrt weiterlaufen (`--confirm-drive-passive`): gleiche lesende Standardwerte und Stopp-Regeln, Start und Auswertung nur im Stand, keine Bedienung unterwegs. Thermostat-Fahrtest 300 × 5 s. Fehlerspeicher und alle übrigen Abfragen bleiben stationär.
- **Diagnosebericht pro Termin** · Unter Berichte entsteht eine eigenständige HTML-Datei mit Zusammenfassung, Fehlerspeicher (bestätigt, anstehend, permanent), Live-Auswertung mit Kühlmittel-/Drehzahl-Diagramm, Thermostat-Prüfung mit Abhilfe und eigenen Notizen. Ohne Fahrgestellnummer und Rohdaten, Simulationen deutlich markiert, im Browser druckbar. CLI `visit-report`.
- **Bedienung** · Übersicht mit „Diagnose in vier Schritten“, ELM327 als Standardverbindung, Demo-Bereiche eingeklappt, [Anleitung für den ersten Test am Q5](Q5-ERSTTEST.md).

- **Neuer Name OBDetektiv** · Das Projekt hieß bisher AutoDiag; wegen eines gleichnamigen anderen Projekts auf GitHub umbenannt. Namensräume, Projekte, Programme, Paket- und Startdateien heißen jetzt OBDetektiv. Der lokale Datenordner wird beim ersten Zugriff einmalig aus `%LocalAppData%\AutoDiag` kopiert, das Original bleibt erhalten. Unverändert bleiben bewusst die Dateiformat-Kennungen `autodiag.*`, die Dateiendung `.autodiag-case.json`, der Werkzeugname `autodiag` in Referenzscans und der Name der Adaptersperre, damit alte Dateien lesbar bleiben und alte und neue Programme nicht gleichzeitig auf den Adapter zugreifen. `AUTODIAG_OPERATION_LOG` wird weiter als Alternative zu `OBDETEKTIV_OPERATION_LOG` akzeptiert.

- **ELM327 · anstehende und permanente Fehlercodes** · Nach gültiger Mode-03-Antwort liest der ELM-Weg einmal Mode 07 (anstehend) und einmal Mode 0A (permanent) von 7E8. Die Ergebnisse stehen getrennt von den bestätigten Codes; „nicht unterstützt“ und „keine Antwort“ bleiben von einer leeren Liste unterscheidbar. Zehn neue Simulationsfälle, Prüfungen für Zeitstempel, Abbruch nach Timeout und Supervisor-Neudekodierung. Noch nicht am Fahrzeug geprüft.

- **[Windows 0.9.27-preview.6](WINDOWS-PREVIEW-6-REVIEW.md)** · Die schlanke Ausgabe verwendet die lokale .NET-10-Laufzeit. `AutoDiag-Start.cmd` prüft die tatsächlichen Hilfsprogramme. Desktop und ELM327 bleiben ohne x86 verfügbar. Der Paketbau kontrolliert die drei Startprogramme, ihre Lizenztexte und die externen Laufzeitvoraussetzungen.

- **Windows-Laufzeit** · [Lizenz- und Herkunftsprüfung](WINDOWS-RUNTIME-REVIEW.md) mit acht Symboldateien, Versionsabgleich für RapidJSON und zlib-ng und dokumentierten Abweichungen für MsQuic. Eine Variante mit separat bereitgestellten Laufzeiten wurde intern geprüft. Preview 4 bleibt unverändert.

- **0.9.27-preview.4 für Windows 11 x64** · Ergänzte [Herkunftsnachweise und Lizenztexte](WINDOWS-NATIVE-REVIEW.md) für native Bibliotheken. Das Paket weist gesonderte Windows-Lizenzbedingungen für sechs Dateien aus. Die Weitergabe bleibt bis zur Klärung der Microsoft-Bedingungen und der weiteren Freigabepunkte offen.

- **0.9.27-preview.3 für Windows 11 x64** · Ergänzte Urheberhinweise und [Herkunftsnachweise](preview/sources.json) im Paket. Der Paketbau stoppt bei ungeprüften NuGet-Archiven. Neue [Datenschutztests](../tools/check_preview_privacy.py) kontrollieren Supportdateien und private Sicherungen mit beiden CLI-Versionen. [Lokaler Prüfbericht](WINDOWS-PREVIEW-3-REVIEW.md). Preview 2 wegen unvollständiger Urheberangaben zurückgestellt.

- **0.9.27-preview.2 für Windows 11 x64** · Aktualisierte Laufzeitbibliotheken für Grafik und SQLite, Lizenzdatei des SQLite-Kerns im Paket. Native Debugsymbole von SkiaSharp und HarfBuzzSharp bleiben im lokalen Buildordner. Die bisherige Vorschau bleibt als Vergleichsstand erhalten.

- **NuGet und Avalonia 12** · Zentrale Versionsverwaltung, Prüfung auf neue stabile Pakete und Sicherheitshinweise vor Windows-Vorschauen sowie im Windows-CI-Job. Avalonia 12.2.2, SkiaSharp 4.159.0, HarfBuzzSharp 15.0.0.100, Microsoft.Data.Sqlite und System.IO.Ports 11.0.1, SQLite 3.55.0 auf .NET 10. Die Buildstatistik von Avalonia ist ausgeschlossen.

- **Windows-Paketprüfung** · Abgleich der Builddateien mit NuGet-Archiven, Signaturen, Lizenzhinweisen und Sicherheitsmeldungen. [Gasttest und offene Befunde zu SQLite und SkiaSharp](WINDOWS-PREVIEW-REVIEW.md).

- **0.9.27-preview.1 für Windows 11 x64** · Lokales ZIP mit .NET-Laufzeit, x86- und x64-Hilfsprogrammen, zweisprachigem Schnellstart, Lizenzhinweisen, Komponentenliste und Prüfsumme. [Paketprüfung und Freigabe](WINDOWS-PREVIEW.md) bleiben vom Entwicklungspaket getrennt. Noch nicht veröffentlicht.

- GD101 V2.3 · Der Datei- und Treiberabgleich zeigt den tatsächlichen x86-Sandbox-Befund für alle zehn Exporte vom 17.12.2026 an. Zusätzliche Adress- und Speicherprüfung vor bestehenden GD101-Kanaloperationen. Getrennte Freigaben bleiben erhalten.

- Die Offline-Treiberprüfung in GUI und CLI zeigt sechs zusätzliche CAN-Exporte getrennt von der Adapterprobe an. Der optionale Windows-Test mit einer eigenen C-Bibliothek prüft die native Aufrufgrenze der simulierten Erstidentifikation auf x86 und x64. Keine neue Live-Funktion.

- **Gateway 19 überwacht simulieren** prüft die Einzelidentifikation mit 1A 9B in einem separaten Prozess. GUI mit Abbruch, CLI zusätzlich mit vier Störfällen. Die neue Offline-Spur für den ersten Dienst unterscheidet unbekannte Framezeiten und gemessene Zeiten. Bisherige zeitgebundene Formate bleiben streng. Der konkrete Audi-Kanal ist offen.

- CLI und Avalonia prüfen eine zusammenhängende [Gateway-Spur](Q5-DIAGNOSEWEGE.md) mit 1A 9F, optionaler Identifikation, Kanaltests und fortlaufenden Sequenznummern. Abgleich des Paars 19 mit dem Aufbau und der Kennung mit einem Q5-Vergleichsstand. Keine Live-Funktion.

- Die [TP-2.0-Prüfung](Q5-DIAGNOSEWEGE.md) liest Zielkandidaten aus dem Kanalaufbau, prüft ein mögliches 48-Byte-Kennungsmuster und vergleicht über die CLI ein eng begrenztes Gateway-Antwortformat. J2534-StdCall-Simulation mit Filterwechsel, Spannungsabfall und Fehlern beim Aufräumen. Kein Laden einer Herstellerbibliothek.

- [Q5 8R · Diagnosewege](Q5-DIAGNOSEWEGE.md) für 19, 03 und 16 mit Quellenabgleich und getrennter Bewertung des ABS. Offline-Prüfung einzelner TP-2.0-Dialoge mit KWP2000, J2534-CAN-Empfangsparser, drei Beispielen, CLI und Avalonia. Keine reale Abfrage oder automatische Übernahme einer Zuordnung.

- **Erstidentifikation ohne CarPort** für die Ziele 19, 03 und 16 als GD101-Offline-Test im Reiter Steuergeräte und über `gd101-id`. Eigene Identitätsaufnahme ohne vorherigen Referenzscan, getrennte Teilbefunde und kontrollierter Stopp bei unbekannter Route. Keine neue Live-Operation.

- **Identifikation vor dem Fehlerspeicher** für die virtuellen Module 03 und 16. Desktop und CLI prüfen die beiden Identitätsfelder vor der UDS-Statusabfrage. Lokale CAN-Aufnahmen lassen sich einschließlich Mehrfachrahmen, Zeitgrenzen und Versorgungsstopps prüfen. Keine neue Hardwareoperation.

- **Tempomat im Reiter Fehlerspeicher** zeigt [getrennte Offline-Befunde für ABS und Lenksäulenelektronik](GRA-MODULBEFUNDE.md). Referenzscan, manuell gemeldete Codes und UDS-Antworten bleiben unterscheidbar. GUI und CLI verwenden dieselbe Auswertung. Der Live-Umfang des GD101 bleibt unverändert.

- **Fehlerspeicher auslesen** bereitet die experimentelle Einzelabfrage bestätigter Standard-OBD-Codes über den GD101 im ELM327-Modus vor. Getrennte Zustimmung, feste Route, zweite Spannungsprüfung, Prüfung mehrteiliger Antworten und privates JSON-Protokoll. Erfolgreiche Ergebnisse erscheinen im Reiter Fehlerspeicher und lassen sich mit eigener Quellenkennung in der Fahrzeughistorie sichern. Die reine Adapterprüfung bleibt ohne Fahrzeuganfrage.

- **OBD-Adapter verbinden** ist auf jeder Seite erreichbar. Die Übersicht trennt den Einstieg zum GD101 vom Demo-Fortschritt. Auf der Hardwareseite stehen Anschlussauswahl und Einzelprobe vor den Simulationen. Die Suche findet auch „OBD Dongle“ und „Adapter verbinden“.

- Das Standprotokoll zeigt offene Prüfschritte je Zyklus und Probe. Ungeklärtes Schließen und Spannungsprobleme bleiben auch gemeinsam sichtbar. Die manuelle GRA-Spannung bleibt von der Adapterreihe getrennt.
- Signalmonitor, CLI und private Prüfblätter ordnen vollständige Auffälligkeiten dem gemeldeten Ausfall, der funktionierenden Gegenprobe oder beiden Zyklen zu. Teilweise bekannte Unterschiede liefern keinen vollständigen Signalweg. Bestehende Eingabeformate bleiben erhalten.

- Die CLI gibt den Worker-Status über einen eigenen kurzen Startpfad aus. Architektur und Nachrichtengröße werden weiterhin zur Laufzeit ermittelt. Die Zeitgrenze für den Status bleibt bei zehn Sekunden.

- [ELM327-Einzelbefunde](ELM327.md) privat sichern, mit den ursprünglichen Antwortbytes abgleichen und lokal als HTML ausgeben. Die CLI unterstützt `elm-lab capture` und `elm-review`. Das Standprotokoll liest eine geprüfte Einzelantwort direkt als Spannungsquelle. Der Desktop prüft eingehende Einzelantworten vor der Übernahme und hält das Sichern vorhandener Daten auch bei gesperrtem Hardwarezugriff offen.

- Offline-Prüfung des Worker-Starts mit Zeitmessung in Desktop und CLI. Fehlende Programme, Startfehler, Zeitlimit und unpassende Statusantworten bleiben vom eigentlichen Adapterzugriff getrennt. J2534 prüft zusätzlich die gemeldete Unterstützung der Adapterprobe.
- Ein Stopp der laufenden Spannungsreihe bleibt im Desktop sichtbar und sperrt weitere Bestätigungen für Adapter und Fahrzeug. Abbruchgrund und Messreihe können weiterhin gesichert werden.

- [GD101-Probenjournal](GD101-STANDTEST.md) für genau einen vorbereiteten J2534-Versuch im Desktop. Die Offline-Auswertung in Desktop und CLI trennt protokollierte Fehler, Zeitlimits, Abbrüche und fehlende Rückkehr. Abstände zwischen UTC-Ereignissen nur für eindeutig gepaarte Phasen.
- Das Standprotokoll kann eine geprüfte Spannungsreihe aus J2534 oder ELM327 direkt als Momentaufnahme übernehmen. Die Zuordnung erfordert ein Profil. Eine neue Messreihe ändert die Kopie nicht und erfordert eine neue Vorschau. Bei Profilwechsel wird die Kopie entfernt.

- [Digitales Standprotokoll und Gegenprobe](Q5-STANDPROTOKOLL.md) mit manuell bestätigtem Fahrzeugprofil, Hebelstellung vor Zündung, gemeldeter Funktion und Abbruchgrund. Optionale Kopien der Spannungsreihe und des GRA-Zyklus. Vergleich, Übergang zum Signalmonitor und privater HTML-Export. CLI über `stand-session`.

- [Standprotokoll für den Q5](Q5-STANDPROTOKOLL.html), sichere lokale Neuanlage von zwei separaten HTML-Prüfblättern und Offline-Replay für exportierte Spannungsreihen unter Berichte. CLI über `supply-review` und `gra-cycle html`. Der GRA-Vergleich ergänzt die zwölf geplanten Spuren um gezielte Hinweise zu fehlenden Phasen und zum gemeldeten Ausfall.

- [Signalmonitor und Zündzyklen](GRA-ZYKLEN.md) für Einzelaufnahmen und A/B-Vergleiche. Drei Bedienphasen pro Spur, separate Teildifferenzen, Herkunfts- und Profilprüfung, privates Zyklusformat und sechs Simulationen. CLI über `gra-cycle`. Keine neuen Hardwarezugriffe.

- [GD101-Standtest](GD101-STANDTEST.md) mit schrittweiser Einzelfreigabe in Avalonia, fünf kombinierten Offline-Szenarien, zwei weiteren Adaptertests und privatem Export der letzten 16 Einzelproben. Motorvorschau mit separater Software-Nummer und optionalem Katalogabgleich.
- Kompatibilitätsänderung für die experimentellen CLI-Fahrzeugabfragen. `obd-route`, `obd-snapshot`, `obd-faults` und `engine-uds` verlangen zusätzlich `--sha256 HASH --dll-path PATH`. Die UI gibt die Bindung der erfolgreichen Adapterprobe weiter und lehnt ältere Worker ohne diese Funktion ab. Bisher gespeicherte Adapterantworten ohne Messzeit sind weiterhin lesbar.

- Die GRA-Auswertung nennt abweichende Bremsphasen auch bei lückenhaften Aufnahmen. Sie berücksichtigt abweichende Lenksäulenwerte auch dann, wenn der Motorwert wie erwartet reagiert. Zwei zusätzliche Simulationen decken diese Fälle ab. Die Prüfung des Definitionskatalogs erfolgt einmal je Auswertung.

- [GRA-Aufnahme](GRA-CAPTURE.md) verbindet gespeicherte Identitätsantworten und exakt passende lokale Bitdefinitionen mit dem Signalvergleich. Die UDS-Seite zeigt vorher, während und danach für Motor und Lenksäule sowie den nächsten Prüfschritt. Sieben Simulationen, CLI-Dateiimport und getrennte Behandlung beider Bremskanäle. Keine Änderung der Live-Zugriffe.

- [ELM327 über USB](ELM327.md) ergänzt J2534 für den GD101. AutoDiag kann geeignete Windows-Anschlüsse suchen, die ELM-Kennung prüfen und die Versorgungsspannung mit Stoppwarnung anzeigen. Elf Szenarien lassen sich in der Oberfläche und über die CLI offline durchspielen. Keine neue Steuergeräteabfrage.
- AutoDiag hat ein eigenes Symbol mit Fahrzeugfront und Messkurve für die Windows-EXE, die Taskleiste, das Fenster und den App-Header.
- Erster vollständiger Windows-Release-Build und ausgeführte C#-Regressionen. Erwartung zum Datenschutzfehler und Prüfung des gerenderten HTML-Texts korrigiert, Nullable-Warnungen an den Validierungspfaden bereinigt.
- Einspaltig scrollbare Desktop-Navigation, lesbare Kopfzeile im hellen Theme und bereinigtes Binding bei leerer Journal-Auswahl. Tatsächlicher Offline-UI-Test mit Simulation, Akte, Erfassung, CSV, Sicherung und Wiederherstellung. [Prüfprotokoll](CODEX-STATUS.md)
- Die geführte Tempomatakte bietet gezielte Auswahl des Prüfschritts. Neue manuelle Digitalaufnahmen protokollieren Eingabezeit und gemeldete Nichtunterstützung je Beobachtung. Altaufnahmen behalten ihr Schema und ihre bisherige Zeitsemantik. [Geführte Standprüfung](GUIDED-RECOVERY.md)
- Manuelle Akten lassen sich über die stabile SQLite-Profil-ID einem lokalen Fahrzeugprofil zuordnen. Wiederholungsvergleich und Signalarchiv prüfen dieselbe ID in beiden Akten. [Diagnoseakte](DIAGNOSTIC-DOSSIER.md)
- Die Fahrzeughistorie archiviert unabhängige Referenzbeobachtungen mit Originalzeit, Quelle und dokumentiertem Kontext. Der Dokumentationsplan und der profilgebundene Steuergerätevergleich stehen in Desktop und CLI bereit. SQLite v1 und v2 lassen sich sichern und wiederherstellen. [Referenzaufnahmen](REFERENCE-SCANS.md)
- Die Desktop-Vorgaben für Direkt-Exporte und Sicherungen liegen im lokalen Anwendungsordner. Der Desktop bevorzugt die Worker des eigenen portablen Pakets, auch beim Start innerhalb des Projektverzeichnisses. [Lokales Windows-Paket](LOCAL-PACKAGE.md)
- Die Diagnoseakte kann einen historischen Referenzstand desselben Profils mitsamt Originalzeit und berichteten ECU-Identitäten speichern. Widersprüche ergeben einen Journalhinweis, und der Revisionsvergleich zeigt die geänderte Referenzzuordnung. [Diagnoseakte](DIAGNOSTIC-DOSSIER.md)
- Die Tempomatakte bietet eine akteneigene Vorschau für Signalkorrekturen mit getrenntem Übernahmeschritt. Teilentwürfe können bekannte Werte oder erfasste Phasenherkunft nicht stillschweigend entfernen. [Akteneditor und CLI](DIAGNOSTIC-DOSSIER.md)
- Der Messwertplan kann einen lokalen Katalog exakt gegen die historische ECU-Referenz der Akte prüfen. Widersprüche, fehlende Identitäten und abweichende Profile erscheinen gesondert. Ein Treffer bleibt ein unbestätigter Kandidat und ist im privaten HTML-Bericht nachvollziehbar. [Definitionsabgleich](MEASUREMENT-DEFINITIONS.md)
- Der GRA-Nachprüfplan in Desktop und CLI zeigt die Phasen beider Akten mit Herkunft und bekannten Eingabezeiten, dokumentiert die Standbedingungen und schlägt eine gezielte Prüfung vor. Der private HTML-Bericht kann den Plan aufnehmen. [Nachprüfplan](DIAGNOSTIC-DOSSIER.md#cruise-control-follow-up-plan)
- Die GD101-Vorprüfung meldet Architektur, SHA-256 und deklarierte Probe-Exporte einer lokalen DLL ohne Registrierung. Fehlende Pflichtnamen werden vor dem Laden blockiert. Die Adapterantwort zeigt zusätzlich den Status der API- und Spannungsprüfung. [Erstinbetriebnahme](FIRST-HARDWARE-TEST.md)
- Eine gespeicherte Adapterantwort und ein Worker-Journal lassen sich gemeinsam oder einzeln offline prüfen. Der Bericht hält Spannungsstatus, Phasenabschluss und Dateizuordnung getrennt fest. [Erstinbetriebnahme](FIRST-HARDWARE-TEST.md)
- Die GD101-Trockenübung prüft zwölf synthetische Szenarien mit derselben Phasenfolge wie die Adapterprobe. Desktop und CLI zeigen auch fehlende Spannungswerte und kombinierte Lese- und Schließfehler. [Erstinbetriebnahme](FIRST-HARDWARE-TEST.md)
- Vor der ersten Adapterprobe merkt der Desktop die statisch geprüfte registrierte DLL mit Pfad und SHA-256 vor. Der Worker prüft die Werte vor dem Laden erneut. Der Fingerabdruck bleibt in der gespeicherten Probeantwort nachvollziehbar. [Erstinbetriebnahme](FIRST-HARDWARE-TEST.md)
- Die statische Treiberprüfung weist virtuelle Exportziele ohne Dateidaten gesondert aus. Für die in der Windows-Sandbox untersuchte GODIAG-DLL V2.3 kann der x86-Worker die Adapterprobe vorbereiten. Registrierung, Pfad, SHA-256 und vier Exportbefunde müssen passen. Erst nach ausdrücklicher Bestätigung prüft der Worker beim Laden alle vier Ziele erneut.

## 0.2.0

- Vollständige v0.1.0-Projektstruktur erhalten; Version erhöht.
- J2534-Probe um optionale Versorgungsspannung erweitert; native Hardwarezugriffe in separatem CLI-Prozess, Zeitlimit.
- Experimenteller, begrenzter SAE J1979 Mode-01-Snapshot mit Bitmap-basierter PID-Auswahl, expliziter Stand-Bestätigung und Spannungsfreigabe. Kein VAG-spezifischer Scan.
- Telemetrie-Modell, acht Standard-PIDs, Rohantwort und Datenqualität, JSON/CSV, Validierung; UI-Live-Demo, Diagramm, Replay.
- Strukturierte Tempomat-Hypothesen, nächste Prüfungen, verbesserte OFF-Simulation und Berichtskonsistenzprüfung.
- Neue Regressionstestfälle (noch nicht ausgeführt). Keine Änderung der Avalonia-Abhängigkeiten.

## 0.3.0 — workshop and evidence
- Six offline diagnosis plans tailored to Q5; manual multi-channel GRA analysis including release phase and two brake signals.
- Standard Mode 03 CAN DTC decoder (offline), separate experimental read-only CLI command using same fixed responder; no OEM DTCs.
- Telemetry review with coverage and descriptive warm-up heuristics, HTML evidence report, original-time replay with 1 Hz refresh.
- Draft contribution/security docs and Windows/Linux CI; license decision deferred to owner.
- Build, CI, tests and hardware not executed here; static checks only.
- GUI: experimentelle Mode 01/03-Abfragen mit sequenzieller, sitzungsbezogener Freigabe und expliziter Bestätigung, Snapshot-Import in die Live-Daten. Treiberwahl nicht mehr automatisch.
- Offline UDS parsers for 0x19/02 status flags and F187/F188/F189 identity payloads (no transport, no VIN).

## 0.4.0 — independent implementation, read-only UDS foundation
- MIT license selected; permanently free upstream policy, no paywalls, cloud dependencies or mandatory accounts. Clean-room contribution and provenance rules; release audit pending.
- Q5 module candidate catalog with ten logical addresses, all unverified; replaces the simulated module list in the desktop tab. CLI `modules`.
- Typed UDS request allowlist: part number, software number, software version, DTC status mask. Positive, negative, pending, unrelated and malformed reply classifications with raw evidence. No arbitrary request interface.
- Offline UDS workbench in Avalonia, CLI `uds-demo`, `uds-offline`, separate experimental `engine-uds` with in-channel PID 00 preflight. Existing transport handles pending within a bounded budget; strict J2534 envelope validation. No VAG gateway routing.
- Offline test cases for all named UDS operations and response classifications, envelope checks, candidate catalog. Tests added, not run; no SDK or hardware available.

## 0.5.0 — measurement definitions and comparison
- Added strict versioned offline definitions with ECU fingerprints, validated prefix/length/offset, signed and unsigned scaling, bit extraction, provenance and explicit quality. Synthetic fixtures only; no real Audi signal mappings shipped.
- Added deterministic typed offline UDS trace contract, bounded pending handling and deadline, CLI/GUI trace inspection. No native transport changes.
- Added dual synchronized charts, window selection, statistics/coverage/age, three Q5-oriented presets and local custom view presets. CLI same-recording comparison, numeric difference only for matching units.
- Added offline regression cases and CI invocations. No build, test execution or vehicle validation in this environment.

## 0.6.0 — local history
- New independent History project, SQLite schema v1, manual vehicle profiles, explicit archive of telemetry/demo cruise/valid Mode-03 responses, manual maintenance notes.
- Historical comparisons require chronological entries of same profile, source and kind; missing data is not zero, unconfirmed vehicle assignment explicit. Fault difference uses only positive internally consistent payloads with known capture timestamp.
- New history tab and JSON CLI, individual private payload export/import and strictly reduced support summary. Local-only storage, no paid/cloud dependencies, no overwrite of new history export files. No secure deletion or encryption guarantee.
- Added regression cases and dependency-audit CI step. Native diagnostic transport unchanged; tests and build pending.

## 0.7.0 — adaptive offline diagnosis
- Typed evidence, explicit source, ordered suggestions and stable next-step IDs. Manual GRA signal comparison prioritizes pedal and paired-channel discrepancies; transmission applicability, missing data and latched transitions handled.
- Separate demo and imported telemetry review; coolant/battery operating context, coverage and descriptive endpoint changes. No OEM thresholds. Historical review reads one session, preserves capture timestamp and source, never merges sessions.
- Avalonia adaptive diagnosis tab, JSON CLI and synthetic fixture, regression scenarios and CI entry. Existing native transport unchanged. No new package dependencies.

## 0.8.0
- Offline driver PE inspection and file hash; single standard PID-00 route evidence.
- GUI staged probe/route/snapshot/DTC flow; stricter native read count and status handling.
- Windows offline preparation script and first hardware test instructions.
- No new proprietary protocol requests. Build and GD101 verification pending.

## 0.9.7 (source checkpoint)
- Added local fault-case review, Mode-02 grouping, code-to-topic checks and printable HTML report; history-to-case bridge and desktop/CLI workflow. No additional ECU requests or dependencies. Build and live validation remain pending.
