using System.Net;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Tests;

public sealed class TriageTests : IDisposable
{
    private readonly ScoutServer server = new();
    private readonly WebSession alice;
    private readonly WebSession bob;
    private readonly WebSession qa;

    public TriageTests() => (alice, bob, qa) = (new(server, ScoutServer.Alice), new(server, ScoutServer.Bob), new(server, ScoutServer.Qa));

    public void Dispose() => server.Dispose();

    [Fact]
    public async Task Nur_die_Bestaetigung_bringt_Punkte()
    {
        var main = await alice.Submit();
        var duplicate = await bob.Submit();
        var rejected = await bob.Submit();
        var asked = await bob.Submit();

        Assert.Contains("Punkte sind gebucht", await qa.Send(Url(main), "Confirm"));
        Assert.Contains("Hauptfund", await qa.Send(Url(duplicate), "Duplicate", ("mainId", main.ToString())));
        await qa.Send(Url(rejected), "Reject", ("text", "Nicht nachstellbar"));
        await qa.Send(Url(asked), "Question", ("text", "Welcher Tag?"));

        using var db = server.Db();
        var point = Assert.Single(db.Points.Include(p => p.Participant));
        Assert.Equal(("Alice", 10, main), (point.Participant!.DisplayName, point.Points, point.ReportId));
        Assert.Equal(
            [ReportStatus.Confirmed, ReportStatus.Duplicate, ReportStatus.Rejected, ReportStatus.Question],
            new[] { main, duplicate, rejected, asked }.Select(id => db.Reports.Single(r => r.Id == id).Status));
        // Der Melder des Duplikats sieht den fremden Hauptfund nicht.
        var page = await bob.Get(Url(duplicate));
        Assert.Contains("bereits gemeldet", page);
        Assert.DoesNotContain(main.ToString(), page);
    }

    [Fact]
    public async Task Gleichzeitiges_und_wiederholtes_Bestaetigen_bucht_einmal()
    {
        var id = await alice.Submit();
        var forms = new List<Dictionary<string, string>>();
        for (var i = 0; i < 4; i++)
            forms.Add(await qa.Form(Url(id), "Confirm"));

        // Vier geöffnete Seiten, jede zweimal gesendet.
        var responses = await Task.WhenAll(forms.Concat(forms).Select(form => qa.PostRaw(Url(id), "Confirm", form)));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Redirect, r.StatusCode));
        var winner = Single().OperationId.ToString();
        Assert.Contains("Punkte sind gebucht", await qa.Post(Url(id), "Confirm", forms.Single(f => f["operationId"] == winner)));
        Assert.Contains("inzwischen geändert", await qa.Post(Url(id), "Confirm", forms.First(f => f["operationId"] != winner)));
        Single();

        PointEntry Single()
        {
            using var db = server.Db();
            Assert.Single(db.Events);
            return Assert.Single(db.Points);
        }
    }

    [Fact]
    public async Task Veralteter_Stand_kann_keine_andere_Entscheidung_ueberschreiben()
    {
        var id = await alice.Submit();
        var reject = await qa.Form(Url(id), "Reject");
        await qa.Send(Url(id), "Confirm");

        Assert.Contains("inzwischen geändert", await qa.Post(Url(id), "Reject", new(reject) { ["text"] = "Zu spät" }));

        using var db = server.Db();
        Assert.Equal(ReportStatus.Confirmed, db.Reports.Single().Status);
    }

    [Fact]
    public async Task Schreibfehler_hinterlaesst_weder_Entscheidung_noch_Punkte()
    {
        var id = await alice.Submit();
        using (var db = server.Db())
            db.Database.ExecuteSqlRaw("CREATE TRIGGER Stoerung BEFORE INSERT ON Points BEGIN SELECT RAISE(ABORT, 'Störung'); END");
        var form = await qa.Form(Url(id), "Confirm");

        Assert.Equal(HttpStatusCode.InternalServerError, (await qa.PostRaw(Url(id), "Confirm", form)).StatusCode);
        using (var db = server.Db())
        {
            Assert.Equal(ReportStatus.Open, db.Reports.Single().Status);
            Assert.Empty(db.Events);
            Assert.Empty(db.Points);
            db.Database.ExecuteSqlRaw("DROP TRIGGER Stoerung");
        }

        await qa.Post(Url(id), "Confirm", form);
        using (var db = server.Db())
            Assert.Single(db.Points);
    }

    [Fact]
    public async Task Rueckfrage_wird_vom_Melder_beantwortet()
    {
        var id = await alice.Submit();
        await qa.Send(Url(id), "Question", ("text", "Welcher Tag war es?"));
        Assert.Contains("Welcher Tag war es?", await alice.Get(Url(id)));

        Assert.Contains("Antwort ist bei der QS", await alice.Send(Url(id), "Answer", ("text", "Der 8. Januar")));

        Assert.Contains("Der 8. Januar", await qa.Get(Url(id)));
        using var db = server.Db();
        Assert.Equal(ReportStatus.Open, db.Reports.Single().Status);
    }

    [Fact]
    public async Task Widerruf_bucht_einmal_gegen_und_erlaubt_eine_neue_Entscheidung()
    {
        var id = await alice.Submit();
        await qa.Send(Url(id), "Confirm");
        var revoke = await qa.Form(Url(id), "Revoke");
        Assert.Contains("begründen", await qa.Post(Url(id), "Revoke", revoke));
        revoke["text"] = "War ein Bedienfehler";
        await qa.Post(Url(id), "Revoke", revoke);
        await qa.Post(Url(id), "Revoke", revoke);

        var page = await alice.Get(Url(id));
        Assert.Contains("−10", page);
        Assert.Contains("War ein Bedienfehler", page);
        using (var db = server.Db())
            Assert.Equal([10, -10], db.Points.OrderBy(p => p.Id).Select(p => p.Points));

        await qa.Send(Url(id), "Confirm");
        using (var db = server.Db())
            Assert.Equal(10, db.Points.Sum(p => p.Points));
    }

    [Fact]
    public async Task Hauptfund_mit_Duplikaten_bleibt_Hauptfund()
    {
        var main = await alice.Submit();
        var duplicate = await bob.Submit();
        await qa.Send(Url(duplicate), "Duplicate", ("mainId", main.ToString()));

        Assert.Contains("verweisen auf diesen Hauptfund", await qa.Send(Url(main), "Reject", ("text", "Doch nicht")));
        var other = await bob.Submit();
        Assert.Contains("gültigen Hauptfund", await qa.Send(Url(other), "Duplicate", ("mainId", duplicate.ToString())));
        Assert.Contains("gültigen Hauptfund", await qa.Send(Url(other), "Duplicate", ("mainId", other.ToString())));
    }

    [Fact]
    public async Task Support_kann_nicht_entscheiden()
    {
        var id = await alice.Submit();
        await qa.Send(Url(id), "Question", ("text", "Frage"));
        // Gültiger Formularschutz des eigenen Kontos, nur die Berechtigung fehlt.
        var form = await alice.Form(Url(id), "Answer");
        form["text"] = "x";
        foreach (var handler in new[] { "Confirm", "Reject", "Duplicate", "Question", "Revoke" })
            Assert.Equal(HttpStatusCode.Forbidden, (await alice.PostRaw(Url(id), handler, form)).StatusCode);
        var foreign = await bob.Submit();
        Assert.Equal(HttpStatusCode.NotFound, (await alice.PostRaw(Url(foreign), "Answer", form)).StatusCode);
        // Ohne Formularschutz scheitert auch die QS.
        Assert.Equal(HttpStatusCode.BadRequest, (await qa.PostRaw(Url(id), "Confirm", [])).StatusCode);

        using var db = server.Db();
        Assert.Empty(db.Points);
    }

    private static string Url(Guid id) => $"/reports/{id}";
}
