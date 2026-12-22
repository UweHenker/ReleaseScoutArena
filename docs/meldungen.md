# Meldungen und KI-Entwurf

## Ablauf

1. Aufnahme stoppen, dann „Meldung vorbereiten“. Der Entwurf und seine Einreichungs-ID werden sofort lokal gespeichert.
2. Einträge und Bilder einzeln auswählen, Texte bearbeiten, Soll und Ist ergänzen. Bilder sind zunächst abgewählt.
3. Optional „KI-Entwurf“. Danach jede Angabe prüfen.
4. „An die QS senden“. Danach ist die Meldung gesperrt.

## Verhalten bei Fehlern

| Fall | Ergebnis |
|---|---|
| Keine Verbindung | Entwurf bleibt lokal, später erneut senden |
| Zeitüberschreitung nach der Speicherung | Wiederholung wird bestätigt, keine zweite Meldung |
| Gleiche ID mit anderem Inhalt | Konflikt, die gespeicherte Meldung bleibt unverändert |
| Unvollständiges oder ungültiges Paket | Ablehnung, nichts wird gespeichert |
| Profil oder Build nicht freigegeben | Ablehnung mit Grund |

Eine Meldung wird samt Bildern in einer Transaktion gespeichert. Die QS sieht sie vollständig oder gar nicht.

## KI-Entwurf

Der Rekorder schickt die ausgewählten Notizen an den Intranet-Dienst, nur dieser spricht mit dem Modell. **Bilder gehen nie an
das Modell.** Der Dienst prüft jede Antwort:

- Falsches Format, abgeschnittene Antwort oder Zeitüberschreitung: kein Entwurf, die Handeingabe bleibt.
- Verweise auf unbekannte Schritte entfallen. Aussagen ohne gültigen Beleg werden zu offenen Fragen.
- Eigene Eingaben überschreibt der Entwurf nicht.

Ein gültiger Verweis beweist nicht, dass die Aussage stimmt. Deshalb gibt immer der Support frei.

Einstellungen in `appsettings.Local.json` auf dem Server:

| Einstellung | Bedeutung |
|---|---|
| `Drafts:Adapter` | `None` (Standard), `Test` ohne Modell oder `OpenAiCompatible` |
| `Drafts:BaseUrl`, `Drafts:Model` | Dienst mit OpenAI-kompatibler Schnittstelle, auch intern betrieben |
| `Drafts:ApiKey` | besser als Umgebungsvariable `Drafts__ApiKey` des Dienstkontos |
| `Drafts:TimeoutSeconds` | 1 bis 90 |
| `Drafts:IncludeApplication`, `IncludeEnvironment`, `IncludeBuild` | Metadaten, die an das Modell gehen dürfen |

Vor `OpenAiCompatible` muss geklärt sein, ob Notizen das Haus verlassen dürfen. Freitext kann trotz synthetischer Testdaten
Vertrauliches enthalten.
