using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ReleaseScout.Core;
using ReleaseScout.Intranet;
using ReleaseScout.Intranet.Api;
using ReleaseScout.Intranet.Data;
using ReleaseScout.Intranet.Drafts;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // Ein Windows-Dienst startet in system32. Konfiguration und Seiten liegen neben dem Programm.
    ContentRootPath = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService()
        ? AppContext.BaseDirectory : null,
});
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables().AddCommandLine(args);
if (AdminCommands.Run(args, builder.Configuration, Console.Out) is { } exitCode)
    return exitCode;

builder.Host.UseWindowsService(service => service.ServiceName = "ReleaseScoutIntranet");
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = ReportPackage.MaxRequestBytes);

builder.Services.AddSingleton(services => DatabaseFile.From(services.GetRequiredService<IConfiguration>()));
builder.Services.AddDbContext<ScoutDb>((services, options) =>
    options.UseSqlite(services.GetRequiredService<DatabaseFile>().ConnectionString));
builder.Services.AddSingleton(TimeProvider.System);

if (builder.Configuration["Authentication:Mode"] == DemoAuthentication.SchemeName)
{
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("Die Demo-Anmeldung ist nur in der Umgebung Development erlaubt.");
    builder.Services.AddAuthentication(DemoAuthentication.SchemeName)
        .AddScheme<AuthenticationSchemeOptions, DemoAuthentication>(DemoAuthentication.SchemeName, null);
}
else
{
    builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
}

builder.Services.AddScoped<IClaimsTransformation, ParticipantClaims>();
var participant = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim(ParticipantClaims.IdClaim).Build();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(ParticipantClaims.ParticipantPolicy, participant)
    .AddPolicy(ParticipantClaims.AdminPolicy, policy => policy.RequireAuthenticatedUser()
        .RequireClaim(ParticipantClaims.RoleClaim, nameof(ParticipantRole.Admin)))
    // Gilt für jede Seite und jeden Endpunkt ohne eigene Angabe.
    .SetFallbackPolicy(participant);

builder.Services.AddSingleton(services =>
{
    var options = services.GetRequiredService<IConfiguration>().GetSection("Drafts").Get<DraftOptions>() ?? new();
    options.Validate();
    return options;
});
builder.Services.AddHttpClient<OpenAiCompatibleDraftModel>(client => client.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IDraftModel>(services => services.GetRequiredService<DraftOptions>().Adapter switch
{
    DraftAdapter.Test => new TestDraftModel(),
    DraftAdapter.OpenAiCompatible => services.GetRequiredService<OpenAiCompatibleDraftModel>(),
    _ => new NoDraftModel(),
});
builder.Services.AddScoped<DraftService>();

builder.Services.AddScoped<TriageService>();
builder.Services.AddScoped<PointService>();
builder.Services.AddSingleton<IAccountDirectory, AccountDirectory>();

// Schlüssel für Formularschutz und Meldungen bleiben über einen Neustart gültig.
var keys = builder.Services.AddDataProtection().SetApplicationName("ReleaseScoutArena");
builder.Services.AddOptions<KeyManagementOptions>().Configure<DatabaseFile>((options, file) =>
    options.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(file.FullPath + ".keys"), NullLoggerFactory.Instance));
if (OperatingSystem.IsWindows())
    keys.ProtectKeysWithDpapi(protectToLocalMachine: true);

builder.Services.AddRazorPages(options => options.Conventions.AuthorizeFolder("/Admin", ParticipantClaims.AdminPolicy));
builder.Services.AddHealthChecks().AddDbContextCheck<ScoutDb>();

var app = builder.Build();
_ = app.Services.GetRequiredService<DraftOptions>();
var database = app.Services.GetRequiredService<DatabaseFile>();
using var databaseLock = database.Lock();
database.Open().Dispose();

app.Use((context, next) =>
{
    var headers = context.Response.Headers;
    headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; form-action 'self'; base-uri 'none'";
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "same-origin";
    headers.CacheControl = "no-store";
    return next(context);
});
app.UseStatusCodePages(async status =>
{
    // Seiten erklären eine Ablehnung, die API antwortet selbst.
    if (status.HttpContext.Response.StatusCode == StatusCodes.Status403Forbidden)
    {
        status.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await status.HttpContext.Response.WriteAsync(
            "Ihr Konto ist für Release Scout nicht freigeschaltet oder darf diese Seite nicht öffnen. Bitte wenden Sie sich an die QS.");
    }
});
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapScoutApi();
app.MapRazorPages();
app.Run();
return 0;

public partial class Program;
