using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Tests;

public sealed class AdminTests : IDisposable
{
    private const string Participants = "/admin/teilnehmer";
    private const string Points = "/admin/punkte";

    private readonly ScoutServer server = new(services => services.Replace(ServiceDescriptor.Singleton<IAccountDirectory, TestAccounts>()));
    private readonly WebSession alice;
    private readonly WebSession bob;
    private readonly WebSession qa;

    public AdminTests() => (alice, bob, qa) = (new(server, ScoutServer.Alice), new(server, ScoutServer.Bob), new(server, ScoutServer.Qa));

    public void Dispose() => server.Dispose();

    [Fact]
    public async Task Konto_aufnehmen_umbenennen_und_deaktivieren()
    {
        var newcomer = new WebSession(server, ScoutServer.Stranger);
        Assert.Equal(HttpStatusCode.Forbidden, await newcomer.Status("/"));
        Assert.Contains("ist aufgenommen", await qa.Send(Participants, "Add",
            ("account", ScoutServer.Stranger), ("displayName", "Frida"), ("role", "Support")));
        await newcomer.Submit();
        Assert.Contains("kennt das Konto", await qa.Send(Participants, "Add",
            ("account", @"FIRMA\unbekannt"), ("displayName", "X"), ("role", "Support")));

        var id = Id("Frida");
        await qa.Send(Participants, "Save", ("id", id), ("displayName", "Frida B."), ("role", "Support"));

        Assert.Equal(HttpStatusCode.Forbidden, await newcomer.Status("/"));
        await Assert.ThrowsAsync<HttpRequestException>(() => newcomer.Submit());
        Assert.Contains("Frida B.", await qa.Get("/"));
    }

    [Fact]
    public void Kontopruefung_nimmt_nur_vorhandene_Windows_Konten()
    {
        var accounts = new AccountDirectory();
        Assert.Throws<RuleViolationException>(() => accounts.Resolve("ohne-domaene"));
        if (!OperatingSystem.IsWindows())
            return;
        var current = $@"{Environment.UserDomainName}\{Environment.UserName}";
        Assert.Equal(current, accounts.Resolve(current.ToLowerInvariant()), ignoreCase: true);
        Assert.Throws<RuleViolationException>(() => accounts.Resolve($@"{Environment.UserDomainName}\gibt-es-nicht"));
    }

    [Fact]
    public async Task Admin_kann_sich_nicht_selbst_aussperren()
    {
        Assert.Contains("eigene Admin-Rolle", await qa.Send(Participants, "Save", ("id", Id("Quinn")), ("displayName", "Quinn"), ("role", "Support"), ("isActive", "true")));
        Assert.Contains("ungültig", await qa.Send(Participants, "Save", ("id", Id("Bob")), ("displayName", "Bob"), ("role", "Chef")));
        Assert.Equal(HttpStatusCode.OK, await qa.Status(Participants));
    }

    [Fact]
    public async Task Release_und_Mission_verwalten()
    {
        await qa.Send("/admin/releases", "Add", ("product", "SCOUT-TESTAPP"), ("name", "26.2"), ("build", "0.2.0.0"));
        await alice.Submit(ScoutServer.Package() with { Release = "26.2", Build = "0.2.0.0" });
        Assert.Contains("bereits angelegt", await qa.Send("/admin/releases", "Add", ("product", "SCOUT-TESTAPP"), ("name", "26.2"), ("build", "0.2.0.0")));

        string release;
        using (var db = server.Db())
            release = db.Releases.Single(r => r.Build == "0.2.0.0").Id.ToString();
        await qa.Send("/admin/missionen", "Save", ("title", "Termine <verschieben>"), ("task", "Dauer prüfen"), ("releaseId", release), ("isOpen", "true"));
        Assert.Contains("Termine <verschieben>", await alice.Get("/missionen"));

        await qa.Send("/admin/releases", "Toggle", ("id", release), ("open", "false"));
        Assert.DoesNotContain("Termine", await alice.Get("/missionen"));
        await Assert.ThrowsAsync<HttpRequestException>(() => alice.Submit(ScoutServer.Package() with { Release = "26.2", Build = "0.2.0.0" }));
    }

    [Fact]
    public async Task Neuer_Regelwert_gilt_ab_der_naechsten_Bestaetigung()
    {
        await qa.Send($"/reports/{await alice.Submit()}", "Confirm");
        Assert.Contains("Grund", await qa.Send(Points, "Rule", ("amount", "25")));
        Assert.Contains("ab der nächsten Bestätigung", await qa.Send(Points, "Rule", ("amount", "25"), ("reason", "Endspurt")));
        await qa.Send($"/reports/{await bob.Submit()}", "Confirm");

        using var db = server.Db();
        Assert.Equal([10, 25], db.Points.OrderBy(p => p.Id).Select(p => p.Points));
    }

    [Fact]
    public async Task Korrektur_eines_alten_Quartals_wird_einmal_gebucht_und_belegt()
    {
        var past = Points + "?product=SCOUT-TESTAPP&quarter=20253";
        await qa.Send(past, "Correct", ("participantId", Id("Alice")), ("amount", "7"), ("reason", "Nachtrag"));
        var form = await qa.Form(past, "Correct");
        (form["participantId"], form["amount"], form["reason"]) = (Id("Alice"), "-3", "Zu viel gebucht");
        await qa.Post(past, "Correct", form);
        var page = await qa.Post(past, "Correct", form);

        var row = Regex.Match(page, "<tr>(?:(?!<tr>).)*Zu viel gebucht.*?</tr>", RegexOptions.Singleline).Value;
        Assert.Equal(["−3", "7", "4"], Regex.Matches(row, "class=\"number\">([^<]*)<").Select(m => m.Groups[1].Value));
        Assert.Contains("Quinn", row);
        form["amount"] = "-4";
        Assert.Contains("mit anderen Angaben", await qa.Post(past, "Correct", form));
        using var db = server.Db();
        Assert.Equal(2, db.Points.Count());
        Assert.All(db.Points, p => Assert.Equal(new Quarter(2025, 3), p.Quarter));
    }

    [Fact]
    public async Task Support_und_QS_haben_keinen_Zugriff_auf_die_Verwaltung()
    {
        server.Admin("participant", "set", ScoutServer.Stranger, "qa", "Nur QS");
        var id = await alice.Submit();
        await qa.Send($"/reports/{id}", "Question", ("text", "Frage"));
        var form = await alice.Form($"/reports/{id}", "Answer");
        foreach (var page in new[] { Participants, Points, "/admin/releases", "/admin/missionen" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await alice.Status(page));
            Assert.Equal(HttpStatusCode.Forbidden, await new WebSession(server, ScoutServer.Stranger).Status(page));
            foreach (var handler in new[] { "Add", "Save", "Toggle", "Rule", "Correct" })
                Assert.Equal(HttpStatusCode.Forbidden, (await alice.PostRaw(page, handler, form)).StatusCode);
        }

        Assert.DoesNotContain("/admin/", await alice.Get("/"));
    }

    [Fact]
    public async Task Rangliste_trennt_Anwendungen_und_Quartale_und_zeigt_Gleichstaende()
    {
        // Zweite Anwendung mit denselben Teilnehmern.
        var profile = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "profiles", "scout-testapp.profile.json"));
        var other = server.PathFor("andere.profile.json");
        File.WriteAllText(other, profile.Replace("scout-testapp", "andere-app", StringComparison.Ordinal)
            .Replace("SCOUT-TESTAPP", "ANDERE", StringComparison.Ordinal).Replace("Scout Test-App", "Andere App", StringComparison.Ordinal));
        server.Admin("profile", "approve", other);
        server.Admin("release", "open", "ANDERE", "1", "0.1.0.0");

        await qa.Send($"/reports/{await alice.Submit()}", "Confirm");
        await qa.Send($"/reports/{await bob.Submit()}", "Confirm");
        await alice.Submit();
        await qa.Send($"/reports/{await alice.Submit(ScoutServer.Package() with { ProfileId = "andere-app", ProductId = "ANDERE", Release = "1" })}", "Confirm");
        await qa.Send(Points + "?product=SCOUT-TESTAPP&quarter=20253", "Correct", ("participantId", Id("Bob")), ("amount", "5"), ("reason", "Alt"));

        // Zwei Geräte, zwei Konten, derselbe Stand.
        foreach (var device in new[] { alice, bob })
        {
            var page = await device.Get("/rangliste?product=SCOUT-TESTAPP");
            Assert.Equal([("1", "Alice", "10"), ("1", "Bob", "10")], Rows(page));
            Assert.Contains("Offene Meldungen: <strong>1</strong>", page);
            Assert.Contains("Bestätigte Meldungen: <strong>2</strong>", page);
            Assert.Contains("http-equiv=\"refresh\"", page);
            Assert.DoesNotContain("Dauer", page);
            Assert.DoesNotContain("<img", page);
        }

        var list = await qa.Get("/?product=SCOUT-TESTAPP");
        Assert.Contains("Offen: <strong>1</strong>", list);
        Assert.Contains("Bestätigt: <strong>2</strong>", list);
        Assert.Equal([("1", "Alice", "10"), ("2", "Bob", "0")], Rows(await bob.Get("/rangliste?product=ANDERE")));
        Assert.Equal([("1", "Bob", "5"), ("2", "Alice", "0")], Rows(await bob.Get("/rangliste?product=SCOUT-TESTAPP&quarter=20253")));

        await qa.Send(Points + "?product=SCOUT-TESTAPP", "Correct", ("participantId", Id("Bob")), ("amount", "1"), ("reason", "Bonus"));
        Assert.Equal([("1", "Bob", "11"), ("2", "Alice", "10")], Rows(await alice.Get("/rangliste?product=SCOUT-TESTAPP")));
    }

    private static IEnumerable<(string, string, string)> Rows(string page) =>
        Regex.Matches(page, "<tr><td>(.*?)</td><td>(.*?)</td><td class=\"number\">(.*?)</td></tr>")
            .Select(m => (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value));

    private string Id(string name)
    {
        using var db = server.Db();
        return db.Participants.Single(p => p.DisplayName == name).Id.ToString();
    }

    private sealed class TestAccounts : IAccountDirectory
    {
        public string Resolve(string account) => account == ScoutServer.Stranger
            ? account
            : throw new RuleViolationException($"Windows kennt das Konto {account} nicht.");
    }
}
