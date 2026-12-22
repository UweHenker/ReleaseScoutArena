using static ReleaseScout.Windows.NativeMethods;

namespace ReleaseScout.Windows;

public static class DesktopInfo
{
    public static bool IsRemoteSession => GetSystemMetrics(SmRemoteSession) != 0;

    public static uint DpiOf(nint window) => GetDpiForWindow(window);
}
