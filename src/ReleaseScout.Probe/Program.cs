using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using ReleaseScout.Core;
using ReleaseScout.Windows;

// Probeaufbau aus RS-01: prüft Fensteraufnahme und UI-Automation einer freigegebenen Testanwendung.
const string Usage = """
    Aufruf:
      ReleaseScout.Probe --list
          Zeigt Prozessnamen, Versionen und Titel sichtbarer Hauptfenster (nur auf der Konsole).
      ReleaseScout.Probe --profile <id> [--seconds <1-600>] [--out <Ordner>] [--save-image]
          Prüft das Testfenster und beobachtet UI-Automation-Ereignisse, während Sie es bedienen.
          Der Bericht enthält keine Titel, Beschriftungen oder Feldinhalte.
    """;

string? profileId = null;
var seconds = 20;
var output = "probe-results";
var saveImage = false;
var list = false;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--list":
            list = true;
            break;
        case "--save-image":
            saveImage = true;
            break;
        case "--profile" when i + 1 < args.Length:
            profileId = args[++i];
            break;
        case "--out" when i + 1 < args.Length:
            output = args[++i];
            break;
        case "--seconds" when i + 1 < args.Length && int.TryParse(args[i + 1], out seconds) && seconds is >= 1 and <= 600:
            i++;
            break;
        default:
            return Fail(Usage, 2);
    }
}

if (list)
{
    foreach (var window in WindowFinder.FindAll())
        Console.WriteLine($"{window.ProcessName}\t{window.FileVersion ?? "-"}\t{window.Title}");
    return 0;
}

if (profileId is null)
    return Fail(Usage, 2);

var catalog = ProfileCatalog.Load(Path.Combine(AppContext.BaseDirectory, "profiles"));
foreach (var error in catalog.Errors)
    Console.Error.WriteLine(error);
if (catalog.Profiles.FirstOrDefault(p => p.Id == profileId) is not { } profile)
    return Fail($"Profil „{profileId}“ nicht gefunden.", 2);
if (!profile.Capture.Enabled)
    return Fail($"Aufnahme gesperrt: {profile.Capture.Note ?? "im Profil nicht freigegeben."}", 1);

var candidates = WindowFinder.FindAllowed(profile);
if (candidates.Count != 1)
    return Fail($"Es muss genau ein passendes Testfenster geöffnet sein, gefunden: {candidates.Count}.", 1);

var target = candidates[0];
var capture = new PrintWindowCapture().Capture(profile, WindowBinding.For(target));
Console.WriteLine($"Einzelbild: {(capture.Png is null ? capture.Failure : "verfügbar")}");

var controls = AutomationProbe.CountControls(target.Handle);
Console.WriteLine($"UI-Automation: {controls.Values.Sum()} Elemente. Bitte das Testfenster jetzt {seconds} Sekunden bedienen.");
IReadOnlyList<AutomationObservation> events;
using (var probe = new AutomationProbe(target.Handle))
{
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    events = probe.Observations;
}

var report = new
{
    ProfileId = profile.Id,
    ProfileVersion = profile.Version,
    Build = target.FileVersion,
    At = DateTimeOffset.Now,
    Windows = RuntimeInformation.OSDescription,
    RemoteSession = DesktopInfo.IsRemoteSession,
    Dpi = DesktopInfo.DpiOf(target.Handle),
    CaptureAvailable = capture.Png is not null,
    CaptureFailure = capture.Failure,
    Controls = controls,
    ObservedSeconds = seconds,
    Events = events.GroupBy(e => e).Select(g => new { g.Key.Event, g.Key.ControlType, g.Key.AutomationId, Count = g.Count() }),
};
Directory.CreateDirectory(output);
var name = Path.Combine(output, $"{profile.Id}-{DateTime.Now:yyyyMMdd-HHmmss}");
File.WriteAllText(name + ".json", JsonSerializer.Serialize(report, JsonDefaults.Options));
if (saveImage && capture.Png is not null)
    File.WriteAllBytes(name + ".png", capture.Png);
Console.WriteLine($"Ereignisse: {events.Count}. Bericht: {Path.GetFullPath(name + ".json")}");
return capture.Png is null ? 1 : 0;

static int Fail(string message, int code)
{
    Console.Error.WriteLine(message);
    return code;
}
