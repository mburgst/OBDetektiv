# Termine, Messqualität und adaptive Nachprüfung

## Einen Termin beginnen und wieder öffnen

Unter **Berichte & Replay** das zum Fahrzeug passende Profil auswählen. Gespeicherte Profile stehen beim Start bereit. Mit **Liste aktualisieren** lassen sich zwischenzeitliche Änderungen aus anderen Fenstern einlesen. Ohne Auswahl bleibt der Termin im eigenen Bestand „Nicht zugeordnet“. Die Fahrzeugbezeichnung im Bericht ist Freitext und ändert die Zuordnung nicht. Bei einem anderen Fahrzeug immer zuerst das Profil wechseln oder einen neuen Termin beginnen. Die Anwendung erkennt die Fahrzeugidentität am Anschluss nicht selbst.

**Neuer Termin** öffnet einen leeren Arbeitsstand. Die Liste zeigt die Termine des ausgewählten Profils. Beim Profilwechsel wird der zuletzt verwendete Termin dieses Profils wieder angezeigt. Das gilt auch für den unzugeordneten Bestand. Simulation, externe Aufzeichnung und experimentelle Messung beginnen jeweils getrennte Termine. Jeder Dateiimport öffnet einen eigenen Messstand.

### Speichern und nach einem Neustart fortsetzen

1. Sobald du im Termin etwas änderst oder neue Befunde übernimmst, speichert OBDetektiv automatisch. Das gilt auch für Entwürfe ohne Profil und für Simulationen. Das Öffnen eines leeren Termins allein legt keinen Eintrag an. Unter **Berichte & Replay** zeigen Standnummer, Datum und Uhrzeit die letzte erfolgreiche Speicherung.
2. Nach dem Neustart unter **Berichte & Replay** dasselbe Profil oder **Ohne Profil** wählen. Unter **Gespeicherte Termine** den passenden Eintrag anhand von Beginn, Fahrzeug, Quelle und Kurz-ID auswählen und **Termin öffnen** drücken.
3. Notizen oder Beobachtungen ergänzen. Die Termin-ID und der Beginn bleiben erhalten. **Termin speichern** lässt sich weiterhin von Hand auslösen. Die Standnummer schützt vor versehentlichem Überschreiben durch ein zweites Fenster.

**Beim Schließen** wartet OBDetektiv auch auf Änderungen aus anderen geöffneten Terminen und Profilen. Scheitert eine Speicherung, erscheint eine Warnung. Mit **Zurück** bleiben die Eingaben im Fenster erhalten. Ursache beheben und erneut speichern. **Ohne Speichern schließen** verwirft alle Änderungen, die sich noch nicht sichern ließen.

### Zwei Speicherstände vergleichen

1. Unter **Berichte & Replay** den Termin öffnen und **Versionshistorie** wählen.
2. Unter **Speicherstand** die ältere Fassung auswählen und **Stände vergleichen** einschalten. **Vergleichen mit** zeigt zunächst den aktuellen Stand. In dieser Liste lässt sich auch ein anderer, später gespeicherter Stand desselben Termins auswählen.
3. Links stehen die früheren, rechts die später gespeicherten Angaben. Die Tabelle zeigt nur geänderte Bereiche. Haben zwei Stände denselben Inhalt, etwa nach einer Wiederherstellung, meldet die App genau das. Unterschiedliche Speicherzeiten allein zählen nicht als Änderung.
4. Bei Abweichungen in Messreihen **Messdetails** wählen. Die Zahl auf der Schaltfläche zählt die einzelnen Abweichungen. Über **Alle Messgrößen** kannst du die Anzeige zum Beispiel auf **Drehzahl** oder **Spannungskurve** beschränken. Die Liste zeigt bis zu 20 Einträge pro Seite. Mit **Zurück**, **Weiter** oder der Seitenzahl kannst du direkt zu den gewünschten Einträgen wechseln.
5. **Zur Übersicht** zeigt wieder die Zusammenfassung. **Stände vergleichen** ausschalten, um zur Vorschau zurückzukehren, oder **Schließen** wählen. Der Vergleich ändert den Termin nicht. Nur in der Vorschau kannst du eine Fassung wiederherstellen.

Bei längeren Notizen zeigt die Übersicht die Stelle der ersten Änderung. In den Messdetails behält jeder Messrahmen seine ursprüngliche Nummer. Innerhalb des Rahmens ordnet OBDetektiv die Messgrößen über ihre Kennung zu. Eine geänderte Reihenfolge der Messgrößen erzeugt so keine Abweichung. Eine Änderung der **Rahmenzeit** erscheint einmal pro Rahmen. Bei geänderten Messwerten stehen Einheit, Qualität, Rahmenzeit und gegebenenfalls die Antwortzeit neben dem Wert.

**Rahmen nicht vorhanden** bedeutet, dass auf dieser Seite kein passender Messrahmen vorliegt. **Messgröße nicht enthalten** bedeutet, dass die Kennung im Rahmen fehlt. **Kein Wert** zeigt eine erfasste Messgröße ohne Zahlenwert samt Qualitätsangabe. Eine gemessene Null bleibt als Zahl sichtbar.

**Nicht erfasst** bedeutet, dass in dieser Fassung der Befund fehlt. **Nicht gelesen** bezeichnet eine nicht gelesene Fehlerliste. **Keine Codes** setzt eine gelesene, leere Liste voraus.

#### Messreihen zeitlich vergleichen

Bei zwei Aufzeichnungen richtet OBDetektiv die Messrahmen automatisch an der verstrichenen Zeit aus. Unter **Zeitbezug** kannst du die Zuordnung wechseln.

| Zeitbezug | Wann er passt |
|---|---|
| **Seit Messbeginn** | Für zwei getrennte Versuche, etwa zwei Kaltstarts. Der erste gespeicherte Messrahmen jeder Reihe zählt als Sekunde null. Eine durchgängige Verschiebung der Aufnahme und ihrer Antwortzeiten erscheint einmal als geänderter Messbeginn. |
| **Uhrzeit (UTC)** | Für zeitlich überlappende Aufzeichnungen desselben Vorgangs. Maßgeblich sind die tatsächlich gespeicherten Zeitpunkte einschließlich Zeitzone. Bei großem Zeitversatz kann die Zahl der Paare null sein. |
| **Position** | Für den ursprünglichen Vergleich nach laufender Nummer, unabhängig von der Zeit. |

**Beispiel** · Die erste Aufzeichnung beginnt um 08:00 Uhr und enthält jede Sekunde einen Wert. Die zweite beginnt um 09:00 Uhr und enthält alle zwei Sekunden einen Wert. Bei **Seit Messbeginn** gehören die Rahmen 3 und 2 zusammen, weil beide zwei Sekunden nach dem jeweiligen Start liegen. In der Tabelle erscheint **3 ↔ 2**. Der zusätzliche Rahmen der ersten Reihe bei Sekunde eins erscheint als **2 ↔ –**. Mit **Nur Zeitpaare** blendest du solche Einzelwerte aus. Der Filter lässt sich mit einer Messgröße kombinieren.

OBDetektiv ermittelt für jede Reihe den unteren Median der positiven Zeitabstände. Die Toleranz beträgt die Hälfte des kleineren dieser beiden Werte. Bei einem typischen Abstand von einer Sekunde und zwei Sekunden sind das ±0,5 Sekunden. Ist in einer Reihe kein Abstand bestimmbar, zählen nur exakt passende Zeiten. Die Zuordnung läuft chronologisch. Liegt der nächste Zeitpunkt näher, hat er Vorrang. Bei gleichem Abstand gewinnt der frühere Zeitpunkt. Doppelte Zeitstempel bleiben in gespeicherter Reihenfolge erhalten. Jeder Rahmen wird höchstens einmal verwendet. Es werden keine Werte interpoliert.

Über der Tabelle stehen die Zahl der Zeitpaare, die Einzelwerte je Seite, die Toleranz und bei zeitlichen Abweichungen der größte Abstand eines Paars. Die Detailzeilen zeigen die verstrichene Zeit und die ursprünglichen Zeitstempel. Einheiten, Qualitätsangaben und vorhandene Antwortzeiten bleiben erhalten.

Spannungskurven nutzen in beiden Zeitmodi die gespeicherten Sekunden seit Beginn des Starttests. Ein fehlender erster Wert verschiebt die Kurve daher nicht. Bei abweichender Herkunft, Aufzeichnungsquelle oder Fahrzeugkennung der Messreihe weist die App auf den Positionsvergleich hin. Zeitpaare belegen weder gleiche Betriebsbedingungen noch einen Defekt oder eine erfolgreiche Reparatur.

#### Fahrmanöver und Betriebszustände vergleichen

Wenn beide Stände eine Messreihe enthalten, öffne **Fahrmanöver und Betriebszustände**. Die Liste zeigt zuerst die erkannten Paare. Wähle beispielsweise **Beschleunigung · hohe Last · warm**. An den Rahmennummern siehst du, wo sich das Manöver in jeder Aufnahme befindet. Abschnitte ohne Gegenstück folgen mit **nur links** oder **nur rechts**. Der gewählte Zeitbezug der Messdetails spielt dabei keine Rolle.

Die Tabelle zeigt den tatsächlichen Beginn, die Dauer, das Tempo am Anfang und Ende sowie die Mittelwerte der Messgrößen. Die Differenz ist der rechte Wert abzüglich des linken. Änderungen der Motorlast stehen in Prozentpunkten. Bei den beiden simulierten Beispielen **Beispiel zu wenig Ladedruck** und **Beispiel Volllastfahrt** erkennt OBDetektiv jeweils gleichmäßige Fahrt mit hoher Last. Der mittlere absolute Saugrohrdruck steigt im Vergleich von 110 auf 230 kPa, also um 120 kPa.

**Wie entsteht ein Abschnitt?** Mindestens drei aufeinanderfolgende Messrahmen müssen mindestens zwei Sekunden abdecken. Die Zeiten müssen steigen. Lücken über fünf Sekunden, fehlende oder unbrauchbare Angaben zu Tempo, Drehzahl, Last oder Kühlmitteltemperatur und ein Wechsel der Temperaturklasse trennen die Abschnitte.

| Zustand | Erkennung |
|---|---|
| Stand | Bei 0 km/h getrennt nach 0 Umdrehungen, Leerlauf von 500 bis 1.200 1/min und erhöhter Drehzahl darüber. |
| Gleichmäßige Fahrt | Positives Tempo, Änderung unter 1 km/h je Sekunde oder einzelne Schritte bis 1 km/h. Zwischen Minimum und Maximum liegen höchstens 5 km/h. |
| Beschleunigung oder Verzögerung | Mindestens 1 km/h je Sekunde in derselben Richtung und insgesamt mindestens 5 km/h. Wiederholte Tempowerte bis zu einer Sekunde zwischen zwei gleichgerichteten Änderungen bleiben im Abschnitt. Zwei angrenzende Manöver können sich einen Wendepunkt teilen. |

Die mittlere Last gilt unter 30 % als gering, von 30 bis unter 70 % als mittel und ab 70 % als hoch. Im Stand und bei gleichmäßiger Fahrt trennt ein Wechsel der Lastklasse die Abschnitte. Unter 60 °C gilt das Kühlmittel als kalt. Von 60 bis unter 80 °C ordnet die App den Abschnitt dem Warmlauf zu. Von 80 bis 105 °C gilt das Kühlmittel als warm und darüber als heiß.

**Wie entsteht ein Paar?** Herkunft, Quelle und Fahrzeugangaben müssen zusammenpassen. OBDetektiv sucht für jeden linken Abschnitt in zeitlicher Reihenfolge den ähnlichsten freien rechten Abschnitt. Die Reihenfolge der Manöver kann sich zwischen den Fahrten ändern. Bewegung, Last- und Temperaturklasse müssen gleich sein. Anfangs- und Endtempo dürfen jeweils um bis zu 10 km/h abweichen. Für die mittlere Drehzahl gelten 250 1/min, für die mittlere Last 10 Prozentpunkte und für die mittlere Kühlmitteltemperatur 10 °C. Der längere Abschnitt darf höchstens doppelt so lange dauern. Bei mehreren Treffern teilt die App jede Abweichung durch ihre jeweilige Grenze. Für die Dauer nimmt sie das Verhältnis längere zu kürzerer Dauer minus eins. Die kleinste Summe gewinnt, bei Gleichstand der frühere rechte Abschnitt. Die App optimiert die Zuordnung für den jeweils betrachteten linken Abschnitt. Bei vielen ähnlichen Wiederholungen kann die Reihenfolge daher beeinflussen, welche Paare entstehen.

Die Mittelwerte gewichten jeden gespeicherten Rahmen gleich. Fehlt für eine Messgröße auch nur ein Zahlenwert, bleibt ihr Mittel auf dieser Seite offen. Die Tabelle zeigt dann die Abdeckung oder die fehlende Messgröße und lässt die Differenz offen. Die App ergänzt keine Zwischenwerte. Die Messgrößen eines Rahmens können nacheinander abgefragt worden sein.

Die Regeln sind allgemeine Vergleichshilfen. Gleiche Fahrzeugangaben belegen keine Identität. Steigung, Gang und Pedalstellung können unterschiedlich sein. Eine Verzögerung belegt keine Bremsbetätigung. Aus einem Paar allein lässt sich weder ein Defekt noch der Erfolg einer Reparatur ableiten.

#### Auffällige Unterschiede einordnen

Der Vergleich prüft jedes zugeordnete Paar automatisch. Beim Öffnen siehst du zuerst das Paar mit den meisten auffälligen Messgrößen. Bei Gleichstand entscheiden die Zahl der Hinweise und anschließend die Reihenfolge. Die Nummern in der Auswahlliste bleiben erhalten. In der Tabelle stehen auffällige Messgrößen vor den Hinweisen. Die farbigen Zeilen nennen jeweils die Schwelle, die Differenz der Mediane und den nächsten Prüfschritt.

| Markierung | Bedeutung |
|---|---|
| **Auffällig** (orange) | Die Differenz der Mittelwerte und die der Mediane erreichen die Vergleichsschwelle in derselben Richtung. Der Median ist der mittlere Wert der sortierten Messwerte. Bei gerader Anzahl zählt das Mittel der beiden mittleren Werte. |
| **Hinweis** (blau) | Nur eine der beiden Differenzen erreicht die Schwelle, die Richtungen widersprechen sich oder die Änderung betrifft eine Vergleichsbedingung wie Last oder Außentemperatur. |
| **Bewertung offen** | Eine Messgröße ist unvollständig, liegt außerhalb des darstellbaren Bereichs des zugeordneten OBD-Kanals oder hat für diesen Betriebszustand keine Regel. Ein einzelner Abschnitt ohne Gegenstück erhält keine Bewertung. |
| Ohne Markierung im vollständigen Paar | Beide Differenzen liegen unter der Vergleichsschwelle. Das sagt nichts darüber aus, ob der absolute Messwert in Ordnung ist. |

**Beispiel mit simulierten Daten** · Bei gleichmäßiger Fahrt mit mittlerer Last steigt der absolute Saugrohrdruck von konstant 120 auf konstant 150 kPa. Mittelwert und Median steigen um 30 kPa. Die App markiert die Abweichung und schlägt vor, Umgebungsdruck, Drehzahl und Lastverlauf zu vergleichen. Ändert sich hingegen nur einer von neun Werten von 120 auf 255 kPa, steigt der Mittelwert um 15 kPa und der Median bleibt gleich. Die App zeigt einen Hinweis auf mögliche Spitzen. Ein gleichzeitiger Befund zur Luftmasse wird je nach Richtung als ergänzende oder gegenläufige Beobachtung genannt. Die Werte stammen aus demselben Abschnitt und können zeitlich versetzt gemessen worden sein.

**Verwendete Vergleichsschwellen** · Die Regeln dienen zur Sichtung gespeicherter Messreihen. Sie sind allgemeine Heuristiken ohne fahrzeugspezifische Freigabe. Bei zwei angegebenen Grenzen zählt die größere. Die relative Grenze bezieht sich auf den Durchschnitt der Beträge beider Mediane. So bleibt die Schwelle bei vertauschten Aufnahmen gleich und ist auch bei einem Ausgangswert von null definiert.

| Messgröße | Schwelle für den Betrag der Differenz |
|---|---|
| Absoluter Saugrohrdruck | 5 kPa im Stand bei 0 Umdrehungen, 20 kPa bei gleichmäßiger Fahrt oder Beschleunigung mit hoher Last, sonst 15 kPa |
| Luftmasse | 3 g/s oder 20 % |
| Steuergerätespannung | 0,5 V |
| Kühlmittel | 8 °C |
| Ansaugluft oder Motoröl | 10 °C |
| Kraftstoffdurchfluss | 0,3 l/h oder 20 % |
| Raildruck | 50 bar oder 15 % |
| AGR-Abweichung | 10 Prozentpunkte |
| Kurz- oder Langzeitkorrektur je Bank | 8 Prozentpunkte |
| Drehzahl | 100 1/min im Leerlauf, sonst 200 1/min als Hinweis bei laufendem Motor |
| Bedingungen mit Hinweis | Tempo 8 km/h, Last 8 Prozentpunkte, Außentemperatur 5 °C, Umgebungsdruck 5 kPa, AGR-Anforderung 15 Prozentpunkte |

Bei 0 Umdrehungen entfallen die Regeln für Drehzahl, Luftmasse, Kraftstoffdurchfluss, Raildruck, AGR und Gemischkorrektur. Eine höhere oder niedrigere Zahl ist keine automatische Verbesserung oder Verschlechterung. Prüfe, ob die Abweichung in weiteren vergleichbaren Paaren auftritt. Druck über Umgebung lässt sich aus einem Unterschied zweier absoluter Saugrohrdrücke allein nicht bestimmen.

### Wiederkehrende Auffälligkeiten

Öffne unter **Berichte & Replay** die **Versionshistorie**. Ab drei Speicherständen prüft OBDetektiv die Messreihen des geöffneten Termins automatisch. Klappe **Wiederkehrende Auffälligkeiten** auf und wähle ein Muster aus. Die Auswahl der beiden Stände im Einzelvergleich beeinflusst diese Übersicht nicht.

Für getrennt importierte Messreihen wähle **Fahrzeugprofil vergleichen · letzter Stand je Termin**. Die App verwendet dann für jeden Termin des Profils nur den letzten gespeicherten Stand. Der geöffnete Termin ist in der Auswahl enthalten. Ohne Profil gibt es keinen terminübergreifenden Vergleich. Der Wechsel ändert keine gespeicherten Daten.

**Was zählt als Wiederholung?** Die erste nutzbare Messreihe in Speicherreihenfolge dient als Referenz. Die App sucht ihre Manöver in jeder weiteren Aufzeichnung mit denselben [Vergleichsregeln](#fahrmanöver-und-betriebszustände-vergleichen). Für ein Muster muss dieselbe Messgröße beim selben Referenzabschnitt in mindestens zwei weiteren Aufzeichnungen [auffällig](#auffällige-unterschiede-einordnen) sein und jeweils in dieselbe Richtung abweichen. Mehrere Abschnitte einer einzigen Fahrt erfüllen diese Anforderung nicht.

**Beispiel** · Der absolute Saugrohrdruck beträgt bei einer Beschleunigung unter hoher Last in der Referenz 183 kPa. Drei spätere Aufzeichnungen mit vergleichbarem Verlauf zeigen 142, 179 und 146 kPa. Wenn die Mediane die Änderung bestätigen, sind zwei von drei Vergleichen auffällig. Der Vergleich mit 179 kPa zählt als Gegenbefund unter der Schwelle. Ist zugleich die Luftmasse in beiden auffälligen Abschnitten deutlich niedriger, kommt ein eingeschränkter Luftweg als Erklärung infrage. Gegenläufige Luftmasse spricht gegen diese einfache Erklärung. Fallen bei jedem Treffer auch die Betriebs- oder Umgebungsbedingungen auf, hebt die App zuerst diese Unterschiede hervor. Ein Vergleich mit passendem Umgebungsdruck und ähnlichem Lastverlauf kann die Möglichkeiten eingrenzen.

**Wie lese ich die Zahlen?** Der Nenner umfasst die auswertbaren Paare einschließlich Hinweisen, Gegenrichtung und Werten unter der Schwelle. Messlücken und fehlende Manöver stehen separat. Die Trefferliste nennt Stand, Aufnahmebeginn, Rahmen, Vergleichsschwelle und die Differenzen der Mittelwerte und Mediane zur Referenz. Im Profilvergleich steht zusätzlich die Kurz-ID des Termins daneben.

Die App prüft höchstens 32 gespeicherte Stände. Im Profilmodus sind dies der geöffnete Termin und bis zu 31 zuletzt gespeicherte weitere Termine. Die Übersicht weist auf ausgelassene Stände hin. Herkunft, Messquelle und beide Fahrzeugangaben müssen zusammenpassen. Aufnahmen mit gleichen oder überlappenden Zeiträumen zählen nur einmal. Damit erzeugen Notizänderungen, automatische Sicherungen und Wiederherstellungen keine zusätzlichen Treffer. Das gilt auch für simulierte Beispiele mit denselben Zeitstempeln.

Die Referenz kann selbst abweichen. Die Trefferzahl gibt keine Wahrscheinlichkeit an. Wiederholte Unterschiede begründen eine Prüfhypothese. Sie bestätigen weder die Fahrzeugidentität noch die Unabhängigkeit der Messfahrten oder eine bestimmte Fehlerursache.

#### Ursachen nach Plausibilität prüfen

Wähle unter **Wiederkehrende Auffälligkeiten** zuerst eine Messgröße. Die Liste zeigt die möglichen Ursachen für genau dieses Manöver und diese Richtung. Wähle eine Zeile, um die Begründung, einen gezielten Prüfschritt und die Bedeutung möglicher Ergebnisse zu sehen. Bei einem Wechsel der Messgröße oder des Vergleichsumfangs ist wieder der erste Vorschlag ausgewählt.

| Einordnung | Bedeutung |
| --- | --- |
| Zusätzlich gestützt | Ein zweiter Messkanal oder eine bestimmte Betriebsbedingung stützt die Erklärung wiederholt. |
| Vereinbar | Die Erklärung passt zu den Messwerten, andere Erklärungen bleiben möglich. |
| Offen | Für die Einordnung fehlen Daten oder die Messreihen liefern ein gemischtes Bild. |
| Abgeschwächt | Ein weiterer Messkanal spricht gegen diese einfache Erklärung. |

Gleich gut gestützte Ursachen teilen sich einen Rang. Die Rangfolge gilt nur innerhalb der ausgewählten Auffälligkeit. Sie gibt keine Ausfallwahrscheinlichkeit an. Mehrere ähnliche Treffer können durch eine ungewöhnliche Referenz entstehen. Dafür gibt es einen eigenen Prüfschritt. Die Auswahl startet keine Messung und ändert keinen Termin.

**Beispiel mit Saugrohrdruck und Luftmasse** · Sind beide bei hoher Last in mindestens zwei anderen Aufnahmen im selben Abschnitt niedriger, kann ein eingeschränkter Luftweg an erster Stelle stehen. Dafür dürfen die beiden Treffer keinen Hinweis auf abweichende Bedingungen enthalten. Eine gegenläufige Luftmasse schwächt diese Erklärung ab. Vergleiche dann zuerst die Messkanäle getrennt. Für die Ladedruckregelung wären bei bestätigter Aufladung zeitlich passende Soll- und Istwerte mit gleichem Druckbezug nötig.

**Wann haben die Bedingungen Vorrang?** Weicht zum Beispiel die Geschwindigkeit bei mehreren Treffern deutlich ab, empfiehlt die App zuerst Abschnitte mit ähnlicherem Verlauf. Dafür müssen Mittelwert und Median die Änderung der Geschwindigkeit bestätigen. Eine einzelne Spitze reicht nicht. Fehlende Messwerte stützen keine Ursache.

#### Prüfergebnisse erfassen und Rangfolge aktualisieren

1. Öffne unter **Berichte → Versionshistorie → Wiederkehrende Auffälligkeiten** die gewünschte Messgröße und wähle eine Ursache aus.
2. Lies den Prüfschritt und die Hinweise zur Auswertung. Nach der Prüfung kannst du eine einzeilige Notiz mit bis zu 400 Zeichen eingeben. Die Notiz wird erst mit dem Ergebnis gespeichert.
3. Wähle die passende Schaltfläche. Die Liste sortiert sich neu. Die bearbeitete Ursache bleibt ausgewählt. Unter der Liste stehen die ursprüngliche Bewertung der Messwerte und der Speicherzeitpunkt. Die Rückmeldung zeigt den bisherigen und den neuen Rang.

| Auswahl | Wirkung auf die Bewertung der ausgewählten Ursache |
| --- | --- |
| **Stützt die Ursache** | Um eine Stufe anheben, höchstens bis „Zusätzlich gestützt“. |
| **Spricht dagegen** | Auf „Abgeschwächt“ setzen. |
| **Unklar** | Prüfung dokumentieren und bei der Bewertung der Messwerte bleiben. |
| **Ergebnis zurücksetzen** | Ergebnis und Notiz entfernen. Wieder allein die Messwerte für diese Ursache auswerten. |

Pro Ursache und Vergleich gilt die letzte Eingabe. Zum Korrigieren die Notiz ändern und das passende Ergebnis erneut wählen. Die App rechnet immer von den Messwerten aus. Mehrfaches Speichern verstärkt den Befund nicht. Der Rang kann gleich bleiben, etwa wenn mehrere Ursachen dieselbe Stufe erreichen. Alle Eingaben bleiben als manuell und ungeprüft gekennzeichnet.

**Beispiel** · Der Luftweg steht bei niedrigerem Saugrohrdruck und geringerer Luftmasse auf Rang 1. Du stellst beim Gegenvergleich fest, dass der Druck schon bei stehendem Motor abweicht. Dokumentiere die Beobachtung als Notiz. Wenn sie gegen eine reine Einschränkung unter Last spricht, wähle **Spricht dagegen**. Die App stuft diese Erklärung zurück. Die Druckmessung lässt sich anschließend separat prüfen. Eine bestimmte Fehlerursache ist damit weiterhin offen.

**Gültigkeit** · Prüfergebnisse gehören zur ausgewerteten Folge der Aufnahmen, zum Vergleichsmodus, zum Referenzabschnitt, zur Messgröße, zur Richtung und zur gewählten Ursache. Reine Terminnotizen ändern das Ergebnis bei unveränderter Messgrundlage nicht. Ändert sich die verwendete Aufnahmereihenfolge oder kommt eine andere Messreihe hinzu, fließen die alten Ergebnisse nicht in die neue Bewertung ein. Der Profilvergleich und der Vergleich eines einzelnen Termins bleiben getrennt. Bei einem Konflikt mit einer anderen Eingabe die Versionshistorie erneut öffnen und das gespeicherte Ergebnis prüfen.

**Lokale Speicherung** · Der erste gespeicherte Prüfbefund erfordert mindestens Schema 5 der privaten SQLite-Datenbank. Ältere Programmstände mit Unterstützung bis Schema 4 können sie danach nicht mehr öffnen. Bei Bedarf vorher eine lokale Sicherung anlegen. Notizen und Ergebnisse liegen unverschlüsselt in der Datenbank und in ihren Sicherungen. Die Eingabe ändert keine Messwerte und erzeugt keinen neuen Terminstand.

#### Geführter Prüfplan

1. Wähle unter **Berichte → Versionshistorie → Wiederkehrende Auffälligkeiten** die Messgröße, den Abschnitt und die Richtung der Abweichung. Für einen Vergleich mehrerer Termine aktiviere vorher **Fahrzeugprofil vergleichen**.
2. Wähle **Prüfplan starten**. Der Plan erklärt die aktuelle Prüfung, den Grund für die Auswahl und die Bedeutung des Ergebnisses. Die Vorschau zeigt, was nach aktuellem Stand folgen würde.
3. Prüfe den Vorschlag und die Messwerte darunter. Mit **Vorschlag übernehmen** füllst du die Auswahl aus. Du kannst sie ändern oder direkt **Stützt die Ursache**, **Spricht dagegen** oder **Unklar** wählen. Ergänze bei Bedarf eine Notiz.
4. Mit **Speichern und weiter** übernimmst du den Befund. OBDetektiv bewertet die Ursachen neu und öffnet direkt die nächste sinnvolle Prüfung. Diese kann von der Vorschau abweichen. Jeder Schritt erfordert eine neue Auswahl.
5. Beim letzten Schritt zeigt **Speichern und auswerten** die bisherigen Ergebnisse und eine Empfehlung für zusätzliche Belege. Ein vollständiger Plan bedeutet, dass zu jeder Ursache eine Eingabe vorliegt. Die Ursache des Fehlers kann weiterhin offen sein.

**Unterbrechen und korrigieren** · Mit **Zur Ursachenliste** kannst du den Plan verlassen und Einträge wie oben beschrieben ändern oder zurücksetzen. Beim Ändern ersetzt du den bisherigen Befund. Beim Zurücksetzen wird die Prüfung wieder offen. **Unklar** zählt als erfasst. Eine Korrektur oder ein zusätzlicher Befund in der Ursachenliste passt den Plan ebenfalls an.

**Fortsetzen** · Beim erneuten Öffnen desselben Vergleichs zeigt **Prüfplan fortsetzen** den nächsten offenen Schritt. Ein vollständig bearbeiteter Plan lässt sich mit **Prüfplan ansehen** prüfen. Nur gespeicherte Ergebnisse und Notizen bleiben nach dem Schließen erhalten. Ein Wechsel der Messgröße oder des Vergleichsmodus beendet die Führung. Die App startet keine Messung.

#### Messwerte im Prüfplan

OBDetektiv wertet die passenden Abschnitte der gespeicherten Aufnahmen für den aktuellen Schritt aus. **Δ** bezeichnet die Änderung gegenüber der ersten Aufnahme. Bei mehreren Treffern zeigt die App die Spanne der Änderungen. Die Vergleichsschwellen dienen der Orientierung. Mittelwert und Median müssen die Änderung gemeinsam tragen. Auch eine wiederholte Abweichung kann mehrere Ursachen haben.

Beispiel für den Luftweg bei hoher Last

- In zwei Aufnahmen sinken der absolute Saugrohrdruck um 40 kPa und die Luftmasse um 20 g/s. Der Umgebungsdruck bleibt ähnlich. Bei geringerer Last bleiben beide Kanäle im gleichen Fahrmanöver und in derselben Temperaturklasse unter der Vergleichsschwelle. Das ergibt **Stützt die Ursache**.
- Sinken beide Werte auch bei geringerer Last, schlägt die App **Spricht dagegen** vor. Der Unterschied beschränkt sich dann nicht auf hohe Last.
- Fehlt die Gegenprobe in einer der Aufnahmen oder lassen sich die Druckwerte nicht vergleichen, erscheint **Unklar**. Fehlende Werte zählen nie als Null.

Weitere Prüfungen beziehen je nach Fragestellung etwa die AGR-Anforderung, die Luftmasse oder den Durchfluss im warmen Leerlauf und unter Last ein. Für den Druckabgleich bei 0 1/min müssen beide Druckwerte in jedem benötigten Rahmen dieselbe bekannte Antwortzeit haben. Zum Prüfen einer ungewöhnlichen ersten Aufnahme vergleicht die App die Treffer zusätzlich direkt miteinander. Erst mindestens drei untereinander ähnliche Treffer ohne gegenteiligen Befund stützen diesen Verdacht. Die Unabhängigkeit der Aufnahmen ist damit nicht belegt.

Fehlen Angaben wie Raildruck-Sollwert, Standzeit oder eine unabhängige Batteriespannung, zeigt die App die verfügbaren Messwerte und nennt die offene Frage. **Unklar** ist ein möglicher Eintrag. Du kannst den Schritt auch offen lassen. Die Vorschau selbst ändert keine Rangfolge. Ein gespeichertes Ergebnis bleibt deine manuelle, ungeprüfte Einschätzung. Derselbe Messwert liefert durch Übernahme keinen zweiten unabhängigen Beleg.

#### Gezielte Messung erfassen

Wenn für den offenen Prüfschritt Messwerte, eine Vergleichsphase oder unabhängige Angaben fehlen, erscheint unter dem Ergebnisvorschlag **Gezielte Messung vorgeschlagen**. Ein uneinheitlicher Befund allein löst keine Messanforderung aus.

1. Wähle **Messung vorbereiten**. Lies die benötigten Bedingungen und Einheiten. Bei einer Messreihe siehst du die benötigten Kanäle und den Referenzzustand. Für die Luftwegprüfung müssen beispielsweise das Manöver bei hoher Last und dieselbe Bewegung mit geringerer Last in einer Aufnahme vorkommen.
2. Wähle **Zur Erfassung**. Mit **Messreihe prüfen** öffnest du eine separate lokale OBDetektiv-Aufzeichnung im JSON-Format. Alternativ fragt die App je nach Prüfschritt nach einem Wertepaar mit fester Einheit oder nach Angaben zur ersten und zur weiteren Aufnahme. Gib bei manueller Erfassung auch Quelle, Messpunkt und Zeitbezug an. Kennzeichne eine unbekannte Zeit als unbekannt. Mit **Angaben prüfen** gelangst du zur Vorschau.
3. Lies die **Vorschau der Gegenprobe** oberhalb der Messwerte. **Zurück** und **Erfassung abbrechen** stellen den vorherigen Vorschlag wieder her. Mit **Vorschlag und Notiz aktualisieren** übernimmst du die Einschätzung in den offenen Prüfschritt. Wenn die ergänzte Notiz länger als 400 Zeichen wäre, bleibt die Eingabe zur Korrektur offen.
4. Überprüfe das Ergebnis. **Vorschlag übernehmen** füllt die Auswahl aus. Du kannst sie ändern oder selbst ein Ergebnis wählen. Erst beim Speichern ändern sich Rangfolge und Prüfplan. Änderst oder entfernst du den übernommenen Messblock in der Notiz, gilt wieder der Vorschlag aus den bisherigen Aufnahmen. Wenn du die Auswahl über **Vorschlag übernehmen** ausgefüllt hast, wird sie dabei zurückgesetzt.

**Aufzeichnung** · Der Prüfplan startet keine Fahrzeugabfrage und erteilt keine Freigabe. Verwende eine zeitlich getrennte Messreihe mit gleicher Fahrzeugangabe und Quelle. Bereite eine gegebenenfalls separat freigegebene passive ELM-Aufnahme im sicheren Stand unter **Live-Daten** vor. Für zusätzliche Kanäle ist **Erweiterte Werte mitlesen** erforderlich. Während der Fahrt nichts bedienen. Erst wieder im Stand auswerten und über **JSON speichern** sichern. Nicht unterstützte Kanäle nicht blind erneut anfragen. Wenn die Quelle auf Basiswerte begrenzt ist oder einen benötigten Kanal als nicht unterstützt meldet, bittet der Prüfplan um dokumentierte Werte aus einer unabhängigen Quelle. Liegen diese nicht vor, bleibt die Frage offen.

**Prüfumfang** · Die App prüft die zugehörigen Abschnitte auf vollständige, gültige Messkanäle. Für das Referenzmanöver gelten dieselben Zuordnungsfenster wie beim Vergleich. Fehlende Abschnitte, Zeitüberschneidungen und abgebrochene Aufnahmen verhindern die Übernahme. Die Zusammenfassung enthält Quelle, Messzeit und Abschnittsmittelwerte. Der Prüfplan ergänzt keine historischen Messwerte und speichert die zusätzliche Datei nicht im Termin. Behalte das Original für spätere Nachprüfungen.

**So entsteht der neue Vorschlag**

- Eine neue Messreihe wird abschnittsweise mit der ersten Aufnahme verglichen. Mittelwert und Median müssen die Abweichung gemeinsam bestätigen. Für die Frage, ob die erste Aufnahme ungewöhnlich ist, vergleicht die App den neuen Abschnitt auch mit den bisherigen Treffern.
- Bei der Luftwegprüfung sprechen niedrigere Werte für Druck und Luftmasse nur bei hoher Last für einen lastabhängigen Unterschied. Sinken beide Werte auch bei geringerer Last, spricht das dagegen. Fehlt in der ersten Aufnahme der passende Abschnitt bei geringerer Last, bleibt der Vorschlag **Unklar**, auch wenn die neue Aufnahme vollständig ist.
- Bei einem manuellen Wertepaar zeigt die App den ersten Wert minus den zweiten in der angegebenen Einheit. Die Schwellen dienen zur Orientierung. Für einen Sollwertvergleich musst du Zeitbezug und Messbedingungen selbst prüfen. Die Angaben bleiben ungeprüft. Freitext wird nicht in Messwerte umgedeutet.
- Bei mehreren übernommenen Gegenproben gilt der Vorschlag zur letzten. Jede bleibt ein einzelner Hinweis. Ein bestimmter Defekt oder eine erfolgreiche Reparatur lässt sich daraus allein nicht ableiten.

**Speichern** · Entwürfe sind an den aktuellen Schritt gebunden. Beim Wechsel von Termin, Vergleich oder Messgröße gehen ungespeicherte Eingaben verloren. Wenn du eine neue Messreihe unter **Live-Daten** erfasst, kann sich der aktive Termin ändern. Öffne anschließend den gewünschten Vergleich erneut. Nur die ausdrücklich gespeicherte Notiz mit dem manuellen Ergebnis bleibt erhalten.

#### Unklare und widersprüchliche Ergebnisse nachprüfen

Ein gespeichertes **Unklar** zählt weiterhin als bearbeiteter Schritt. OBDetektiv zeigt unter **Als nächste Gegenprobe empfohlen** die Ursache, den Anlass und die Vergleichsaufgabe an. Das gilt auch bei einem vollständig bearbeiteten Plan. Die Vorschläge werden nach jeder Korrektur und beim erneuten Öffnen des Vergleichs neu berechnet.

- **Widerspruch** · Eine manuelle Einschätzung und die Messauswertung derselben Ursache deuten in verschiedene Richtungen. Auch gegenläufige starke Messhinweise werden benannt. Bei gleicher Vergleichsgrundlage haben solche Widersprüche Vorrang.
- **Uneinheitliche Messreihen** · Bei einer Richtungsumkehr oder uneinheitlicher Bestätigung prüfst du die betroffenen Verläufe getrennt. Eine einzelne weitere Aufnahme kann einen Widerspruch offenlassen.
- **Mehrere Erklärungen** · Werden mehrere Ursachen gestützt, hilft ein getrennter Vergleich. Die Ursachen können gleichzeitig zutreffen. Wenn alle Ergebnisse dagegen sprechen, prüfe die Referenz mit einer weiteren unabhängigen Aufnahme.

**Welche Messmöglichkeiten hat OBDetektiv erkannt?**

Öffne **Im Profil erkannt**. Zu jeder erkannten Quelle siehst du ein Beispiel mit Aufnahmezeit, Termin, Speicherstand und Messrahmen. Eine Quelle kann früher verfügbar gewesen sein und heute fehlen. Ein leeres Ergebnis lässt die Verfügbarkeit offen.

| Quelle | Was in einem Messrahmen vorliegen muss |
|---|---|
| Basiswerte | Geschwindigkeit, Drehzahl, Last und Kühlmitteltemperatur |
| Zusatzwerte | Alle vier Basiswerte und mindestens ein Zusatzwert wie der Umgebungsdruck |
| Druckpaar bei Motorstillstand | Drehzahl und Geschwindigkeit null sowie Saugrohr- und Umgebungsdruck mit derselben dokumentierten Antwortzeit |

Für den konkreten Prüfschritt müssen alle geforderten Kanäle gemeinsam vorgelegen haben. Ein früher gemessener Raildruck belegt beispielsweise keine AGR-Rückmeldung. Eine abgebrochene Reihe zählt nicht. Fehlende oder außerhalb des Messbereichs liegende Werte liefern keinen Beleg. Für dokumentierte Sollwerte, unabhängige Messungen und Angaben zu den Messbedingungen bleibt deine Einschätzung maßgeblich.

Die Erkennung nutzt die Messreihen des Vergleichs und berücksichtigt außerdem die letzten 32 Speicherstände des Profils mit gleicher Terminquelle und Fahrzeugangabe. Auch die Quelle und die Fahrzeugangabe der Messreihe müssen übereinstimmen. Simulation, Import und experimentelle Messung bleiben getrennt. Zusätzliche Speicherstände liefern nur Hinweise auf Messmöglichkeiten. Sie ändern weder die Zahl der Auffälligkeiten noch deine Prüfergebnisse. Bei jedem Öffnen wird neu ausgewertet. Ohne Fahrzeugprofil entfällt die Erkennung.

**Wie aktuell und zuverlässig ist die Messmöglichkeit?**

Maßgeblich ist die Aufnahmezeit des letzten passenden Messrahmens. Das Datum einer Notiz oder einer Wiederherstellung spielt keine Rolle. Beim Öffnen des Vergleichs ermittelt OBDetektiv das Alter in vollen Tagen. Zeiten in der Zukunft und unbekannte Zeitpunkte geben keinen Vorrang.

- **Unter 30 Tagen** hat eine passende Messmöglichkeit bei gleichem diagnostischem Nutzen Vorrang vor einem Beleg, der 30 bis 89 Tage alt ist.
- **Innerhalb derselben Altersgruppe** haben mindestens zwei zeitlich getrennte Aufnahmen Vorrang vor einer einzelnen. OBDetektiv zählt nur passende Messreihen aus den letzten 90 Tagen. Überlappungen, Kopien und viele Messrahmen derselben Reihe erhöhen die Anzahl nicht.
- **Lückenhaft** bedeutet, dass es in diesen 90 Tagen neben passenden Werten auch Lücken bei den benötigten Kanälen gab. Das gilt etwa bei einer ungültigen Antwort, einer ausbleibenden Antwort oder einem Druckpaar ohne bestätigte gleiche Antwortzeit. Ein gar nicht angeforderter Kanal zählt nicht als Lücke.
- **Ab 90 Tagen** bleibt der letzte Beleg als historischer Hinweis sichtbar. Historische und lückenhafte Belege geben keinen Vorrang. Die Gegenprobe bleibt wählbar.

Die Zeitgrenzen sind Annahmen für die Planung. Die Wiederholbarkeit beschreibt, wie regelmäßig die benötigten Kanäle gemeinsam erfasst wurden. Sie belegt weder die Genauigkeit eines Sensors noch die heutige Verfügbarkeit.

#### Kontrollmessung im Prüfplan

**Kontrollmessung empfohlen** erscheint beim aktuellen Prüfschritt oder bei einer Gegenprobe, wenn der letzte vollständige Beleg mindestens 90 Tage alt ist oder die benötigten Kanäle lückenhaft sind. Die Quelle muss ausgewählt sein und die geschätzte Prüfzeit ins Budget passen. Ein einzelner neuerer Beleg ohne Lücken oder ein bisher unbekannter Kanal löst keine Kontrollmessung aus.

- **Alter Beleg** · Prüfe alle genannten Werte zusammen in einer aktuellen, separaten Aufnahme. Der bisherige Ergebnisvorschlag bleibt sichtbar.
- **Lücken** · Der Hinweis hebt die betroffenen Kanäle hervor, zum Beispiel den Umgebungsdruck in kPa. Für den Vergleich brauchst du weiterhin alle angeforderten Werte im passenden Fahrmanöver.
- **Druckpaar** · Verwende bei stehendem Fahrzeug und Motor ein aktuelles Paar aus absolutem Saugrohrdruck und Umgebungsdruck. Beide Antwortzeiten müssen bekannt und identisch sein. Manuelle Angaben bleiben ungeprüft.

Wähle bei einer Gegenprobe zuerst **Gegenprobe öffnen**. **Messung vorbereiten** führt dich durch die Erfassung. Du kannst im Vergleich auch ältere Aufnahmen prüfen. Die Vorschau weist auf ungeeignete Messzeiten für eine aktuelle Kontrolle hin. Die App startet keine Abfrage. Beachte die Hinweise zur Quelle und frage nicht unterstützte Werte nicht erneut ab.

#### Zuverlässigkeit nach der Kontrolle

1. Wähle **Messreihe prüfen …**. Bei einem Druckpaar sucht OBDetektiv in der Datei nach dem letzten gültigen Paar mit identischen Antwortzeiten und Stillstand. Nur passende, vollständige Aufnahmen aus demselben Messkontext können die Messquelle bestätigen.
2. Prüfe in der Vorschau die Änderung, etwa **lückenhaft → einmal belegt**. Mit **Vorschlag und Notiz aktualisieren** übernimmst du die Kontrolle in deinen Entwurf. Wenn du die zugehörige Notiz vor dem Speichern entfernst, verwirfst du auch die geplante Profiländerung.
3. Wähle und speichere dein Prüfergebnis. OBDetektiv speichert dabei den Beleg automatisch. Auch **Unklar** kann mit einer einwandfreien Aufnahme einhergehen. Ob eine Messquelle zuverlässig antwortet, sagt nichts darüber aus, welche Fehlerursache zutrifft.

Die Kontrolle muss jünger als 90 Tage sein und nach dem letzten gültigen Beleg und der letzten Lücke liegen. Sie darf sich zeitlich mit keiner ausgewerteten Profilaufnahme überschneiden. Zeitlich unpassende Dateien, weitere Aussetzer der benötigten Kombination, abgebrochene Messungen und manuelle Werte bestätigen die Quelle nicht.

Nach einer Lücke zählen für die erneute Einstufung nur zeitlich getrennte, gültige Aufnahmen seit der letzten Lücke. Eine aktuelle Kontrolle kann den Zustand **einmal belegt** wiederherstellen. Ab zwei solchen Aufnahmen gilt die Kombination als wiederholt belegt. Bei einem erneuten Aussetzer empfiehlt der Plan wieder eine Kontrolle. Unter **Im Profil erkannt** siehst du die Herkunft und den Messzeitpunkt. Für die konkrete Gegenprobe gelten die jeweils benötigten Kanäle.

Der Beleg bleibt beim Ändern oder Zurücksetzen des Prüfergebnisses erhalten. Für kompatible Termine des Profils berücksichtigt die App zusätzlich die letzten 32 Kontrollen nach Messzeit. Die Kontrollmessung erzeugt keinen weiteren Termin und keinen zusätzlichen Treffer im Vergleich. Bewahre die Originaldatei separat auf.

**Datenbank und Sicherung** · Die erste gespeicherte Kontrolle erweitert die lokale Datenbank auf Schema 7. Ältere Versionen mit Unterstützung bis Schema 6 können sie anschließend nicht mehr öffnen. Erstelle vorher eine private Sicherung, wenn du eine ältere Version weiter nutzen möchtest.

**Wie viel Zeit hast du und welche Daten liegen vor?**

Öffne **Zeit und Messquellen**. Wähle die Zeit **je Gegenprobe** und entferne Häkchen bei Messquellen, die du nicht nutzen kannst. Vor der ersten Änderung sind alle Quellen zugelassen und es gibt kein Zeitlimit. Eine ausgewählte Quelle bestätigt noch keine geeigneten Messwerte.

- **Mit Fahrzeugprofil** speichert OBDetektiv jede Änderung automatisch im Hintergrund. Beim nächsten Öffnen eines beliebigen Termins desselben Profils gelten wieder deine Einstellungen. Das gilt auch nach einem Neustart und beim Vergleich mehrerer Termine. Maßgeblich ist die Profil-ID. Zwei gleich benannte Profile bleiben getrennt.
- **Ohne Fahrzeugprofil** gilt die Auswahl nur für den geöffneten Vergleich. Beim nächsten Öffnen gelten die Standardwerte.
- **Standardwerte wiederherstellen** hebt das Zeitlimit auf und lässt alle Quellen wieder zu. Bei einem zugeordneten Termin gilt das für das ganze Profil. Die Prüfergebnisse, Notizen und Speicherstände des Termins bleiben erhalten.
- **Bei einem Speicherfehler** bleibt die aktuelle Auswahl im geöffneten Prüfplan sichtbar. Mit **Speichern erneut versuchen** kannst du den Vorgang wiederholen. Hat ein anderes Fenster das Profil zwischenzeitlich geändert, öffne den Vergleich erneut und prüfe die dort gespeicherten Werte.

**Kompatibilität** · Die erste gespeicherte Abweichung von den Standardwerten erweitert die lokale SQLite-Datenbank auf Schema 6. Ältere Programmstände mit Unterstützung bis Schema 5 können sie anschließend auch nach einem Zurücksetzen der Auswahl nicht mehr öffnen. Erstelle vorher eine private Sicherung, wenn du die ältere Fassung weiter nutzen möchtest.

| Vorhandene Daten | Geschätzte Prüfzeit |
|---|---:|
| Angaben zu den Messbedingungen | 3 Min. |
| Aufnahme mit Basiswerten, zeitgleiches Druckpaar bei Motorstillstand oder unabhängige Vergleichsmessung | 5 Min. |
| Aufnahme mit Zusatzwerten oder dokumentierte Soll- und Istwerte | 10 Min. |
| Eine Aufnahme mit zwei Laststufen oder warmem Leerlauf und Lastfahrt | 15 Min. |

Die Werte sind grobe Annahmen für das Prüfen vorhandener Daten. Beschaffung, Fahrten und Wartezeiten kommen gegebenenfalls hinzu. Die beiden Aufnahmearten bezeichnen den Bedarf der Aufgabe. Ein Protokoll mit Zusatzwerten kann auch Basiswerte enthalten. Lass in diesem Fall beide Häkchen gesetzt.

Beispiel für einen Vergleich mit zwei offenen Gegenproben. Bei 15 Minuten kann der Abgleich des Luftwegs bei zwei Laststufen zuerst kommen. Bei zehn Minuten bleibt die Prüfung der Betriebsbedingungen mit Zusatzwerten möglich. Fehlen auch diese Daten, zeigt der Plan für beide Aufgaben den Grund und gibt keine Empfehlung ab. Du kannst jede Aufgabe weiterhin öffnen und die Anforderungen prüfen.

**Wie die Priorität entsteht**

1. Eine Gegenprobe kommt für die Empfehlung infrage, wenn eine Erfassung vorgesehen ist, die Messquelle zugelassen ist und die Prüfzeit ins Budget passt. Zuerst kommen Vergleiche mit geeigneter Messgrundlage. Danach folgen manuell zu beurteilende Angaben, Vergleiche mit bekannter Messlücke und zuletzt Aufgaben ohne verfügbare Erfassung. Wenn etwa die Referenz keine passende niedrigere Laststufe enthält, kann eine neue Fahrt allein diese Lücke nicht schließen.
2. Innerhalb dieser Gruppen haben Widersprüche zur Messauswertung Vorrang. Für jede Gegenprobe berechnet OBDetektiv die Rangfolge zweimal. Einmal würde die neue Antwort die Ursache stützen, einmal würde sie dagegen sprechen. Alle anderen Antworten bleiben gleich.
3. Am meisten trennt eine Gegenprobe, die je nach Antwort eine andere Ursache an die Spitze bringt. Danach folgen eine Änderung beim geteilten ersten Rang, eine Änderung auf hinteren Rängen und schließlich eine Prüfung, bei der der eigene Rang gleich bliebe. Bei gleichem Nutzen berücksichtigt der Prüfplan Aktualität und Wiederholbarkeit der benötigten Messwerte. Danach entscheiden die kürzere Prüfzeit und der Anlass. Abgewählte Quellen und das Zeitlimit gelten auch für erkannte Messmöglichkeiten.

**Priorität 1** bezeichnet den Vorrang der Gegenprobe. Der **Rang** einer Ursache beschreibt dagegen die aktuelle Beleglage. Aus diesen Angaben lässt sich keine Fehlerwahrscheinlichkeit ableiten. Bei geteilter Priorität wählt die App die erste Ursachenkennung in stabiler Sortierung als Einstieg. Auch die übrigen Gegenproben bleiben verfügbar. Diese Vorschau verändert weder Ergebnisse noch Fortschritt.

Mit **Weitere Gegenprobe** blätterst du durch die Vorschläge. **Zur Empfehlung** bringt dich zum ersten Vorschlag zurück. Schließe eine laufende Eingabe zuerst ab. Wähle **Gegenprobe öffnen**, um die betreffende Ursache und ihre bisherige Notiz aufzurufen. Die Auswahl für das neue Ergebnis ist leer. Mit **Messung vorbereiten** öffnest du die passende Erfassung. Die gleichen Anforderungen an Quelle, Fahrzeug, Zeiträume und Messqualität gelten weiterhin.

**Beispiel** · Die Luftwegprüfung blieb unklar. Wähle eine weitere Aufnahme mit derselben Bewegung, ähnlichem Umgebungsdruck und zwei Laststufen. Vergleiche Druck und Luftmasse je Laststufe mit der ersten Aufnahme. So lässt sich unterscheiden, ob die Abweichung auf hohe Last begrenzt ist.

**Ergebnis aktualisieren** ersetzt die bisherige Einschätzung und Notiz für diese Ursache. Der Prüfplan zählt sie weiterhin einmal. Über **Ohne Änderung zurück zum Prüfplan** verwirfst du den Entwurf. Eine laufende Erfassung musst du vorher abschließen oder abbrechen.

Wenn eine Gegenprobe unklar bleibt oder deine Auswahl der angezeigten Messauswertung widerspricht, erscheint bereits vor dem Speichern ein weiterer Hinweis. Eine zusätzliche Messdatei und ihr Vorschlag bleiben Teil der Vorschau. Nach dem Speichern beruhen die Gegenproben auf den ursprünglichen Vergleichsaufnahmen und deinen gespeicherten Ergebnissen. Die App wertet den Text deiner Notizen dafür nicht aus.

#### Nächster Prüfschritt

Unter der Rangliste zeigt OBDetektiv die nächste Prüfung mit einer kurzen Begründung an. Nach dem Speichern bleibt die bearbeitete Ursache ausgewählt. Wenn die Empfehlung eine andere Ursache betrifft, wechselt **Ursache auswählen** zu deren Prüfschritt und Auswertung. Der Wechsel speichert kein Ergebnis. Gib die Notiz erst bei der passenden Ursache ein.

**Beispiel** · Der Luftweg steht auf Rang 1. Du dokumentierst, dass Druck und Luftmasse nur unter hoher Last abweichen, und wählst **Stützt die Ursache**. Der Luftweg kann auf Rang 1 bleiben. Als Gegenprobe kann OBDetektiv jetzt vorschlagen, zwei Treffer mit einer unabhängigen Aufnahme zu vergleichen. So lässt sich prüfen, ob bereits die erste Messreihe ungewöhnlich war.

Ohne Eingabe beginnt OBDetektiv mit dem ersten Vorschlag auf Rang 1. Danach kommen zuerst die bestplatzierten Ursachen ohne Ergebnis infrage. Auch **Unklar** zählt als bereits geprüft. Innerhalb desselben Rangs entscheidet die folgende Reihenfolge, sofern die jeweilige Prüfung noch offen ist.

1. Bei abweichenden Betriebsbedingungen zuerst passende Abschnitte auswählen.
2. Bei einer manuell gestützten Ursache die Referenzmessung gegenprüfen.
3. Bei unklarem Ergebnis den Messkanal unabhängig prüfen.
4. Ansonsten die Reihenfolge der Liste beibehalten.

Sind alle Ursachen bearbeitet, empfiehlt OBDetektiv bei unklaren Ergebnissen zusätzliche Vergleichswerte. Ist kein Ergebnis unklar und wurde mindestens eine Ursache gestützt, folgt eine unabhängige Gegenprobe. Sprechen alle Ergebnisse gegen die Vorschläge, prüfe die Vergleichsgrundlage. **Ergebnis zurücksetzen** bringt die entsprechende Prüfung wieder in die Auswahl.

Die Empfehlung wird für jede Auffälligkeit aus der Rangliste und den aktuell gespeicherten Ergebnissen abgeleitet. Notiztexte werden nicht ausgewertet. Es werden keine Fahrzeugabfragen gestartet.

### Einen früheren Speicherstand wiederherstellen

1. Unter **Berichte & Replay** den gewünschten Termin mit **Termin öffnen** laden. Die **Versionshistorie** bezieht sich auf den geöffneten Termin. Die Auswahl in der Liste der gespeicherten Termine allein wechselt den Termin noch nicht.
2. **Versionshistorie** öffnen. Die früheren Stände sind nach Standnummer absteigend sortiert. Anhand von Datum und Uhrzeit einen Stand auswählen. Die Vorschau zeigt Notizen und die vorhandenen Befunde und Messungen. **Schließen** lässt den Termin unverändert.
3. **Stand … wiederherstellen** wählen. Dabei übernimmt OBDetektiv die vollständige ausgewählte Fassung mit allen damaligen Feldern. Termin-ID, Profil und Beginn bleiben gleich. Die Messungen behalten ihre Erfassungszeiten und ihre Herkunft. Geräteverbindungen und Freigaben bleiben ausgeschaltet.

Wenn du bei Stand 5 den Stand 2 wiederherstellst, entsteht Stand 6 mit dem Inhalt von Stand 2. Um zurückzukehren, wähle anschließend Stand 5. Die nächste Änderung wird wie gewohnt automatisch gespeichert. Scheitert eine Speicherung, zuerst die Ursache beheben und den Termin erneut speichern. Hat ein anderes Fenster bereits einen neueren Stand geschrieben, die Liste aktualisieren und den Termin erneut öffnen.

Die Liste enthält abgeschlossene Speicherungen. Mehrere Eingaben können in einem Stand zusammengefasst sein. Bei älteren Terminen beginnt die Historie mit der letzten noch vorhandenen Fassung. Frühere, bereits überschriebene Daten lassen sich nicht nachträglich rekonstruieren.

### Nach einem Absturz

Beim nächsten Start erscheint über der Übersicht **Letzten Diagnosetermin wiederherstellen?** Der Hinweis nennt das Profil, die Kurz-ID und die letzte Speicherung des zuletzt aktiven gespeicherten Termins. Das kann auch ein älterer Termin sein, den du nur noch einmal geöffnet hast.

- **Wiederherstellen** prüft den gespeicherten Stand, wählt das zugehörige Profil oder „Ohne Profil“ und öffnet **Berichte & Replay**. Die App startet keine Messung und übernimmt keine Adapterfreigaben.
- **Überspringen** schließt den Hinweis. Der Termin bleibt in der Liste und lässt sich später von Hand öffnen.

Nach normalem Schließen erscheint der Hinweis nicht. Ein zweites laufendes Fenster löst ihn ebenfalls nicht aus. Bei einem plötzlichen Abbruch können noch nicht gespeicherte Eingaben oder Messwerte aus einem laufenden Vorgang fehlen. Ist der Termin nicht mehr verfügbar, öffnet die App keinen Ersatztermin.

Der HTML-Bericht ist ein eigenständiger Export zum Lesen und Drucken.

Gespeichert werden Fahrzeugtext, Profilzuordnung, Notizen, Außentemperatur, Vergleichsbedingungen und Begründung, Fehlerlisten einschließlich der Information zum letzten Versuch, Messreihe, Fahrzeugdaten und Batterie-Messpunkte, soweit vorhanden. Die App berechnet die Auswertungen beim Öffnen neu. Verläufe und Wartungsdaten bleiben eigenständige Datenquellen. Geräteauswahl, Einwilligungen, laufende Abfragen, Transportprotokolle und Exportfreigaben werden nicht wiederhergestellt. Die App stellt keine Verbindung zum Fahrzeug her.

**Früher erfasst** kennzeichnet die Beobachtungen aus einer früheren Programmsitzung. Eine neue Messreihe wird nach dem Neustart getrennt von früheren Fehlerlisten und Freeze Frames beurteilt. Pro Messart enthält ein Termin den zuletzt übernommenen Stand. Für einen Vorher-Nachher-Vergleich den ersten Termin sichern und **Neuer Termin** wählen.

**Datenschutz** · Der Speicherort ist standardmäßig `%LOCALAPPDATA%\OBDetektiv\history.db`. Die lokale Datenbank und ihre Sicherungen enthalten die Eingaben unverschlüsselt, auch mögliche Fahrgestellnummern im Freitext. Ein einzelner Stand ist auf 16 MiB begrenzt. Alle Stände bleiben bis zum Löschen des Termins erhalten, auch frühere Notizen. Die Datenbank und ihre Sicherungen können entsprechend wachsen. Vor der ersten Änderung eines Termins empfiehlt sich eine private Sicherung der bestehenden Fahrzeugakte. Die nächste Speicherung eines Termins, auch eine automatische, aktualisiert ältere Datenbanken auf Schema 4. Programmversionen mit Unterstützung für Schema 1 bis 3 können die aktualisierte Datenbank nicht öffnen. Die [Anleitung zur Fahrzeugakte](HISTORY.md) erklärt die Sicherung und das gezielte Löschen eines Termins per CLI. Vor dem Löschen erzeugt das Programm eine lokale Sicherung, die den Termin weiterhin enthält.

Eine erneute Adapterauswahl verwirft Portbindung, Einwilligung und aktuelles Rohprotokoll. Die ausgewerteten Fehlerlisten bleiben bei ihrem Termin. Bei einem Abbruch oder einer unvollständigen Folgelesung nach einer vollständigen Lesung nennt die Ansicht den früheren Befund ausdrücklich. Die aktuelle Abfrage lässt sich daraus nicht wiederholen. Ein nicht gelesener Speicher ist kein leerer Speicher.

Der bisherige Batterie-Verlauf bleibt im unzugeordneten Bestand. Neue Tests mit Profil haben eine eigene Datei je Profil. Für die Chronik lassen sich Modul und Quelle eingrenzen. Eine Termin-ID zeigt die zugehörigen Beobachtungen der in der App geöffneten Termine. Ältere Archivdaten ohne ID werden nicht anhand eines ähnlichen Zeitpunkts zugeordnet. Die Filter ändern die HTML-Akte nicht.

## Den nächsten Schritt nachvollziehen

Auf der Übersicht führt **Tempomat prüfen** zum Signalmonitor. Dort „SET fällt im Motor aus“ wählen, **Vergleich simulieren** und zur Übersicht zurückgehen. In der Simulation erkennt Modul 16 die Betätigung, 01 bleibt im Ausfallzyklus konstant. Die erste Gegenprobe betrifft Definition, Polarität und Bedienfolge. Erst bei bestätigter Zuordnung ist die Weiterleitung oder eine Freigabebedingung eine sinnvolle weitere Frage.

„Timeout bei SET“ zeigt die fehlende Phase „während“. Der Vergleich zählt fünf von sechs möglichen Phasenpaaren der beiden relevanten Spuren über A und B. Die angegebene größte Lücke liegt innerhalb einer Spur. Sie belegt keine Synchronität der Steuergeräte. Bei einer offenen Zuordnung, einem Softwarewechsel oder einem Spannungsstopp entfällt die Ursachenaussage. Das Prüfergebnis einer ausgewerteten Diagnoseakte nutzt die vorhandene Evidenzrevision, die offenen Schritte, zugehörige Hypothesen und die historische Modulreferenz, sofern vorhanden.

Unter **Eigene Zündzyklen öffnen** lassen sich zwei bis 32 private Zyklusdateien auswerten. Je Signal dient der erste vollständige, zugeordnete Zyklus mit bekannter Funktionsangabe als Vergleichsbasis. Geänderte Steuergerätekennung, Software, Antwort-ID, Definition oder Polarität sperren den betreffenden Vergleich. Der Zähler zeigt auffällige unter vollständigen Beobachtungen für die jeweils gemeldete Funktion. Fehlende Phasen, unklare Funktion und Spannungsstopps bleiben separat. Die Angaben sind keine Wahrscheinlichkeiten. Eine gewechselte Zündung oder eine tatsächliche Tempomatfunktion kann das Programm aus der Aufnahme allein nicht nachweisen.

## Messungen und Betriebsbedingungen

- Die Verbrauchsberechnung integriert zwischen zwei gültigen Werten. Mehr als 30 Sekunden Abstand, fehlende Endpunkte und Zeitintervalle ohne positive Dauer liefern keinen Beitrag. In Fahrt gelten mindestens 5 km/h im Intervallmittel. Die Fahrtübersicht enthält zusätzlich Standzeit. Die Anzeige nennt die abgedeckte Zeit und Strecke. Mindestens vier Intervalle und je 80 Prozent Zeit- und Streckenabdeckung sind für die jeweilige Rate nötig. Die Gesamtangabe erfordert außerdem mindestens einen erfassten Kilometer. Nur für Benziner gibt es ersatzweise eine gekennzeichnete Luftmassenschätzung.
- Bei ELM-Messungen bleiben vorhandene UTC-Antwortzeiten am Einzelwert erhalten. Der letzte vollständige Rahmen und der Abbruchgrund mit Messgröße bleiben getrennt. Für MAP und Luftdruck zählt die Auswertung nur Werte desselben Rahmens. Bekannte unterschiedliche Empfangszeiten oder einseitig fehlende Zeiten sperren das Paar. Bei älteren Dateien oder Simulationen ohne beide Einzelzeiten wird die gemeinsame Rahmenzugehörigkeit ausgewiesen. Eine Gleichzeitigkeit ist damit nicht bewiesen. Sequenzielle ELM-Antworten können daher zu keinem bewertbaren Druckpaar führen.
- Der Freeze-Frame-Abgleich verlangt eine zeitlich spätere, passende Messquelle. Er prüft vorhandene Werte für Last (±5 Prozentpunkte), Geschwindigkeit (±10 km/h), Drehzahl (±250 U/min) und Kühlmittel (±5 °C). Drei passende Stichproben über mindestens eine Sekunde ohne Lücke über 30 Sekunden gelten als erfasste Gelegenheit. Die Zeit der Auslesung ist kein erfundener Fehlerzeitpunkt.
- Bei der Ereignisnachprüfung zählen die Bedingungen der Regel und die früher beobachteten Lastbereiche in Zehn-Prozentpunkt-Schritten. Fehlt z. B. die nötige Fahrt trotz passender Last, bleibt der Vergleich offen. Für die Mindestdauer und Lücken gelten die jeweiligen Paketvorgaben. Ein bestandenes Selbsttestergebnis erlaubt keine Reparaturbestätigung.
- Unter **Berichte & Replay → Eigene Vergleichsfahrt** gehören zu einer privaten Referenz sowohl Bedingungen als auch die Begründung der persönlichen Einschätzung. Die spätere Aufnahme muss zu Quelle, Profil und Fahrzeugbezeichnung passen. Die Gegenüberstellung gruppiert Messungen nach zehn Lastpunkten, 250 U/min und 10 km/h und zeigt Mittelwerte der gemeinsam belegten Bereiche. Fehlende Bereiche bleiben offen. Diese Einteilungen sind nachvollziehbare Heuristiken ohne Herstellervorgabe.

## Offline-CLI

Nach einem Release-Build im Projektverzeichnis ausführen. Die ersten fünf Aufrufe benötigen keine Eingabedateien.

```powershell
$cli = 'src/OBDetektiv.Cli/bin/Release/net10.0/OBDetektiv.Cli.dll'
dotnet $cli help visit-report
dotnet $cli next-check demo set
dotnet $cli next-check demo gap
dotnet $cli gra-cycle demo software
dotnet $cli visit-report termin-neu.html --fault-lab multi

dotnet $cli next-check akte.json
dotnet $cli gra-cycle series a.json b.json c.json
dotnet $cli quality boost messung.json
dotnet $cli quality key-on messung.json
dotnet $cli freeze-coverage fahrzeugdaten.json spaeter.json
dotnet $cli repair-compare examples/q5-offline-package.json vorher.json nachher.json
dotnet $cli reference-drive mark $profilId vorher.json 'Motor warm' 'Temperatur stabil' referenz-neu.json
dotnet $cli reference-drive compare $profilId referenz-neu.json nachher.json
```

Für eigene Aufnahmen ist `$profilId` die lokale Profil-ID mit 32 Hex-Zeichen, für Simulationen ein einzelnes Minuszeichen. Die Profilangabe wird vom Nutzer zugeordnet und bestätigt keine Fahrzeugidentität. Die Gruppenhilfe ist über `help` oder `help BEFEHL` erreichbar.

Die neuen Referenzdateien enthalten Messwerte ohne Rohantworten. Private Messdateien, Gerätedaten und Prüfprotokolle können weiterhin sensible Informationen enthalten. Der CSV-Export über Desktop und CLI enthält Antwortzeit und Qualitätsangabe, keine Rohbytes. Neue HTML-Berichte, private Referenzen und Messungsexporte benötigen einen freien Dateinamen. Es erfolgt kein automatischer Upload. Daten bleiben lokal und sind nicht verschlüsselt.
