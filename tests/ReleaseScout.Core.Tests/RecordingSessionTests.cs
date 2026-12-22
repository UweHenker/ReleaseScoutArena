using ReleaseScout.Core;

namespace ReleaseScout.Core.Tests;

public sealed class RecordingSessionTests : StoreTest
{
    private readonly FakeCapture working = new(() => CaptureResult.Success(TestData.Png));

    private RecordingSession Start() => RecordingSession.Start(Store, TestData.Profile, TestData.Window, null);

    [Fact]
    public void Drei_Schritte_bleiben_geordnet_gespeichert()
    {
        Guid id;
        using (var session = Start())
        {
            id = session.Document.Id;
            session.AddEntry(EntryKind.Step, " eins ");
            session.AddEntry(EntryKind.Step, "zwei");
            session.AddEntry(EntryKind.Finding, "drei");
            session.Stop();
        }

        var document = Assert.Single(Store.List()).Document!;
        Assert.Equal(id, document.Id);
        Assert.Equal(SessionStatus.Completed, document.Status);
        Assert.Empty(document.Interruptions);
        Assert.Equal(("demo", 1, "1.2.3"), (document.ProfileId, document.ProfileVersion, document.Build));
        Assert.Equal([(1, "eins"), (2, "zwei"), (3, "drei")], document.Entries.Select(e => (e.Number, e.Text)));
    }

    [Fact]
    public void Bilder_lassen_sich_auslassen_und_entfernen()
    {
        using var session = Start();
        var with = session.AddEntry(EntryKind.Step, "mit");
        session.AddEntry(EntryKind.Step, "ohne");

        Assert.Null(session.AttachImage(with.Id, TestData.Profile, working));
        Assert.Equal([true, false], session.Document.Entries.Select(e => e.Image is not null));
        Assert.Single(ImageFiles(session.Document.Id));

        session.Stop();
        session.RemoveImage(with.Id);
        Assert.All(session.Document.Entries, e => Assert.Null(e.Image));
        Assert.Empty(ImageFiles(session.Document.Id));
    }

    [Fact]
    public void Pause_Unterbrechung_und_Stopp_verhindern_Aufnahmen()
    {
        using var session = Start();
        var step = session.AddEntry(EntryKind.Step, "Schritt");

        session.Pause();
        Assert.NotNull(session.AttachImage(step.Id, TestData.Profile, working));
        Assert.Throws<InvalidOperationException>(() => session.AddEntry(EntryKind.Step, "x"));
        session.Resume();
        session.Interrupt("gesperrt");
        Assert.NotNull(session.AttachImage(step.Id, TestData.Profile, working));
        session.Resume();
        session.Stop();
        Assert.NotNull(session.AttachImage(step.Id, TestData.Profile, working));

        Assert.Equal(0, working.Calls);
        Assert.Empty(ImageFiles(session.Document.Id));
        Assert.Single(session.Document.Interruptions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bild_verfaellt_wenn_waehrend_der_Aufnahme_angehalten_wird(bool resumeImmediately)
    {
        using var session = Start();
        var step = session.AddEntry(EntryKind.Step, "Schritt");
        var capture = new FakeCapture(() =>
        {
            session.Interrupt("getrennt");
            if (resumeImmediately)
                session.Resume();
            return CaptureResult.Success(TestData.Png);
        });

        Assert.NotNull(session.AttachImage(step.Id, TestData.Profile, capture));
        Assert.Empty(ImageFiles(session.Document.Id));
    }

    [Fact]
    public void Unterbrechung_greift_auch_bei_Schreibfehler()
    {
        using var session = Start();
        var step = session.AddEntry(EntryKind.Step, "Schritt");
        // Ein Ordner an Stelle der temporären Datei erzwingt den Schreibfehler.
        Directory.CreateDirectory(Path.Combine(Store.Root, session.Document.Id.ToString("D"), "session.json.tmp"));

        Assert.ThrowsAny<Exception>(() => session.Interrupt("gesperrt"));
        Assert.NotNull(session.AttachImage(step.Id, TestData.Profile, working));
        Assert.Equal(0, working.Calls);
    }

    [Fact]
    public void Fehlgeschlagene_Aufnahme_laesst_den_Schritt_bestehen()
    {
        using var session = Start();
        var step = session.AddEntry(EntryKind.Step, "Schritt");

        var reason = session.AttachImage(step.Id, TestData.Profile, new FakeCapture(() => CaptureResult.Failed("minimiert")));

        Assert.Equal("minimiert", reason);
        Assert.Equal("Schritt", Assert.Single(session.Document.Entries).Text);
    }

    [Fact]
    public void Textsession_ohne_Fenster_funktioniert_mit_manuellem_Build()
    {
        Assert.Throws<InvalidOperationException>(() => RecordingSession.Start(Store, TestData.TextProfile, null, " "));
        using var session = RecordingSession.Start(Store, TestData.TextProfile, null, "26.1");
        var step = session.AddEntry(EntryKind.Step, "Schritt");

        Assert.NotNull(session.AttachImage(step.Id, TestData.TextProfile, working));
        Assert.Equal("26.1", session.Document.Build);
        session.Stop();
    }

    [Fact]
    public void Abgebrochene_Session_ist_nach_Neustart_erkennbar_und_fortsetzbar()
    {
        Guid id;
        using (var session = Start())
        {
            id = session.Document.Id;
            session.AddEntry(EntryKind.Step, "vor Abbruch");
            Assert.True(Assert.Single(Store.List()).InUse);
        }

        // Bild ohne Verweis, wie nach einem Absturz zwischen Bild- und Dokumentspeicherung.
        File.WriteAllBytes(Store.ImagePath(id, "rest.png"), TestData.Png);

        var stored = Assert.Single(Store.List());
        Assert.False(stored.InUse);
        Assert.Equal(SessionStatus.Recording, stored.Document!.Status);

        using (var session = RecordingSession.Open(Store, id))
        {
            Assert.Equal(SessionStatus.Interrupted, session.Document.Status);
            Assert.False(session.HasWindow);
            Assert.Empty(ImageFiles(id));

            session.Resume();
            session.BindWindow(TestData.Profile, TestData.Window with { ProcessId = 99 });
            var step = session.AddEntry(EntryKind.Step, "danach");
            Assert.Null(session.AttachImage(step.Id, TestData.Profile, working));
            session.Stop();
        }

        using var completed = RecordingSession.Open(Store, id);
        Assert.Equal(SessionStatus.Completed, completed.Document.Status);
        Assert.Single(completed.Document.Interruptions);
        Assert.Equal([1, 2], completed.Document.Entries.Select(e => e.Number));
    }

    [Fact]
    public void Andere_Anwendung_Profilversion_oder_Build_verlangt_neue_Session()
    {
        using var session = Start();

        Assert.Throws<InvalidOperationException>(() => session.BindWindow(TestData.Profile with { Id = "andere" }, TestData.Window));
        Assert.Throws<InvalidOperationException>(() => session.BindWindow(TestData.Profile with { Version = 2 }, TestData.Window));
        Assert.Throws<InvalidOperationException>(() => session.BindWindow(TestData.Profile, TestData.Window with { FileVersion = "2.0" }));
        Assert.Throws<InvalidOperationException>(() => session.BindWindow(TestData.Profile, TestData.Window with { Title = "Demo" }));
    }

    [Fact]
    public void Verwerfen_loescht_alles_aber_keine_geoeffnete_Session()
    {
        var session = Start();
        var id = session.Document.Id;
        Assert.ThrowsAny<IOException>(() => Store.Discard(id));
        session.Dispose();

        Store.Discard(id);

        Assert.Empty(Directory.GetDirectories(Store.Root));
    }

    [Fact]
    public void Unlesbare_Session_und_fehlende_Bilder_werden_gemeldet()
    {
        var session = Start();
        var step = session.AddEntry(EntryKind.Step, "Schritt");
        session.AttachImage(step.Id, TestData.Profile, working);
        File.Delete(ImageFiles(session.Document.Id).Single());
        session.Dispose();
        Assert.Equal(1, Assert.Single(Store.List()).MissingImages);

        File.WriteAllText(Path.Combine(Store.Root, session.Document.Id.ToString("D"), "session.json"), "{");
        Assert.Null(Assert.Single(Store.List()).Document);
        Store.Discard(session.Document.Id);
        Assert.Empty(Store.List());
    }
}
