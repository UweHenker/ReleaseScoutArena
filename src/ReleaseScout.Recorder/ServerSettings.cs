using Microsoft.Win32;

namespace ReleaseScout.Recorder;

/// <summary>
/// Adresse des Intranet-Dienstes. Die IT setzt sie unter HKLM, damit die Windows-Anmeldung nur an den
/// freigegebenen Dienst geht. Die Umgebungsvariable dient Entwicklung und Tests.
/// </summary>
internal static class ServerSettings
{
    public static string? Address =>
        Environment.GetEnvironmentVariable("RELEASESCOUT_SERVER") is { Length: > 0 } configured
            ? configured
            : Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\ReleaseScoutArena", "ServerUrl", null) as string;
}
