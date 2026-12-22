using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace ReleaseScout.Windows.Tests;

/// <summary>Echter Dienst mit Windows-Anmeldung. Das angemeldete Konto ist als QS-/Admin-Konto zugeordnet.</summary>
internal sealed class IntranetServer : IDisposable
{
    public const string Address = "http://localhost:5087";

    private readonly string directory = Directory.CreateTempSubdirectory("scout-dienst").FullName;
    private readonly Process process;

    public IntranetServer(string build)
    {
        Run("participant", "set", $@"{Environment.UserDomainName}\{Environment.UserName}", "admin", "Testkonto");
        Run("profile", "approve", Path.Combine(AppContext.BaseDirectory, "profiles", "scout-testapp.profile.json"));
        Run("release", "open", "SCOUT-TESTAPP", "Test", build);
        process = Start();
        using var http = new HttpClient();
        Desktop.WaitUntil(() =>
        {
            try
            {
                return http.GetStringAsync(Address + "/health").GetAwaiter().GetResult() == "Healthy";
            }
            catch (HttpRequestException)
            {
                return false;
            }
        }, "Intranet-Dienst");
    }

    public void Dispose()
    {
        process.Kill();
        process.WaitForExit();
        process.Dispose();
        Directory.Delete(directory, recursive: true);
    }

    private void Run(params string[] args)
    {
        using var command = Start(args);
        Assert.True(command.WaitForExit(30_000));
        Assert.Equal(0, command.ExitCode);
    }

    private Process Start(params string[] args)
    {
        // …/tests/ReleaseScout.Windows.Tests/bin/<Konfiguration>/<Framework>/
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = output.Parent!.Name;
        var root = output.Parent.Parent!.Parent!.Parent!.Parent!.FullName;
        var folder = Path.Combine(root, "src", "ReleaseScout.Intranet", "bin", configuration, "net10.0");
        var start = new ProcessStartInfo(Path.Combine(folder, "ReleaseScout.Intranet.exe"), args)
        {
            WorkingDirectory = folder,
            CreateNoWindow = true,
        };
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_URLS"] = Address;
        start.Environment["Database__Path"] = Path.Combine(directory, "scout.db");
        start.Environment["Drafts__Adapter"] = "Test";
        return Process.Start(start)!;
    }
}
