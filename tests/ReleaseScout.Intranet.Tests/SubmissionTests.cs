using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ReleaseScout.Core;

namespace ReleaseScout.Intranet.Tests;

/// <summary>Reicht über den echten Client des Rekorders und eine gespeicherte Session ein.</summary>
public sealed class SubmissionTests : IDisposable
{
    private readonly ScoutServer server = new();
    private readonly SessionStore store;
    private readonly RecordingSession session;

    public SubmissionTests()
    {
        store = new(server.PathFor("sessions"));
        var profile = ProfileCatalog.Load(Path.Combine(AppContext.BaseDirectory, "profiles")).Profiles.Single(p => p.Id == "scout-testapp");
        var window = new WindowSnapshot(1, 1, DateTime.UtcNow, "ReleaseScout.TestApp", "Scout Test-App 0.1.0.0 [TESTSYSTEM]", "0.1.0.0");
        session = RecordingSession.Start(store, profile, window, null);
        foreach (var text in new[] { "Termin öffnen", "GEHEIM Zwischenschritt", "Dauer ist falsch" })
        {
            var entry = session.AddEntry(EntryKind.Step, text);
            Assert.Null(session.AttachImage(entry.Id, profile, new FixedCapture()));
        }

        session.Stop();
    }

    public void Dispose()
    {
        session.Dispose();
        server.Dispose();
    }

    [Fact]
    public async Task Nur_ausgewaehlte_Inhalte_werden_gesendet_und_gespeichert()
    {
        var spy = new Interceptor();
        var report = Filled();
        report = report with { Steps = [report.Steps[0] with { IncludeImage = true }, report.Steps[1] with { Include = false, IncludeImage = true }, report.Steps[2]] };

        var (saved, result) = await session.SubmitAsync(report, Client(spy));

        Assert.Equal(SubmissionOutcome.Accepted, result.Outcome);
        Assert.NotNull(saved.SubmittedAt);
        Assert.True(Assert.Single(store.List()).Submitted);
        Assert.DoesNotContain("GEHEIM", spy.LastBody);
        Assert.DoesNotContain(session.Document.Entries[1].Id.ToString(), spy.LastBody);
        using var db = server.Db();
        Assert.Single(db.Images);
        Assert.Equal(["Termin öffnen", "Dauer ist falsch"], db.Set<Data.ReportEntry>().OrderBy(e => e.Number).Select(e => e.Text));
        var page = await server.Client(ScoutServer.Qa).GetStringAsync($"/reports/{report.SubmissionId}");
        foreach (var expected in new[] { "Scout Test-App", "26.1", "0.1.0.0", "Titel", "Soll-Text", "Ist-Text", "Alice" })
            Assert.Contains(expected, page);
        Assert.Throws<InvalidOperationException>(() => session.SaveReport(saved));
    }

    [Fact]
    public async Task Verbindungsfehler_laesst_den_Entwurf_zur_Wiederholung_stehen()
    {
        var report = Filled();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SubmitAsync(report, Client(new() { FailBefore = true })));

        var reopened = session.OpenReport();
        Assert.Equal((report.SubmissionId, "Titel", null), (reopened.SubmissionId, reopened.Title, reopened.SubmittedAt));
        Assert.Equal(SubmissionOutcome.Accepted, (await session.SubmitAsync(reopened, Client())).Result.Outcome);
    }

    [Fact]
    public async Task Timeout_nach_Speicherung_erzeugt_bei_Wiederholung_keine_zweite_Meldung()
    {
        var (report, first) = await session.SubmitAsync(Filled(), Client(new() { LoseAnswer = true }));
        Assert.Equal(SubmissionOutcome.Unknown, first.Outcome);
        Assert.Null(report.SubmittedAt);
        // Auch ein inzwischen geschlossenes Release verhindert die Bestätigung der früheren Speicherung nicht.
        server.Admin("release", "close", "SCOUT-TESTAPP", "0.1.0.0");

        var (_, second) = await session.SubmitAsync(session.OpenReport(), Client());

        Assert.Equal(SubmissionOutcome.Accepted, second.Outcome);
        using var db = server.Db();
        Assert.Single(db.Reports);
    }

    [Fact]
    public async Task Abweichende_Wiederholung_ist_ein_Konflikt_und_aendert_nichts()
    {
        var (report, _) = await session.SubmitAsync(Filled(), Client(new() { LoseAnswer = true }));

        var (_, result) = await session.SubmitAsync(report with { Title = "Anderer Titel" }, Client());

        Assert.Equal(SubmissionOutcome.Conflict, result.Outcome);
        using var db = server.Db();
        Assert.Equal("Titel", Assert.Single(db.Reports).Title);
        // Auch ein anderes Konto kann die ID nicht verwenden oder bestätigen lassen.
        var package = ScoutServer.Package(report.SubmissionId);
        Assert.Equal(HttpStatusCode.Conflict, (await server.Client(ScoutServer.Bob).PostAsJsonAsync("/api/reports", package, JsonDefaults.Options)).StatusCode);
    }

    [Fact]
    public async Task Gleichzeitige_Einreichungen_erzeugen_eine_Meldung()
    {
        var package = ScoutServer.Package();
        var client = server.Client(ScoutServer.Alice);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => client.PostAsJsonAsync("/api/reports", package, JsonDefaults.Options)));

        Assert.All(responses, r => Assert.True(r.IsSuccessStatusCode, r.StatusCode.ToString()));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        using var db = server.Db();
        Assert.Single(db.Reports);
    }

    [Fact]
    public async Task Unvollstaendige_und_nicht_freigegebene_Pakete_bleiben_unsichtbar()
    {
        var valid = ScoutServer.Package();
        var json = JsonSerializer.Serialize(valid, JsonDefaults.Options);
        var client = server.Client(ScoutServer.Alice);
        Assert.Equal(HttpStatusCode.BadRequest, await Raw(json[..(json.Length / 2)]));
        Assert.Equal(HttpStatusCode.BadRequest, await Raw(json.Replace("\"title\"", "\"titel\"")));
        Assert.Equal(HttpStatusCode.BadRequest, await Raw("null"));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(valid with { Steps = [null!] }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(valid with { Steps = [] }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(valid with { Steps = [valid.Steps[1]] }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(valid with { Steps = [valid.Steps[0] with { Png = [1, 2] }] }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(valid with { Title = " " }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Send(valid with { ProfileVersion = 2 }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Send(valid with { ProductId = "MEDICAL-OFFICE" }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Send(valid with { Environment = "Produktion" }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Send(valid with { Build = "9.9" }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Send(valid with { Release = "25.0" }));

        using var db = server.Db();
        Assert.Empty(db.Reports);
        Assert.Empty(db.Images);

        async Task<HttpStatusCode> Raw(string body) =>
            (await client.PostAsync("/api/reports", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode;

        async Task<HttpStatusCode> Send(ReportPackage package) =>
            (await client.PostAsJsonAsync("/api/reports", package, JsonDefaults.Options)).StatusCode;
    }

    [Fact]
    public async Task Abgelehnter_Entwurf_ermittelt_das_Release_erneut()
    {
        server.Admin("release", "close", "SCOUT-TESTAPP", "0.1.0.0");
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SubmitAsync(Filled(), Client()));

        var (report, result) = await session.SubmitAsync(session.OpenReport() with { Release = "veraltet" }, Client());

        Assert.Equal(SubmissionOutcome.Rejected, result.Outcome);
        Assert.Null(report.Release);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://scout.firma.example")]
    [InlineData("ftp://scout")]
    public void Unsichere_Serveradressen_werden_abgelehnt(string? address) =>
        Assert.Throws<InvalidOperationException>(() => ScoutClient.ParseServer(address));

    private ReportDocument Filled() => session.OpenReport() with { Title = "Titel", Expected = "Soll-Text", Actual = "Ist-Text" };

    private ScoutClient Client(Interceptor? interceptor = null) =>
        new(interceptor is null ? server.Client(ScoutServer.Alice) : server.Client(ScoutServer.Alice, interceptor));

    private sealed class FixedCapture : IWindowCapture
    {
        public CaptureResult Capture(ApplicationProfile profile, WindowBinding binding) => CaptureResult.Success(ScoutServer.Png);
    }

    private sealed class Interceptor : DelegatingHandler
    {
        public bool FailBefore { get; init; }

        public bool LoseAnswer { get; init; }

        public string LastBody { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (FailBefore)
                throw new HttpRequestException("getrennt");
            if (request.Content is not null)
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            var response = await base.SendAsync(request, cancellationToken);
            return LoseAnswer && request.Method == HttpMethod.Post ? throw new TaskCanceledException("Zeitüberschreitung") : response;
        }
    }
}
