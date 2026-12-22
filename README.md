# Release Scout Arena

Der Support testet neue Releases und meldet Funde so, dass die QS sie allein aus der Meldung nachstellen kann.
Bestätigte Funde bringen Punkte in einer Quartalsrangliste. Der Rekorder ist anwendungsneutral: Welche Anwendung
er begleitet, steht in einem Profil.

## Stand

| Baustein | Projekt | Stand |
|---|---|---|
| Rekorder (WPF) | `src/ReleaseScout.Recorder` | nutzbar, speichert lokal |
| Test-App mit absichtlichem Fehler (WPF) | `src/ReleaseScout.TestApp` | nutzbar |
| Probeaufbau (Konsole) | `src/ReleaseScout.Probe` | nutzbar |
| Intranet-Dienst (ASP.NET Core) | `src/ReleaseScout.Intranet` | nur Gerüst mit Startseite und `/health` |

`ReleaseScout.Core` enthält Sitzungen, Profile und Speicherung ohne Windows-Bezug, `ReleaseScout.Windows` die
Fensteraufnahme und UI-Automation.

## Bauen und starten

Voraussetzung: Windows 10 oder 11 (x64) und das [.NET-10-SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet build ReleaseScoutArena.slnx
```

```powershell
dotnet test ReleaseScoutArena.slnx
```

Die Tests in `ReleaseScout.Windows.Tests` öffnen echte Fenster. Währenddessen Maus und Tastatur ruhen lassen und
andere Instanzen von Rekorder und Test-App schließen.

```powershell
dotnet run --project src/ReleaseScout.TestApp
```

```powershell
dotnet run --project src/ReleaseScout.Recorder
```

```powershell
dotnet run --project src/ReleaseScout.Intranet
```

Unter Linux und macOS lässt sich die Solution bauen. Ausführbar sind dort nur `ReleaseScout.Core.Tests`,
`ReleaseScout.Intranet.Tests` und der Intranet-Dienst.

## Installer (MSI)

```powershell
./build/build-msi.ps1
```

Das MSI liegt danach unter `artifacts/msi`. Es installiert Rekorder, Test-App und Probe samt .NET-Laufzeit für alle
Benutzer und benötigt Administratorrechte. Jeder CI-Lauf stellt es als Artefakt `msi` bereit, nachdem es installiert,
getestet und wieder deinstalliert wurde.

Stille Installation:

```powershell
msiexec /i ReleaseScoutArena-0.1.0-x64.msi /qn
```

Das MSI ist nicht signiert, Windows zeigt daher „Unbekannter Herausgeber“. Für ein Update die `Version` in
`Directory.Build.props` erhöhen. Aufnahmen bleiben bei Update und Deinstallation erhalten.

## Was der Rekorder speichert

- Aufnahmen liegen unter `%LOCALAPPDATA%\ReleaseScoutArena\sessions`, je Sitzung ein Ordner. Es wird nichts versendet.
  Für Tests lässt sich der Ort mit der Umgebungsvariable `RELEASESCOUT_DATA` ändern.
- Ein Bild entsteht nur beim Festhalten eines Eintrags und nur vom gewählten Testfenster oder dessen offenem Dialog.
  Der Bildschirm wird nie kopiert, verdeckende fremde Fenster erscheinen deshalb nicht.
- Fenstertitel werden nicht gespeichert. **Bilder zeigen aber alles, was im Testfenster steht. Nur mit synthetischen
  Daten arbeiten.**
- Pause, Sperrbildschirm, getrennte Sitzung und Ruhezustand halten die Aufnahme an. Nach einer Unterbrechung geht es erst
  weiter, wenn der Support „Fortsetzen“ wählt. Unterbrechungen bleiben an der Sitzung sichtbar.

## Weitere Dokumente

- [Probeaufbau und Ergebnisse](docs/probeaufbau.md)
- [Profilformat](docs/profilformat.md)
- [Missionen](docs/missionen.md)

## Regeln für das Repository

Keine Zugangsdaten, Logdateien, Mitschnitte oder echten Patientendaten einchecken. `.gitignore` schließt die üblichen
Ablagen aus, ersetzt aber nicht den Blick auf den Commit. Lokale Einstellungen des Dienstes gehören in
`appsettings.Local.json`.
