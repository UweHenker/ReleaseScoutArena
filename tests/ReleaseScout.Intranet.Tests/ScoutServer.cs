using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReleaseScout.Core;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Tests;

/// <summary>Dienst mit eigener Datenbank, zwei Support-Konten, einem QS-Konto und einem fremden Konto.</summary>
public sealed class ScoutServer : IDisposable
{
    public const string Alice = @"FIRMA\alice";
    public const string Bob = @"FIRMA\bob";
    public const string Qa = @"FIRMA\qs";
    public const string Stranger = @"FIRMA\fremd";

    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private readonly string directory = Directory.CreateTempSubdirectory("scout-server").FullName;
    private readonly Action<IServiceCollection>? configure;
    private WebApplicationFactory<Program>? factory;

    public ScoutServer(Action<IServiceCollection>? configure = null)
    {
        this.configure = configure;
        Admin("participant", "set", Alice, "support", "Alice");
        Admin("participant", "set", Bob, "support", "Bob");
        Admin("participant", "set", Qa, "admin", "Quinn");
        Admin("profile", "approve", Path.Combine(AppContext.BaseDirectory, "profiles", "scout-testapp.profile.json"));
        Admin("release", "open", "SCOUT-TESTAPP", "26.1", "0.1.0.0");
    }

    public string DatabasePath => Path.Combine(directory, "scout.db");

    public string PathFor(string name) => Path.Combine(directory, name);

    public string Admin(params string[] args)
    {
        var (code, output) = TryAdmin(args);
        Assert.True(code == 0, output);
        return output;
    }

    public (int? Code, string Output) TryAdmin(params string[] args)
    {
        var output = new StringWriter();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Database:Path", DatabasePath)]).Build();
        return (AdminCommands.Run(args, configuration, output), output.ToString().Trim());
    }

    public HttpClient Client(string? account, params DelegatingHandler[] handlers)
    {
        factory ??= new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("Database:Path", DatabasePath);
            host.UseSetting("Authentication:DemoAccount", "");
            if (configure is not null)
                host.ConfigureTestServices(configure);
        });
        var client = factory.CreateDefaultClient(handlers);
        if (account is not null)
            client.DefaultRequestHeaders.Add(DemoAuthentication.AccountHeader, account);
        return client;
    }

    public ScoutDb Db() => new DatabaseFile(DatabasePath).Open();

    public void Stop()
    {
        var file = new DatabaseFile(DatabasePath);
        if (factory is not null)
        {
            factory.Dispose();
            factory = null;
            // Dispose wartet nicht auf das Ende von Main, erst dort gibt der Dienst seine Sperre frei.
            Assert.True(SpinWait.SpinUntil(() => IsReleased(file), TimeSpan.FromSeconds(10)), "Der Dienst gibt die Datenbank nicht frei.");
        }

        // Nur die eigenen Verbindungen, andere Tests laufen gleichzeitig.
        using var connection = new SqliteConnection(file.ConnectionString);
        SqliteConnection.ClearPool(connection);
    }

    public void Dispose()
    {
        Stop();
        Directory.Delete(directory, recursive: true);
    }

    private static bool IsReleased(DatabaseFile file)
    {
        try
        {
            file.Lock().Dispose();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static ReportPackage Package(Guid? id = null) => new()
    {
        SchemaVersion = 1,
        SubmissionId = id ?? Guid.NewGuid(),
        ProfileId = "scout-testapp",
        ProfileVersion = 1,
        ProductId = "SCOUT-TESTAPP",
        Environment = "Lokale Test-App mit synthetischen Daten",
        Release = "26.1",
        Build = "0.1.0.0",
        Title = "Dauer geht verloren",
        Expected = "45 Minuten",
        Actual = "15 Minuten",
        Steps =
        [
            new() { Id = Guid.NewGuid(), Number = 1, Kind = EntryKind.Step, Text = "Tag ändern", Png = Png },
            new() { Id = Guid.NewGuid(), Number = 2, Kind = EntryKind.Finding, Text = "Dauer <b>falsch</b>" },
        ],
    };
}
