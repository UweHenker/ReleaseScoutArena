using System.Net;
using System.Net.Http.Json;
using System.Text;
using ReleaseScout.Core;

namespace ReleaseScout.Intranet.Tests;

public sealed class AccessTests : IDisposable
{
    private readonly ScoutServer server = new();

    public void Dispose() => server.Dispose();

    [Fact]
    public async Task Nur_der_Zustandstest_ist_ohne_Anmeldung_erreichbar()
    {
        Assert.Equal("Healthy", await server.Client(null).GetStringAsync("/health"));
        foreach (var path in new[] { "/", "/api/releases?productId=X", $"/reports/{Guid.NewGuid()}", $"/api/reports/{Guid.NewGuid()}" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await server.Client(null).GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await server.Client(ScoutServer.Stranger).GetAsync(path)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await Post(ScoutServer.Stranger, ScoutServer.Package())).StatusCode);
    }

    [Fact]
    public async Task Support_sieht_nur_eigene_Meldungen_und_die_QS_alle()
    {
        var package = ScoutServer.Package();
        Assert.Equal(HttpStatusCode.Created, (await Post(ScoutServer.Alice, package)).StatusCode);
        var paths = new[]
        {
            $"/reports/{package.SubmissionId}",
            $"/api/reports/{package.SubmissionId}",
            $"/api/reports/{package.SubmissionId}/images/{package.Steps[0].Id}",
        };

        foreach (var path in paths)
        {
            Assert.Equal(HttpStatusCode.OK, (await server.Client(ScoutServer.Alice).GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await server.Client(ScoutServer.Qa).GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await server.Client(ScoutServer.Bob).GetAsync(path)).StatusCode);
        }

        Assert.Contains(package.Title, await server.Client(ScoutServer.Qa).GetStringAsync("/"));
        Assert.DoesNotContain(package.Title, await server.Client(ScoutServer.Bob).GetStringAsync("/"));
        var detail = await server.Client(ScoutServer.Qa).GetStringAsync(paths[0]);
        Assert.DoesNotContain("<b>falsch</b>", detail);
        Assert.Contains("&lt;b&gt;falsch&lt;/b&gt;", detail);
    }

    [Fact]
    public async Task Deaktivierung_wirkt_bei_der_naechsten_Anfrage()
    {
        Assert.Equal(HttpStatusCode.OK, (await server.Client(ScoutServer.Bob).GetAsync("/")).StatusCode);

        server.Admin("participant", "deactivate", ScoutServer.Bob.ToLowerInvariant());

        Assert.Equal(HttpStatusCode.Forbidden, (await server.Client(ScoutServer.Bob).GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(ScoutServer.Bob, ScoutServer.Package())).StatusCode);
    }

    [Fact]
    public async Task Einreichung_verlangt_JSON_als_Inhaltstyp()
    {
        // Text und Formulare könnte eine fremde Webseite mit der Anmeldung des Browsers absenden.
        var response = await server.Client(ScoutServer.Alice).PostAsync("/api/reports", new StringContent("{}", Encoding.UTF8, "text/plain"));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    private Task<HttpResponseMessage> Post(string account, ReportPackage package) =>
        server.Client(account).PostAsJsonAsync("/api/reports", package, JsonDefaults.Options);
}
