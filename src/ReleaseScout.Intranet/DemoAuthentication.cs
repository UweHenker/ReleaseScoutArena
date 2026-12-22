using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ReleaseScout.Intranet;

/// <summary>
/// Anmeldung ohne Firmenkonto für Entwicklung und Tests. Startet nur in der Umgebung „Development“ und nimmt nur
/// Anfragen vom eigenen Rechner an.
/// </summary>
public sealed class DemoAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Demo";
    public const string AccountHeader = "X-Demo-Account";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Context.Connection.RemoteIpAddress is { } address && !System.Net.IPAddress.IsLoopback(address))
            return Task.FromResult(AuthenticateResult.Fail("Die Demo-Anmeldung gilt nur lokal."));
        var account = Request.Headers[AccountHeader].FirstOrDefault()
            ?? Context.RequestServices.GetRequiredService<IConfiguration>()["Authentication:DemoAccount"];
        if (string.IsNullOrWhiteSpace(account))
            return Task.FromResult(AuthenticateResult.NoResult());
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, account)], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(identity), SchemeName)));
    }
}
