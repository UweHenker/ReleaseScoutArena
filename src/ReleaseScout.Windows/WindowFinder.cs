using System.Diagnostics;
using System.IO;
using System.Text;
using ReleaseScout.Core;
using static ReleaseScout.Windows.NativeMethods;

namespace ReleaseScout.Windows;

public static class WindowFinder
{
    /// <summary>Sichtbare Hauptfenster, die zum Profil passen. Andere Fenster werden nicht offengelegt.</summary>
    public static IReadOnlyList<WindowSnapshot> FindAllowed(ApplicationProfile profile) =>
        profile.Capture.Enabled ? [.. FindAll().Where(w => WindowGuard.Reject(profile, w) is null)] : [];

    /// <summary>Alle sichtbaren Hauptfenster. Nur für die Diagnose beim Anlegen eines Profils.</summary>
    public static IReadOnlyList<WindowSnapshot> FindAll()
    {
        var windows = new List<WindowSnapshot>();
        EnumWindows((handle, _) =>
        {
            if (IsWindowVisible(handle) && !IsCloaked(handle) && GetWindow(handle, GwOwner) == 0
                && Inspect(handle) is { Title.Length: > 0 } window)
                windows.Add(window);
            return true;
        }, 0);
        return windows;
    }

    /// <summary>Liest den aktuellen Zustand oder liefert null, wenn das Fenster nicht mehr prüfbar ist.</summary>
    public static WindowSnapshot? Inspect(nint handle)
    {
        if (!IsWindow(handle) || GetWindowThreadProcessId(handle, out var processId) == 0)
            return null;

        var process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (process == 0)
            return null;
        try
        {
            var path = new StringBuilder(32768);
            var length = (uint)path.Capacity;
            if (!GetProcessTimes(process, out var creation, out _, out _, out _)
                || !QueryFullProcessImageName(process, 0, path, ref length))
                return null;

            var file = path.ToString();
            return new(handle, (int)processId, DateTime.FromFileTimeUtc(creation),
                Path.GetFileNameWithoutExtension(file), TitleOf(handle), VersionOf(file));
        }
        finally
        {
            CloseHandle(process);
        }
    }

    internal static string TitleOf(nint handle)
    {
        var title = new StringBuilder(1024);
        _ = GetWindowText(handle, title, title.Capacity);
        return title.ToString();
    }

    private static string? VersionOf(string file)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(file).FileVersion;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsCloaked(nint handle) =>
        DwmGetWindowAttribute(handle, DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0;
}
