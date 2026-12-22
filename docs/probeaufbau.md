# Probeaufbau und Ergebnisse (RS-01)

## Durchführung

1. Testanwendung in der freigegebenen Umgebung starten.
2. Für ein neues Profil Prozessname und Fenstertitel ermitteln. Die Ausgabe zeigt auch Titel anderer Fenster und bleibt
   deshalb auf der Konsole:

   ```powershell
   .\ReleaseScout.Probe.exe --list
   ```

3. Profil nach [profilformat.md](profilformat.md) ausfüllen und freigeben.
4. Prüfung starten und das Testfenster währenddessen bedienen:

   ```powershell
   .\ReleaseScout.Probe.exe --profile scout-testapp --seconds 30 --out C:\Temp\probe --save-image
   ```

Das Ergebnis nennt Windows-Version, RDP-Sitzung, DPI, Verfügbarkeit des Einzelbilds und beobachtete
UI-Automation-Ereignisse. Der JSON-Bericht enthält keine Titel, Beschriftungen oder Feldinhalte, das optionale Bild schon.

## Verhalten bei fehlender Zuordnung

Gilt für beide Anwendungen: Ohne passendes Profil, Fenster oder Testnachweis entsteht kein Bild. Schritte und Funde bleiben
als Text möglich.

| | Scout Test-App | MEDICAL OFFICE |
|---|---|---|
| Erlaubter Teststart | Startmenü, lokale Installation | offen, siehe [missionen.md](missionen.md) |
| Fensteraufnahme | freigegeben | im Profil gesperrt, bis die IT die Werte geprüft hat |

## Ergebnisse

„Wine“ steht für einen Lauf der Windows-Programme mit Wine 9 unter Linux am 22.12.2026. Das ersetzt keinen Test unter Windows.
Die automatischen Tests für die Spalte „Windows“ sind vorhanden (`tests/ReleaseScout.Windows.Tests`), aber noch nicht gelaufen.

| Prüfung (Scout Test-App) | Wine | Windows | MEDICAL OFFICE |
|---|---|---|---|
| Einzelbild des Hauptfensters | nicht prüfbar, Wine liefert ein leeres Bild | offen | offen |
| Bild eines offenen Dialogs | nicht prüfbar | offen | offen |
| Verdeckendes fremdes Fenster nicht im Bild | nicht prüfbar | offen | offen |
| Minimiertes Fenster wird abgelehnt | bestanden | offen | offen |
| Beendeter oder neu gestarteter Prozess wird abgelehnt | bestanden | offen | offen |
| UI-Automation-Ereignisse | nicht prüfbar, fehlt in Wine | offen | offen |
| DPI-Skalierung 100, 150 und 200 % | nicht geprüft | offen, von Hand | offen |
| RDP-Sitzung einschließlich Trennen | nicht geprüft | offen, von Hand | offen |
| Sperrbildschirm unterbricht die Aufnahme | bestanden mit nachgestellter Windows-Nachricht | offen | entfällt |
