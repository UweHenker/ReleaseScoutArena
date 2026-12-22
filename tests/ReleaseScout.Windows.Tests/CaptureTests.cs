using System.Windows.Automation;
using ReleaseScout.Core;
using ReleaseScout.TestApp;

namespace ReleaseScout.Windows.Tests;

public sealed class CaptureTests
{
    private readonly PrintWindowCapture capture = new();

    [Fact]
    public void Hauptfenster_wird_ohne_verdeckendes_Fremdfenster_aufgenommen()
    {
        using var app = App.StartTestApp();
        using var foreign = new CoveringWindow();

        var result = capture.Capture(App.TestAppProfile, WindowBinding.For(app.Snapshot()));

        Assert.Null(result.Failure);
        Desktop.Keep("testapp-hauptfenster", result.Png!);
        Assert.True(Desktop.Decode(result.Png!).PixelWidth > 300);
        Assert.Equal(0, Desktop.CountPixels(result.Png!, CoveringWindow.Color));
    }

    [Fact]
    public void Offener_Dialog_wird_statt_des_Hauptfensters_aufgenommen()
    {
        using var app = App.StartTestApp();
        var binding = WindowBinding.For(app.Snapshot());
        var main = Desktop.Decode(capture.Capture(App.TestAppProfile, binding).Png!);
        app.Window.Click("EditButton");
        app.Window.Find("SaveButton");

        var result = capture.Capture(App.TestAppProfile, binding);

        Assert.Null(result.Failure);
        Desktop.Keep("testapp-dialog", result.Png!);
        Assert.True(Desktop.Decode(result.Png!).PixelWidth < main.PixelWidth);

        var withoutDialogs = App.TestAppProfile with { Capture = App.TestAppProfile.Capture with { AllowOwnedDialogs = false } };
        Assert.Equal(main.PixelWidth, Desktop.Decode(capture.Capture(withoutDialogs, binding).Png!).PixelWidth);
    }

    [Fact]
    public void Minimiertes_Fenster_wird_abgelehnt()
    {
        using var app = App.StartTestApp();
        Desktop.Minimize(app.Handle);

        var result = capture.Capture(App.TestAppProfile, WindowBinding.For(app.Snapshot()));

        Assert.Equal("Das Testfenster ist minimiert.", result.Failure);
        Assert.Null(result.Png);
    }

    [Fact]
    public void Fremdes_Fenster_und_beendeter_Prozess_werden_abgelehnt()
    {
        WindowBinding binding;
        using (var app = App.StartTestApp())
        {
            binding = WindowBinding.For(app.Snapshot());
            Assert.Equal(app.Handle, Assert.Single(WindowFinder.FindAllowed(App.TestAppProfile)).Handle);

            var other = App.TestAppProfile with { Capture = App.TestAppProfile.Capture with { ProcessNames = ["Andere"] } };
            Assert.Empty(WindowFinder.FindAllowed(other));
            Assert.NotNull(capture.Capture(other, binding).Failure);
        }

        using var restarted = App.StartTestApp();
        Assert.NotNull(capture.Capture(App.TestAppProfile, binding).Failure);
        Assert.NotNull(capture.Capture(App.TestAppProfile, binding with { Handle = restarted.Handle }).Failure);
    }

    [Fact]
    public void UI_Automation_meldet_Schaltflaeche_und_Dialog()
    {
        using var app = App.StartTestApp();
        Assert.True(AutomationProbe.CountControls(app.Handle)["Button"] > 0);
        using var probe = new AutomationProbe(app.Handle);

        app.Window.Click("EditButton");
        // Windows meldet verzögert. Ein schon geschlossener Dialog lässt sich nicht mehr zuordnen.
        Desktop.WaitUntil(() => probe.Observations.Any(o => o.Event.Contains("WindowOpened")), "Ereignis Dialog");
        app.Window.Click("SaveButton");

        Desktop.WaitUntil(() => probe.Observations.Any(o => o.AutomationId == "EditButton"), "Ereignis EditButton");
    }

    [Fact]
    public void Beispielablauf_enthaelt_den_dokumentierten_Fehler()
    {
        var appointment = new Appointment("Testperson", new(2030, 1, 7), 45);

        Assert.Equal(60, appointment.ChangeTo(appointment.Day, 60).Minutes);
        Assert.Equal(15, appointment.ChangeTo(appointment.Day.AddDays(1), 45).Minutes);
    }
}
