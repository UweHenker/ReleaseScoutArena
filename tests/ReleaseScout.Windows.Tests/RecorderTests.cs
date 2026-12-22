using System.IO;
using System.Windows.Automation;
using ReleaseScout.Core;

namespace ReleaseScout.Windows.Tests;

/// <summary>Bedient den echten Rekorder über UI-Automation.</summary>
public sealed class RecorderTests : IDisposable
{
    private readonly string data = Path.Combine(Path.GetTempPath(), $"scout-ui-{Guid.NewGuid():N}");

    private SessionDocument Stored => Assert.Single(new SessionStore(data).List()).Document!;

    public void Dispose()
    {
        if (Directory.Exists(data))
            Directory.Delete(data, recursive: true);
    }

    [Fact]
    public void Aufnahme_mit_Bildern_Pause_Sperre_Fensterwechsel_und_Stopp()
    {
        using var target = App.StartTestApp();
        using var recorder = StartRecorder(profile: 1);
        var ui = recorder.Window;

        ui.Click("StartButton");
        ui.WaitForText("StatusText", "Aufnahme läuft");
        AddStep(ui, "Terminliste geöffnet", 1);
        Assert.NotNull(Stored.Entries[0].Image);

        Toggle(ui, "ImageCheck");
        AddStep(ui, "Ohne Bild", 2);
        Assert.Null(Stored.Entries[1].Image);
        Toggle(ui, "ImageCheck");

        ui.Type("EntryBox", "Dauer falsch");
        ui.Click("FindingButton");
        WaitForEntries(3);
        Assert.Equal(EntryKind.Finding, Stored.Entries[2].Kind);
        KeepWindow("rekorder-aufnahme", recorder);

        ui.Click("RemoveImageButton");
        Desktop.WaitUntil(() => Stored.Entries[0].Image is null, "Bild entfernt");
        Assert.Single(Images());

        ui.Click("PauseButton");
        ui.WaitForText("StatusText", "Pausiert");
        Assert.False(ui.Find("StepButton").Current.IsEnabled);
        ui.Click("ResumeButton");
        ui.WaitForText("StatusText", "Aufnahme läuft");

        Desktop.SendSessionLock(recorder.Process);
        ui.WaitForText("StatusText", "Unterbrochen");
        Assert.False(ui.Find("StepButton").Current.IsEnabled);
        Assert.Equal("Windows wurde gesperrt.", Assert.Single(Stored.Interruptions).Reason);
        ui.Click("ResumeButton");

        // Testfenster weg: Text bleibt nutzbar, ein Bild entsteht nicht.
        target.Kill();
        AddStep(ui, "Nach Absturz der Test-App", 4);
        ui.WaitForText("MessageText", "ohne Bild gespeichert");
        Assert.Single(Images());

        ui.Click("StopButton");
        ui.WaitForText("StatusText", "Abgeschlossen");
        Assert.Equal(SessionStatus.Completed, Stored.Status);
        Assert.Equal([1, 2, 3, 4], Stored.Entries.Select(e => e.Number));
    }

    [Fact]
    public void Abgestuerzter_Rekorder_bietet_die_Aufnahme_wieder_an()
    {
        using var target = App.StartTestApp();
        using (var crashed = StartRecorder(profile: 1))
        {
            crashed.Window.Click("StartButton");
            crashed.Window.WaitForText("StatusText", "Aufnahme läuft");
            AddStep(crashed.Window, "Vor dem Absturz", 1);
            crashed.Kill();
        }

        using var recorder = StartRecorder(profile: 1);
        var ui = recorder.Window;
        ui.WaitForText("RecoveryText", "Nicht abgeschlossene Aufnahmen: 1");
        KeepWindow("rekorder-wiederaufnahme", recorder);
        ui.SelectItem("SessionList", 0);
        ui.Click("OpenButton");
        ui.WaitForText("StatusText", "Unterbrochen");
        ui.Click("ResumeButton");
        ui.WaitForText("StatusText", "Aufnahme läuft");

        ui.SelectItem("RebindBox", 0);
        ui.Click("RebindButton");
        ui.WaitForText("MessageText", "verbunden");
        ui.WaitForText("StatusText", "Aufnahme läuft");
        AddStep(ui, "Nach der Wiederaufnahme", 2);
        Assert.NotNull(Stored.Entries[1].Image);
        ui.Click("StopButton");
        ui.WaitForText("StatusText", "Abgeschlossen");
        Assert.Single(Stored.Interruptions);
    }

    [Fact]
    public void Profil_ohne_Fensteraufnahme_erlaubt_eine_Textsitzung()
    {
        using var recorder = StartRecorder(profile: 0);
        var ui = recorder.Window;

        ui.Click("StartButton");
        ui.WaitForText("MessageText", "Build");
        ui.Type("BuildBox", "26.1-TEST");
        ui.Click("StartButton");
        ui.WaitForText("StatusText", "Aufnahme läuft");
        AddStep(ui, "Eins", 1);
        AddStep(ui, "Zwei", 2);
        AddStep(ui, "Drei", 3);
        ui.Click("StopButton");
        ui.WaitForText("StatusText", "Abgeschlossen");

        Assert.Equal(("medical-office", "26.1-TEST"), (Stored.ProfileId, Stored.Build));
        Assert.Equal(["Eins", "Zwei", "Drei"], Stored.Entries.Select(e => e.Text));
        Assert.Empty(Images());
    }

    private App StartRecorder(int profile)
    {
        var recorder = new App("ReleaseScout.Recorder", data);
        recorder.Window.SelectItem("ProfileBox", profile);
        return recorder;
    }

    private void AddStep(AutomationElement ui, string text, int expected)
    {
        ui.Type("EntryBox", text);
        ui.Click("StepButton");
        WaitForEntries(expected);
        // Erst nach Abschluss der Bildaufnahme ist die Eingabe wieder frei.
        Desktop.WaitUntil(() => ui.Find("StepButton").Current.IsEnabled && Displayed(ui) == expected, "Eintrag angezeigt");
    }

    private static int Displayed(AutomationElement ui) => ui.Find("EntryList")
        .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
        .Cast<AutomationElement>()
        .Count(e => e.Current.Name.Contains(" · ", StringComparison.Ordinal));

    private void WaitForEntries(int count) => Desktop.WaitUntil(() => Stored.Entries.Count == count, $"{count} Einträge");

    private static void Toggle(AutomationElement ui, string id) =>
        ((TogglePattern)ui.Find(id).GetCurrentPattern(TogglePattern.Pattern)).Toggle();

    private string[] Images() => Directory.GetFiles(data, "*.png", SearchOption.AllDirectories);

    private static void KeepWindow(string name, App app)
    {
        var profile = App.TestAppProfile with
        {
            Capture = App.TestAppProfile.Capture with
            {
                ProcessNames = ["ReleaseScout.Recorder"],
                WindowTitlePattern = "Rekorder",
                TestContextPattern = "Rekorder",
            },
        };
        var result = new PrintWindowCapture().Capture(profile, WindowBinding.For(app.Snapshot()));
        Assert.Null(result.Failure);
        Desktop.Keep(name, result.Png!);
    }
}
