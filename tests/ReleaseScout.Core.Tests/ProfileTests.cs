using ReleaseScout.Core;

namespace ReleaseScout.Core.Tests;

public sealed class ProfileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("scout-profiles").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void Mitgelieferte_Profile_sind_gueltig()
    {
        var catalog = ProfileCatalog.Load(Path.Combine(AppContext.BaseDirectory, "profiles"));

        Assert.Empty(catalog.Errors);
        Assert.Equal(["medical-office", "scout-testapp"], catalog.Profiles.Select(p => p.Id));
    }

    [Fact]
    public void Fehlerhafte_und_doppelte_Profile_blockieren_gueltige_nicht()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "profiles", "scout-testapp.profile.json");
        var json = File.ReadAllText(source);
        File.WriteAllText(Path.Combine(directory, "a.profile.json"), json);
        File.WriteAllText(Path.Combine(directory, "b.profile.json"), json);
        File.WriteAllText(Path.Combine(directory, "c.profile.json"), "{ kaputt");
        File.WriteAllText(Path.Combine(directory, "d.profile.json"), json.Replace("\"enabled\"", "\"enabeld\""));
        File.WriteAllText(Path.Combine(directory, "e.profile.json"), json.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2"));

        var catalog = ProfileCatalog.Load(directory);

        Assert.Single(catalog.Profiles);
        Assert.Equal(["b", "c", "d", "e"], catalog.Errors.Select(e => e[..1]).Distinct());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".*")]
    [InlineData("(")]
    public void Aktive_Aufnahme_verlangt_brauchbaren_Testnachweis(string? pattern)
    {
        var profile = TestData.Profile with { Capture = TestData.Profile.Capture with { TestContextPattern = pattern } };

        Assert.Single(profile.Validate());
    }

    [Fact]
    public void Aktive_Aufnahme_verlangt_Prozessnamen()
    {
        var profile = TestData.Profile with { Capture = TestData.Profile.Capture with { ProcessNames = [] } };

        Assert.Single(profile.Validate());
    }

    [Fact]
    public void Fensterpruefung_lehnt_alles_ab_was_nicht_zum_Profil_passt()
    {
        var window = TestData.Window;
        var binding = WindowBinding.For(window);

        Assert.Null(WindowGuard.Reject(TestData.Profile, binding, window));
        Assert.NotNull(WindowGuard.Reject(TestData.Profile, binding, null));
        Assert.NotNull(WindowGuard.Reject(TestData.Profile, window with { ProcessName = "Fremd" }));
        Assert.NotNull(WindowGuard.Reject(TestData.Profile, window with { Title = "Andere [TEST]" }));
        Assert.NotNull(WindowGuard.Reject(TestData.Profile, window with { Title = "Demo Produktiv" }));
        Assert.NotNull(WindowGuard.Reject(TestData.TextProfile, window));
        // Gleiches Handle und gleiche PID, aber neu gestarteter Prozess.
        Assert.NotNull(WindowGuard.Reject(TestData.Profile, binding,
            window with { ProcessStartUtc = window.ProcessStartUtc.AddSeconds(1) }));
    }
}
