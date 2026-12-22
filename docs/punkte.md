# QS-Entscheidungen, Punkte und Rangliste

## Entscheidungen

| Aktion | Status danach | Punkte |
|---|---|---|
| Bestätigen | Bestätigt | Gutschrift nach aktuellem Regelwert |
| Duplikat mit Hauptfund | Duplikat | keine |
| Verwerfen, mit Grund | Verworfen | keine |
| Rückfrage, der Melder antwortet | Rückfrage, dann wieder Offen | keine |
| Entscheidung zurücknehmen, mit Grund | Offen | Gegenbuchung einer Gutschrift |

- Status, Verlauf und Buchung werden zusammen gespeichert oder gar nicht.
- Jedes Formular trägt eine Vorgangs-ID und den gelesenen Stand. Erneutes Senden bleibt ohne Wirkung, eine zweite Entscheidung
  auf veraltetem Stand wird abgelehnt.
- Ein Hauptfund mit Duplikaten lässt sich nicht verwerfen, solange die Duplikate auf ihn verweisen.

## Punkte

- Startwert sind 10 Punkte je bestätigtem Hauptfund. Admins ändern ihn je Anwendung mit Begründung, er gilt ab der nächsten
  Bestätigung.
- Buchungen werden nie geändert oder gelöscht. Korrekturen sind eigene Buchungen mit Grund und Urheber, auch für frühere Quartale.
- **Es zählt das Quartal, in dem der Fund eingegangen ist**, nicht das der Entscheidung. Ein Widerruf wirkt deshalb immer im
  richtigen Quartal, und die Rangliste passt zur QS-Liste.

## Rangliste

`/rangliste` zeigt je Anwendung und Quartal Rang, Namen und Punkte, sonst keine Inhalte. Die Seite lädt alle 30 Sekunden neu und
folgt ohne Auswahl dem laufenden Quartal. Bei Gleichstand gilt derselbe Rang, der nächste wird übersprungen (1, 1, 3). Offene
Rückfragen zählen als offene Meldungen. Auch das Gerät im Teamraum braucht ein zugeordnetes Konto.
