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

Automatisch geprüft am 22.12.2026 auf einem GitHub-Rechner mit Windows
([CI-Lauf 51078219890](https://github.com/UweHenker/ReleaseScoutArena/actions/runs/51078219890)), einmal aus dem Build und einmal
mit den per MSI installierten Programmen. Bilder und Probebericht liegen dort im Artefakt `pruefnachweise`. Ein Lauf auf einem
Support-PC steht noch aus.

| Prüfung | Scout Test-App | MEDICAL OFFICE |
|---|---|---|
| Einzelbild des Hauptfensters | bestanden | offen |
| Bild eines offenen Dialogs | bestanden | offen |
| Verdeckendes fremdes Fenster nicht im Bild | bestanden | offen |
| Minimiertes Fenster wird abgelehnt | bestanden | offen |
| Beendeter oder neu gestarteter Prozess wird abgelehnt | bestanden | offen |
| UI-Automation meldet Schaltfläche und Dialog | bestanden | offen |
| Sperrbildschirm unterbricht die Aufnahme | bestanden mit nachgestellter Windows-Nachricht | entfällt |
| DPI-Skalierung 100, 150 und 200 % | offen, von Hand | offen |
| RDP-Sitzung einschließlich Trennen | offen, von Hand | offen |

Grenze der UI-Automation: Windows meldet Ereignisse zeitversetzt. Ein Dialog, der sofort wieder schließt, kann deshalb fehlen. Das
ist für die automatische Erkennung (RS-10) zu berücksichtigen, Schritte von Hand bleiben maßgeblich.
