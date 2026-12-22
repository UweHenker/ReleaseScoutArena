namespace ReleaseScout.Core;

/// <summary>Momentaufnahme eines Hauptfensters. Der Titel kann vertraulich sein und wird nie gespeichert.</summary>
public sealed record WindowSnapshot(
    nint Handle,
    int ProcessId,
    DateTime ProcessStartUtc,
    string ProcessName,
    string Title,
    string? FileVersion);

/// <summary>
/// Bindung einer Session an genau ein Fenster eines Prozesses. Handles und Prozess-IDs vergibt Windows
/// neu, daher gehört die Startzeit des Prozesses zur Identität.
/// </summary>
public sealed record WindowBinding(nint Handle, int ProcessId, DateTime ProcessStartUtc)
{
    public static WindowBinding For(WindowSnapshot window) =>
        new(window.Handle, window.ProcessId, window.ProcessStartUtc);

    public bool IsSameWindow(WindowSnapshot window) => this == For(window);
}

public static class WindowGuard
{
    /// <summary>Liefert den Ablehnungsgrund oder null, wenn das Fenster zum Profil passt.</summary>
    public static string? Reject(ApplicationProfile profile, WindowSnapshot? window)
    {
        var rules = profile.Capture;
        if (!rules.Enabled)
            return "Für dieses Profil ist keine Fensteraufnahme freigegeben.";
        if (window is null)
            return "Das Testfenster ist nicht mehr vorhanden.";
        if (!rules.ProcessNames.Contains(window.ProcessName, StringComparer.OrdinalIgnoreCase))
            return "Das Fenster gehört zu keinem freigegebenen Prozess.";
        if (!CaptureRules.Matches(rules.WindowTitlePattern!, window.Title))
            return "Das Fenster ist im Profil nicht freigegeben.";
        if (!CaptureRules.Matches(rules.TestContextPattern!, window.Title))
            return "Die Testumgebung ist am Fenster nicht nachgewiesen.";
        return null;
    }

    public static string? Reject(ApplicationProfile profile, WindowBinding binding, WindowSnapshot? window)
    {
        if (window is not null && !binding.IsSameWindow(window))
            return "Der Fensterbezug ist veraltet. Bitte das Testfenster neu wählen.";
        return Reject(profile, window);
    }
}
