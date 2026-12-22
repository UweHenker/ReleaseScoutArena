using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ReleaseScout.Core;

// Alle Tests teilen sich einen Desktop.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ReleaseScout.Windows.Tests;

/// <summary>Gestartete Anwendung, die beim Aufräumen beendet wird.</summary>
internal sealed class App : IDisposable
{
    // Mit SCOUT_APP_DIR laufen dieselben Tests gegen die per MSI installierten Programme.
    private static readonly string Folder =
        Environment.GetEnvironmentVariable("SCOUT_APP_DIR") is { Length: > 0 } installed ? installed : AppContext.BaseDirectory;

    public static readonly ApplicationProfile TestAppProfile =
        ProfileCatalog.Load(Path.Combine(Folder, "profiles")).Profiles.Single(p => p.Id == "scout-testapp");

    public App(string name, string? dataDirectory = null, string? server = null)
    {
        var start = new ProcessStartInfo(Path.Combine(Folder, name + ".exe"));
        if (dataDirectory is not null)
            start.Environment["RELEASESCOUT_DATA"] = dataDirectory;
        start.Environment["RELEASESCOUT_SERVER"] = server ?? "";
        Process = Process.Start(start)!;
        Window = Desktop.WaitFor(() =>
        {
            Process.Refresh();
            return Process.MainWindowHandle == 0 ? null : AutomationElement.FromHandle(Process.MainWindowHandle);
        }, $"Hauptfenster von {name}");
        Handle = Window.Current.NativeWindowHandle;
        // Das Fenster existiert kurz bevor sein Inhalt gezeichnet ist.
        Process.WaitForInputIdle(10_000);
        Thread.Sleep(500);
    }

    public Process Process { get; }

    public AutomationElement Window { get; }

    public nint Handle { get; }

    public static App StartTestApp() => new("ReleaseScout.TestApp");

    public WindowSnapshot Snapshot() => WindowFinder.Inspect(Handle)!;

    public void Kill()
    {
        Process.Kill();
        Process.WaitForExit();
    }

    public void Dispose()
    {
        if (!Process.HasExited)
            Kill();
        Process.Dispose();
    }
}

internal static class Desktop
{
    private delegate bool EnumWindowsProc(nint window, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int maximum);

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);

    public static void Minimize(nint window) => ShowWindow(window, 6);

    /// <summary>Stellt einem Prozess die Windows-Nachricht für eine gesperrte Sitzung zu.</summary>
    public static void SendSessionLock(Process process)
    {
        const uint WmWtsSessionChange = 0x02B1;
        const int WtsSessionLock = 7;
        var sent = 0;
        EnumWindows((window, parameter) =>
        {
            var name = new StringBuilder(256);
            _ = GetWindowThreadProcessId(window, out var processId);
            _ = GetClassName(window, name, name.Capacity);
            if (processId == process.Id && name.ToString().StartsWith(".NET-BroadcastEventWindow", StringComparison.Ordinal))
            {
                SendMessage(window, WmWtsSessionChange, WtsSessionLock, 0);
                sent++;
            }

            return true;
        }, 0);
        Assert.True(sent > 0, "Kein Empfänger für Sitzungsereignisse gefunden.");
    }

    public static T WaitFor<T>(Func<T?> probe, string what) where T : class
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (probe() is { } found)
                return found;
            Thread.Sleep(50);
        }

        throw new TimeoutException($"Nicht rechtzeitig gefunden: {what}");
    }

    public static void WaitUntil(Func<bool> condition, string what) => WaitFor(() => condition() ? "" : null, what);

    public static AutomationElement? TryFind(this AutomationElement root, string id) =>
        root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));

    public static AutomationElement Find(this AutomationElement root, string id) => WaitFor(() => root.TryFind(id), id);

    public static void Click(this AutomationElement root, string id)
    {
        var button = root.Find(id);
        WaitUntil(() => button.Current.IsEnabled, $"{id} aktiv");
        ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }

    public static void Type(this AutomationElement root, string id, string text)
    {
        var box = root.Find(id);
        WaitUntil(() => box.Current.IsEnabled, $"{id} aktiv");
        ((ValuePattern)box.GetCurrentPattern(ValuePattern.Pattern)).SetValue(text);
    }

    public static void SelectItem(this AutomationElement root, string id, int index)
    {
        var list = root.Find(id);
        if (list.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expand))
            ((ExpandCollapsePattern)expand).Expand();
        var item = WaitFor(() =>
        {
            var items = list.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsSelectionItemPatternAvailableProperty, true));
            return items.Count > index ? items[index] : null;
        }, $"{id}[{index}]");
        ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        if (expand is not null)
            ((ExpandCollapsePattern)expand).Collapse();
    }

    public static void WaitForText(this AutomationElement root, string id, string expected) =>
        WaitUntil(() => root.TryFind(id)?.Current.Name.Contains(expected, StringComparison.Ordinal) == true, $"{id} = {expected}");

    /// <summary>Legt Bilder der synthetischen Testfenster ab, wenn SCOUT_SCREENSHOTS gesetzt ist.</summary>
    public static void Keep(string name, byte[] png)
    {
        if (Environment.GetEnvironmentVariable("SCOUT_SCREENSHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), png);
        }
    }

    public static BitmapSource Decode(byte[] png) =>
        BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];

    public static int CountPixels(byte[] png, Color color)
    {
        var image = new FormatConvertedBitmap(Decode(png), PixelFormats.Bgr24, null, 0);
        var stride = image.PixelWidth * 3;
        var pixels = new byte[stride * image.PixelHeight];
        image.CopyPixels(pixels, stride, 0);
        return Enumerable.Range(0, pixels.Length / 3)
            .Count(i => pixels[i * 3] == color.B && pixels[i * 3 + 1] == color.G && pixels[i * 3 + 2] == color.R);
    }
}

/// <summary>Fremdes, einfarbiges Fenster, das alle anderen verdeckt.</summary>
internal sealed class CoveringWindow : IDisposable
{
    public static readonly Color Color = Colors.Magenta;
    private readonly Thread thread;
    private Dispatcher? dispatcher;

    public CoveringWindow()
    {
        using var shown = new ManualResetEventSlim();
        thread = new Thread(() =>
        {
            var window = new Window
            {
                Title = "Fremdes Fenster",
                Background = new SolidColorBrush(Color),
                WindowStyle = WindowStyle.None,
                WindowState = WindowState.Maximized,
                Topmost = true,
                // ContentRendered wird nur für Fenster mit Inhalt ausgelöst.
                Content = new System.Windows.Controls.Border(),
            };
            window.ContentRendered += (_, _) => shown.Set();
            dispatcher = Dispatcher.CurrentDispatcher;
            window.Show();
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(shown.Wait(TimeSpan.FromSeconds(20)));
    }

    public void Dispose()
    {
        dispatcher!.InvokeShutdown();
        thread.Join();
    }
}
