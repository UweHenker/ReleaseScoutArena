# Profilformat (Version 1)

Ein Profil beschreibt eine Anwendung für den Rekorder. Es liegt als `<name>.profile.json` im Ordner `profiles` neben dem
Programm und wird beim Start geladen. Eine weitere Anwendung braucht nur eine weitere Datei. Der installierte Ordner
ist nur mit Administratorrechten änderbar, damit die Freigabe bei der IT bleibt.

| Feld | Bedeutung |
|---|---|
| `schemaVersion` | Version dieses Formats, derzeit `1` |
| `id` | Feste Kennung aus Kleinbuchstaben, Ziffern und Bindestrichen |
| `version` | Bei jeder Änderung erhöhen. Steht zusammen mit `id` in jeder Sitzung |
| `productId`, `displayName` | Produktkennung und Anzeigename |
| `environment` | Bezeichnung der freigegebenen Testumgebung |
| `buildSource` | `fileVersion` liest den Build aus der EXE, `manual` verlangt eine Eingabe |
| `capture.enabled` | Gibt die Fensteraufnahme frei |
| `capture.note` | Hinweis für den Support |
| `capture.processNames` | Erlaubte Prozesse ohne `.exe` |
| `capture.windowTitlePattern` | Regulärer Ausdruck für das erlaubte Hauptfenster |
| `capture.testContextPattern` | Regulärer Ausdruck, der die Testumgebung im Titel nachweist |
| `capture.allowOwnedDialogs` | Nimmt statt des Hauptfensters dessen offenen Dialog auf |

Unbekannte Felder und ungültige Werte werden abgelehnt. Ein fehlerhaftes Profil erscheint als Meldung und blockiert die
übrigen nicht.

## Prüfung vor jedem Bild

Der Rekorder prüft unmittelbar vor und nach jeder Aufnahme: Ist es dasselbe Fenster desselben Prozesses (Handle,
Prozess-ID und Startzeit)? Ist der Prozess erlaubt? Passt der Titel? Ist die Testumgebung nachgewiesen? Fehlt eines davon,
bleibt der Eintrag als Text ohne Bild erhalten.

**Grenze:** Der Nachweis ist so zuverlässig wie der Fenstertitel. Zeigt eine Anwendung im Titel nicht, dass sie eine
Testinstanz ist, darf `capture.enabled` nicht auf `true` gesetzt werden.

## Noch offen aus RS-12 (#13)

Das Format ist nur so weit umgesetzt, wie es der Rekorder für RS-02 braucht. Es fehlen die geprüften Werte für
MEDICAL OFFICE und die Übernahme von Profil-ID und Version in das Meldepaket.
