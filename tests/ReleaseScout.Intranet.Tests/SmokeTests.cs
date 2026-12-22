using Microsoft.AspNetCore.Mvc.Testing;

namespace ReleaseScout.Intranet.Tests;

public sealed class SmokeTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("/health", "Healthy")]
    [InlineData("/", "Release Scout Arena")]
    public async Task Dienst_antwortet(string path, string expected)
    {
        var body = await factory.CreateClient().GetStringAsync(path);

        Assert.Contains(expected, body);
    }
}
