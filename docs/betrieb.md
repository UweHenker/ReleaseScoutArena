# Betrieb des Intranet-Dienstes

Ein Windows-Dienst mit eigener .NET-Laufzeit und einer SQLite-Datei. Nur der Dienst greift auf die Datenbank zu, Rekorder und
Browser sprechen ausschließlich mit ihm.

## Einrichten

1. `build/publish-intranet.ps1` ausführen oder das CI-Artefakt `intranet` nehmen und nach
   `C:\Program Files\ReleaseScoutIntranet` kopieren.
2. Dort `appsettings.Local.json` anlegen. Adresse und Zertifikat an den Host anpassen:

   ```json
   {
     "Database": { "Path": "D:\\ReleaseScout\\scout.db" },
     "Kestrel": {
       "Endpoints": {
         "Https": {
           "Url": "https://scout.firma.example",
           "Certificate": { "Subject": "scout.firma.example", "Store": "My", "Location": "LocalMachine" }
         }
       }
     }
   }
   ```

3. Den Datenordner nur für das Dienstkonto und die Administratoren freigeben. Support-Konten brauchen keinen Zugriff.
4. Konten, Profil und Release anlegen (im Programmordner, als Administrator):

   ```powershell
   .\ReleaseScout.Intranet.exe participant set FIRMA\konto support "Anzeigename"
   ```

   ```powershell
   .\ReleaseScout.Intranet.exe profile approve profiles\scout-testapp.profile.json
   ```

   ```powershell
   .\ReleaseScout.Intranet.exe release open SCOUT-TESTAPP 26.1 0.3.0.0
   ```

5. Dienst anlegen. Für Kerberos braucht das Dienstkonto einen SPN `HTTP/scout.firma.example`, sonst nutzt Windows NTLM.

   ```powershell
   New-Service -Name ReleaseScoutIntranet -BinaryPathName '"C:\Program Files\ReleaseScoutIntranet\ReleaseScout.Intranet.exe"' -Credential FIRMA\svc-scout -StartupType Automatic
   ```

6. Adresse auf den Support-PCs setzen, am besten per Gruppenrichtlinie. Der Rekorder nimmt nur `https://` an:

   ```powershell
   reg add HKLM\SOFTWARE\ReleaseScoutArena /v ServerUrl /d https://scout.firma.example
   ```

Das erste Admin-Konto entsteht mit `participant set … admin …`. Weitere Teilnehmer und Releases lassen sich danach im Browser
pflegen, die Freigabe eines Profils bleibt ein Befehl auf dem Server.

Alle Befehle zeigt `ReleaseScout.Intranet.exe hilfe`.

## Rollen

| Rolle | Rechte |
|---|---|
| `support` | Meldungen einreichen, eigene Meldungen sehen |
| `qa` | alle Meldungen sehen und entscheiden |
| `admin` | wie `qa`, dazu Teilnehmer, Releases, Missionen und Punkte verwalten |

Jede Anfrage prüft das Konto neu. Eine Deaktivierung wirkt sofort. Fremde Meldungen beantwortet der Dienst wie nicht vorhandene.

## Sicherung und Wiederherstellung

Die Bilder liegen in der Datenbank, eine Sicherung ist deshalb eine einzige vollständige Datei. Sie geht im laufenden Betrieb und
wird nach dem Schreiben geprüft:

```powershell
.\ReleaseScout.Intranet.exe backup D:\Sicherung\scout-2026-12-22.db
```

Zum Wiederherstellen den Dienst beenden. Der bisherige Stand bleibt neben der Datenbank erhalten:

```powershell
.\ReleaseScout.Intranet.exe restore D:\Sicherung\scout-2026-12-22.db
```

Neben der Datenbank liegt der Ordner `scout.db.keys` mit den Schlüsseln für den Formularschutz. Er ist an den Server gebunden und
muss nicht gesichert werden, der Dienst legt ihn bei Bedarf neu an.

Vorschlag für den Pilot: täglich über die Aufgabenplanung sichern und das Ergebnis auf ein anderes System kopieren. Vor jedem
Programmupdate sichern, denn der Dienst aktualisiert das Datenbankschema beim Start.

## Grenzen

| Grenze | Wert |
|---|---|
| Einträge je Meldung | 200 |
| Bild | 8 MB |
| Bilder je Meldung | 20 MB |
| Titel / Textfeld | 200 / 4000 Zeichen |

## Festzulegen vor dem Pilot

Diese Entscheidungen trifft die IT, sie sind Teil der Abnahme von RS-03:

| Frage | Vorschlag | Verantwortlich |
|---|---|---|
| Betrieb und Updates | IT | offen |
| Sicherung prüfen | einmal vor Pilotstart, dann monatlich | offen |
| Aufbewahrung der Meldungen | bis Ende des Pilots | offen |
| Löschung | nach dem Pilot die gesamte Datenbank samt Sicherungen | offen |
