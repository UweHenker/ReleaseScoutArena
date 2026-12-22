namespace ReleaseScout.Core;

/// <summary>Ergebnis eines Aufnahmeversuchs: entweder PNG-Daten oder ein verständlicher Grund.</summary>
public sealed record CaptureResult(byte[]? Png, string? Failure)
{
    public static CaptureResult Success(byte[] png) => new(png, null);

    public static CaptureResult Failed(string reason) => new(null, reason);
}

public interface IWindowCapture
{
    /// <summary>
    /// Nimmt das gebundene Fenster auf. Die Implementierung prüft Profil und Bindung unmittelbar
    /// vor und nach der Aufnahme.
    /// </summary>
    CaptureResult Capture(ApplicationProfile profile, WindowBinding binding);
}

/// <summary>
/// Geöffnete Session. Jede Änderung ist gespeichert, bevor die Methode zurückkehrt. Threadsicher,
/// weil Windows Sperr- und Trennereignisse auf einem eigenen Thread melden kann.
/// </summary>
public sealed class RecordingSession : IDisposable
{
    private readonly SessionStore store;
    private readonly TimeProvider time;
    private readonly FileStream sessionLock;
    private readonly Lock gate = new();
    private SessionDocument document;
    private WindowBinding? binding;
    private int epoch;

    private RecordingSession(SessionStore store, TimeProvider time, FileStream sessionLock, SessionDocument document)
    {
        this.store = store;
        this.time = time;
        this.sessionLock = sessionLock;
        this.document = document;
    }

    public SessionDocument Document
    {
        get { lock (gate) return document; }
    }

    public bool HasWindow
    {
        get { lock (gate) return binding is not null; }
    }

    /// <param name="window">Testfenster oder null für eine reine Textsession.</param>
    /// <param name="manualBuild">Wird nur genutzt, wenn der Build nicht aus dem Fenster gelesen werden kann.</param>
    public static RecordingSession Start(SessionStore store, ApplicationProfile profile, WindowSnapshot? window,
        string? manualBuild, TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        if (window is not null && WindowGuard.Reject(profile, window) is { } reason)
            throw new InvalidOperationException(reason);

        var build = BuildOf(profile, window) ?? manualBuild?.Trim();
        if (string.IsNullOrEmpty(build))
            throw new InvalidOperationException("Bitte den Build der getesteten Anwendung angeben.");

        var document = new SessionDocument
        {
            SchemaVersion = SessionDocument.CurrentSchemaVersion,
            Id = Guid.NewGuid(),
            Status = SessionStatus.Recording,
            ProfileId = profile.Id,
            ProfileVersion = profile.Version,
            ProductId = profile.ProductId,
            ApplicationName = profile.DisplayName,
            Environment = profile.Environment,
            Build = build,
            StartedAt = time.GetUtcNow(),
        };
        var sessionLock = store.Lock(document.Id);
        try
        {
            store.Save(document);
        }
        catch
        {
            sessionLock.Dispose();
            throw;
        }

        return new(store, time, sessionLock, document) { binding = window is null ? null : WindowBinding.For(window) };
    }

    /// <summary>
    /// Öffnet eine gespeicherte Session. War sie beim letzten Programmende noch offen, wird sie als
    /// unterbrochen gekennzeichnet. Das Testfenster muss danach neu gewählt werden.
    /// </summary>
    public static RecordingSession Open(SessionStore store, Guid id, TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        var sessionLock = store.Lock(id);
        try
        {
            var document = store.Load(id);
            store.DeleteUnreferencedImages(document);
            var session = new RecordingSession(store, time, sessionLock, document);
            session.Interrupt("Der Rekorder wurde beendet, bevor die Aufnahme gestoppt war.");
            return session;
        }
        catch
        {
            sessionLock.Dispose();
            throw;
        }
    }

    /// <summary>Bindet nach einem Neustart ein Fenster derselben Anwendung und desselben Builds.</summary>
    public void BindWindow(ApplicationProfile profile, WindowSnapshot window)
    {
        lock (gate)
        {
            RequireSameProfile(profile);
            if (WindowGuard.Reject(profile, window) is { } reason)
                throw new InvalidOperationException(reason);
            if (BuildOf(profile, window) is { } build && build != document.Build)
                throw new InvalidOperationException(
                    $"Das Fenster gehört zu Build {build}, die Session zu Build {document.Build}. Bitte eine neue Session starten.");
            binding = WindowBinding.For(window);
            epoch++;
        }
    }

    public void Pause()
    {
        lock (gate)
        {
            Require(SessionStatus.Recording);
            Commit(document with { Status = SessionStatus.Paused });
        }
    }

    public void Resume()
    {
        lock (gate)
        {
            Require(SessionStatus.Paused, SessionStatus.Interrupted);
            Commit(document with { Status = SessionStatus.Recording });
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            Require(SessionStatus.Recording, SessionStatus.Paused, SessionStatus.Interrupted);
            Commit(document with { Status = SessionStatus.Completed, EndedAt = time.GetUtcNow() });
        }
    }

    /// <summary>Hält eine offene Session an, etwa bei Bildschirmsperre oder getrennter RDP-Sitzung.</summary>
    public void Interrupt(string reason)
    {
        lock (gate)
        {
            if (document.Status is not (SessionStatus.Recording or SessionStatus.Paused))
                return;
            // Erst anhalten, dann speichern: Auch bei Schreibfehlern darf kein weiteres Bild entstehen.
            epoch++;
            document = document with
            {
                Status = SessionStatus.Interrupted,
                Interruptions = [.. document.Interruptions, new(time.GetUtcNow(), reason)],
            };
            store.Save(document);
        }
    }

    public SessionEntry AddEntry(EntryKind kind, string text)
    {
        lock (gate)
        {
            Require(SessionStatus.Recording);
            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidOperationException("Bitte eine Beschreibung eingeben.");
            var entry = new SessionEntry
            {
                Id = Guid.NewGuid(),
                Number = document.Entries.Count + 1,
                Kind = kind,
                Text = text.Trim(),
                At = time.GetUtcNow(),
            };
            Commit(document with { Entries = [.. document.Entries, entry] });
            return entry;
        }
    }

    /// <summary>
    /// Ergänzt einen Schritt um ein Bild. Liefert den Grund, falls kein Bild gespeichert wurde. Der Schritt
    /// selbst bleibt in jedem Fall erhalten.
    /// </summary>
    public string? AttachImage(Guid entryId, ApplicationProfile profile, IWindowCapture capture)
    {
        WindowBinding target;
        int startedIn;
        lock (gate)
        {
            RequireSameProfile(profile);
            if (document.Status != SessionStatus.Recording)
                return "Die Aufnahme läuft nicht.";
            if (binding is null)
                return "Es ist kein Testfenster gewählt.";
            target = binding;
            startedIn = epoch;
        }

        // Ohne Sperre, damit Pause und Unterbrechung nicht auf ein träges Fenster warten.
        var result = capture.Capture(profile, target);
        if (result.Png is null)
            return result.Failure ?? "Das Fenster konnte nicht aufgenommen werden.";

        lock (gate)
        {
            if (epoch != startedIn)
                return "Die Aufnahme wurde währenddessen angehalten. Das Bild wurde verworfen.";
            if (document.Entries.All(e => e.Id != entryId))
                throw new ArgumentException("Unbekannter Schritt.", nameof(entryId));

            var image = $"{Guid.NewGuid():N}.png";
            store.SaveImage(document.Id, image, result.Png);
            SetImage(entryId, image);
            return null;
        }
    }

    public void RemoveImage(Guid entryId)
    {
        lock (gate)
        {
            if (document.Entries.FirstOrDefault(e => e.Id == entryId)?.Image is { } image)
            {
                SetImage(entryId, null);
                store.DeleteImage(document.Id, image);
            }
        }
    }

    /// <summary>Lädt den Meldungsentwurf oder legt ihn samt Einreichungs-ID an.</summary>
    public ReportDocument OpenReport()
    {
        lock (gate)
        {
            Require(SessionStatus.Completed);
            if (store.LoadReport(document.Id) is { } existing)
                return existing;
            var report = ReportDocument.For(document);
            store.Save(document.Id, report);
            return report;
        }
    }

    public void SaveReport(ReportDocument report)
    {
        lock (gate)
        {
            var stored = store.LoadReport(document.Id);
            if (stored?.SubmittedAt is not null)
                throw new InvalidOperationException("Die Meldung ist bereits eingereicht.");
            if (stored?.SubmissionId != report.SubmissionId)
                throw new InvalidOperationException("Der Entwurf gehört nicht zu dieser Session.");
            store.Save(document.Id, report);
        }
    }

    /// <summary>
    /// Speichert den Entwurf und reicht ihn ein. Der gespeicherte Stand entspricht immer dem gesendeten, damit
    /// eine Wiederholung nach Zeitüberschreitung oder Neustart denselben Inhalt trägt.
    /// </summary>
    public async Task<(ReportDocument Report, SubmissionResult Result)> SubmitAsync(ReportDocument report, ScoutClient client)
    {
        SaveReport(report);
        if (report.Release is null)
        {
            report = report with { Release = await client.FindReleaseAsync(Document.ProductId, Document.Build) };
            SaveReport(report);
        }

        var package = report.ToPackage(Document, image => store.ReadImage(Document.Id, image));
        if (package.Validate() is { Count: > 0 } errors)
            return (report, new(SubmissionOutcome.Rejected, string.Join(System.Environment.NewLine, errors)));

        var result = await client.SubmitAsync(package);
        if (result.Outcome == SubmissionOutcome.Accepted)
        {
            report = report with { SubmittedAt = result.Receipt!.ReceivedAt };
            SaveReport(report);
        }
        else if (result.Outcome == SubmissionOutcome.Rejected)
        {
            // Nichts gespeichert: Das Release darf beim nächsten Versuch neu ermittelt werden.
            report = report with { Release = null };
            SaveReport(report);
        }

        return (report, result);
    }

    public void Dispose() => sessionLock.Dispose();

    private static string? BuildOf(ApplicationProfile profile, WindowSnapshot? window) =>
        profile.BuildSource == BuildSource.FileVersion && !string.IsNullOrWhiteSpace(window?.FileVersion)
            ? window.FileVersion.Trim()
            : null;

    private void SetImage(Guid entryId, string? image) => Commit(document with
    {
        Entries = [.. document.Entries.Select(e => e.Id == entryId ? e with { Image = image } : e)],
    });

    private void Commit(SessionDocument next)
    {
        store.Save(next);
        if (next.Status != document.Status)
            epoch++;
        document = next;
    }

    private void Require(params ReadOnlySpan<SessionStatus> allowed)
    {
        if (!allowed.Contains(document.Status))
            throw new InvalidOperationException("Diese Aktion ist im aktuellen Zustand der Session nicht möglich.");
    }

    private void RequireSameProfile(ApplicationProfile profile)
    {
        if (profile.Id != document.ProfileId || profile.Version != document.ProfileVersion)
            throw new InvalidOperationException(
                "Das Profil passt nicht zur Session. Für eine andere Anwendung oder Profilversion bitte eine neue Session starten.");
    }
}
