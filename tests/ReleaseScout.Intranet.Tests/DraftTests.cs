using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ReleaseScout.Core;
using ReleaseScout.Intranet.Drafts;

namespace ReleaseScout.Intranet.Tests;

public sealed class DraftTests
{
    private static readonly DraftRequest Request = new()
    {
        Application = "Scout Test-App",
        Environment = "Testumgebung",
        Build = "0.1.0.0",
        Notes = [new(Guid.NewGuid(), EntryKind.Step, "tag geändert"), new(Guid.NewGuid(), EntryKind.Finding, "dauer nur noch 15")],
    };

    private const string Complete = """
        {
          "title": { "text": "Dauer geht verloren", "evidence": ["S2"] },
          "preconditions": null,
          "steps": [ { "id": "S2", "text": "Dauer beträgt 15 Minuten." }, { "id": "S1", "text": "Tag ändern." },
                     { "id": "S1", "text": "Doppelt" }, { "id": "S9", "text": "Erfunden" } ],
          "expected": { "text": "45 Minuten", "evidence": ["S7"] },
          "actual": { "text": "15 Minuten", "evidence": ["S2", "S8"] },
          "openQuestions": [ "Welche Dauer war gewählt?" ]
        }
        """;

    [Fact]
    public async Task Entwurf_behaelt_nur_belegte_Aussagen_und_kennzeichnet_Fehlendes()
    {
        var draft = await Create(Complete);

        Assert.Equal(("Scout Test-App", "Testumgebung", "0.1.0.0"), (draft.Application, draft.Environment, draft.Build));
        Assert.Equal("Dauer geht verloren", draft.Title);
        Assert.Equal("15 Minuten", draft.Actual);
        Assert.Null(draft.Expected);
        Assert.Null(draft.Preconditions);
        Assert.Equal([(Request.Notes[0].Id, "Tag ändern."), (Request.Notes[1].Id, "Dauer beträgt 15 Minuten.")],
            draft.Steps.Select(s => (s.StepId, s.Text)));
        Assert.Contains(draft.OpenQuestions, q => q.StartsWith("Soll", StringComparison.Ordinal));
        Assert.Contains(draft.OpenQuestions, q => q.StartsWith("Voraussetzungen", StringComparison.Ordinal));
        Assert.Contains("Welche Dauer war gewählt?", draft.OpenQuestions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Gern, hier ist der Entwurf")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"title":null,"preconditions":null,"steps":[null],"expected":null,"actual":null,"openQuestions":[]}""")]
    public async Task Ungueltige_Antworten_sind_kein_Entwurf(string answer) =>
        await Assert.ThrowsAsync<DraftUnavailableException>(() => Create(answer));

    [Fact]
    public async Task Metadaten_gehen_nur_mit_Freigabe_an_das_Modell()
    {
        var model = new FixedModel(Complete);
        await new DraftService(model, new() { IncludeApplication = false, IncludeEnvironment = false, IncludeBuild = false })
            .CreateAsync(Request, default);

        Assert.Equal((null, null, null), (model.Input!.Application, model.Input.Environment, model.Input.Build));
        Assert.Equal(["S1", "S2"], model.Input.Notes.Select(n => n.Id));
    }

    [Fact]
    public async Task Haengendes_Modell_wird_abgebrochen()
    {
        var service = new DraftService(new HangingModel(), new() { TimeoutSeconds = 1 });

        await Assert.ThrowsAsync<DraftUnavailableException>(() => service.CreateAsync(Request, default));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "stop", true)]
    [InlineData(HttpStatusCode.OK, "length", false)]
    [InlineData(HttpStatusCode.TooManyRequests, "stop", false)]
    public async Task Kompatible_Schnittstelle_wird_streng_ausgewertet(HttpStatusCode status, string finish, bool usable)
    {
        var handler = new FixedHandler(status, JsonSerializer.Serialize(new
        {
            choices = new[] { new { finish_reason = finish, message = new { content = Complete } } },
        }));
        var options = new DraftOptions { Adapter = DraftAdapter.OpenAiCompatible, BaseUrl = "https://ki.example/v1/", Model = "m", ApiKey = "k" };
        var model = new OpenAiCompatibleDraftModel(new HttpClient(handler), options);

        var answer = model.CompleteAsync(new("App", null, null, []), default);

        if (usable)
            Assert.Equal(Complete, await answer);
        else
            await Assert.ThrowsAsync<DraftUnavailableException>(() => answer);
        Assert.Equal("https://ki.example/v1/chat/completions", handler.Address);
        Assert.DoesNotContain("environment\\\":\\\"", handler.Body);
    }

    [Fact]
    public async Task Testadapter_liefert_ueber_den_Dienst_einen_Entwurf_und_eigene_Eingaben_bleiben()
    {
        using var server = new ScoutServer();
        var draft = await new ScoutClient(server.Client(ScoutServer.Alice)).CreateDraftAsync(Request);
        var session = Session();
        var report = ReportDocument.For(session) with { Title = "Mein Titel" };
        report = report with { Steps = [report.Steps[0] with { Text = "Von mir geändert" }, report.Steps[1]] };

        var changed = report.Apply(draft with
        {
            Steps = [new(Request.Notes[0].Id, "KI 1"), new(Request.Notes[1].Id, "KI 2")],
        }, session);

        Assert.Equal("Mein Titel", changed.Title);
        Assert.Equal("dauer nur noch 15", changed.Actual);
        Assert.Equal("", changed.Expected);
        Assert.Contains("Testadapter", changed.OpenQuestions);
        Assert.Equal(["Von mir geändert", "KI 2"], changed.Steps.Select(s => s.Text));
        Assert.Equal(changed, changed.Apply(draft with { Steps = [] }, session) with { Steps = changed.Steps });
    }

    [Fact]
    public async Task Ohne_Modellzugang_nennt_der_Dienst_den_Grund()
    {
        using var server = new ScoutServer(services => Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions
            .AddScoped<IDraftModel, NoDraftModel>(services));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ScoutClient(server.Client(ScoutServer.Alice)).CreateDraftAsync(Request));

        Assert.Contains("von Hand", error.Message);
        var empty = await server.Client(ScoutServer.Alice).PostAsJsonAsync("/api/drafts", Request with { Notes = [] }, JsonDefaults.Options);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }

    private static Task<ReportDraft> Create(string answer) =>
        new DraftService(new FixedModel(answer), new()).CreateAsync(Request, default);

    private static SessionDocument Session() => new()
    {
        SchemaVersion = 1,
        Id = Guid.NewGuid(),
        Status = SessionStatus.Completed,
        ProfileId = "p",
        ProfileVersion = 1,
        ProductId = "p",
        ApplicationName = "a",
        Environment = "e",
        Build = "b",
        StartedAt = DateTimeOffset.UtcNow,
        Entries = [.. Request.Notes.Select((n, i) => new SessionEntry
        {
            Id = n.Id, Number = i + 1, Kind = n.Kind, Text = n.Text, At = DateTimeOffset.UtcNow,
        })],
    };

    private sealed class FixedModel(string answer) : IDraftModel
    {
        public ModelInput? Input { get; private set; }

        public Task<string> CompleteAsync(ModelInput input, CancellationToken cancellation)
        {
            Input = input;
            return Task.FromResult(answer);
        }
    }

    private sealed class HangingModel : IDraftModel
    {
        public async Task<string> CompleteAsync(ModelInput input, CancellationToken cancellation)
        {
            await Task.Delay(Timeout.Infinite, cancellation);
            return "";
        }
    }

    private sealed class FixedHandler(HttpStatusCode status, string answer) : HttpMessageHandler
    {
        public string? Address { get; private set; }

        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Address = request.RequestUri!.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }
}
