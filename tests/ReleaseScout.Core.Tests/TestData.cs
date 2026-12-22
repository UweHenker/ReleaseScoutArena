using ReleaseScout.Core;

namespace ReleaseScout.Core.Tests;

internal static class TestData
{
    public static readonly byte[] Png = [1, 2, 3];

    public static readonly ApplicationProfile Profile = new()
    {
        SchemaVersion = 1,
        Id = "demo",
        Version = 1,
        ProductId = "DEMO",
        DisplayName = "Demo",
        Environment = "Test",
        BuildSource = BuildSource.FileVersion,
        Capture = new()
        {
            Enabled = true,
            ProcessNames = ["Demo"],
            WindowTitlePattern = "^Demo ",
            TestContextPattern = @"\[TEST\]",
        },
    };

    public static readonly ApplicationProfile TextProfile = Profile with
    {
        Id = "text",
        BuildSource = BuildSource.Manual,
        Capture = new() { Enabled = false },
    };

    public static readonly WindowSnapshot Window =
        new(10, 20, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), "Demo", "Demo [TEST]", "1.2.3");
}

internal sealed class FakeCapture(Func<CaptureResult> capture) : IWindowCapture
{
    public int Calls { get; private set; }

    public CaptureResult Capture(ApplicationProfile profile, WindowBinding binding)
    {
        Calls++;
        return capture();
    }
}

public abstract class StoreTest : IDisposable
{
    private protected SessionStore Store { get; } = new(Path.Combine(Path.GetTempPath(), $"scout-{Guid.NewGuid():N}"));

    private protected string[] ImageFiles(Guid id) =>
        Directory.GetFiles(Path.Combine(Store.Root, id.ToString("D"), "images"));

    public void Dispose()
    {
        if (Directory.Exists(Store.Root))
            Directory.Delete(Store.Root, recursive: true);
        GC.SuppressFinalize(this);
    }
}
