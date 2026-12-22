using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using ReleaseScout.Core;

namespace ReleaseScout.Intranet.Tests;

/// <summary>Angemeldeter Browser: liest Seiten und sendet deren echte Formulare.</summary>
public sealed partial class WebSession(ScoutServer server, string account)
{
    private readonly HttpClient http = server.Client(account, new CookieHandler());

    public async Task<string> Get(string path) => WebUtility.HtmlDecode(await http.GetStringAsync(path));

    public async Task<HttpStatusCode> Status(string path) => (await http.GetAsync(path)).StatusCode;

    public async Task<Guid> Submit(ReportPackage? package = null)
    {
        package ??= ScoutServer.Package();
        (await http.PostAsJsonAsync("/api/reports", package, JsonDefaults.Options)).EnsureSuccessStatusCode();
        return package.SubmissionId;
    }

    /// <summary>Verdeckte Felder eines Formulars der Seite, einschließlich Formularschutz und Vorgangs-ID.</summary>
    public async Task<Dictionary<string, string>> Form(string path, string handler)
    {
        var html = await http.GetStringAsync(path);
        var form = Forms().Matches(html).Select(m => m.Value).FirstOrDefault(f => f.Contains($"handler={handler}", StringComparison.Ordinal));
        Assert.True(form is not null, $"Formular {handler} fehlt auf {path}.");
        return Hidden().Matches(form).ToDictionary(m => Attribute(m.Value, "name"), m => Attribute(m.Value, "value"));
    }

    /// <summary>Sendet das Formular und liefert die danach angezeigte Seite.</summary>
    public async Task<string> Post(string path, string handler, Dictionary<string, string> fields)
    {
        using var response = await PostRaw(path, handler, fields);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return await Get(response.Headers.Location!.ToString());
    }

    public Task<HttpResponseMessage> PostRaw(string path, string handler, Dictionary<string, string> fields) =>
        http.PostAsync($"{path}{(path.Contains('?') ? '&' : '?')}handler={handler}", new FormUrlEncodedContent(fields));

    public async Task<string> Send(string path, string handler, params (string Name, string Value)[] values)
    {
        var fields = await Form(path, handler);
        foreach (var (name, value) in values)
            fields[name] = value;
        return await Post(path, handler, fields);
    }

    private static string Attribute(string tag, string name) =>
        WebUtility.HtmlDecode(Regex.Match(tag, $"{name}=\"([^\"]*)\"").Groups[1].Value);

    [GeneratedRegex("<form.*?</form>", RegexOptions.Singleline)]
    private static partial Regex Forms();

    [GeneratedRegex("<input[^>]*type=\"hidden\"[^>]*>")]
    private static partial Regex Hidden();

    private sealed class CookieHandler : DelegatingHandler
    {
        private readonly CookieContainer cookies = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (cookies.GetCookieHeader(request.RequestUri!) is { Length: > 0 } header)
                request.Headers.Add("Cookie", header);
            var response = await base.SendAsync(request, cancellationToken);
            if (response.Headers.TryGetValues("Set-Cookie", out var values))
            {
                foreach (var value in values)
                    cookies.SetCookies(request.RequestUri!, value);
            }

            return response;
        }
    }
}
