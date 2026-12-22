# Missionen

## Scout Test-App: Termin verschieben

- **Teststart:** Scout Test-App aus dem Startmenü. Alle Personen und Termine sind erfunden und nach jedem Start neu.
- **Build:** steht im Fenstertitel und wird vom Rekorder übernommen.
- **Auftrag:** Einen Termin auf einen anderen Tag legen, ohne die Dauer zu ändern.

1. „Testperson Alpha“ auswählen (07.01.2030, 45 Minuten).
2. „Termin bearbeiten …“ wählen.
3. Tag auf 08.01.2030 ändern und speichern.

**Soll:** Der Termin liegt am 08.01.2030 und dauert weiterhin 45 Minuten.
**Ist:** Der Termin dauert nur noch 15 Minuten. Der Fehler ist Absicht (`Appointment.ChangeTo`).

## MEDICAL OFFICE: Vorlage

Von QS und IT auszufüllen. Ohne diese Angaben gilt die Mission nicht als vorbereitet.

| Angabe | Wert |
|---|---|
| Freigegebene Testinstanz und Verantwortliche | offen |
| Release und Build | offen |
| Synthetischer Testdatenstand und Weg zum Zurücksetzen | offen |
| Erlaubter Teststart (Verknüpfung, Konto, lokal oder RDP) | offen |
| Fachlicher Auftrag | offen |
| Schritte mit Soll-Ergebnis | offen |
