using System.Text.RegularExpressions;

namespace ReleaseScout.Core;

public enum BuildSource
{
    /// <summary>Der Support trägt den Build beim Start von Hand ein.</summary>
    Manual,

    /// <summary>Der Build wird aus der Dateiversion des gebundenen Prozesses gelesen.</summary>
    FileVersion,
}

/// <summary>Versionierter Vertrag zwischen Rekorder und getesteter Anwendung (docs/profilformat.md).</summary>
public sealed record ApplicationProfile
{
    public const int SupportedSchemaVersion = 1;

    public required int SchemaVersion { get; init; }
    public required string Id { get; init; }
    public required int Version { get; init; }
    public required string ProductId { get; init; }
    public required string DisplayName { get; init; }

    /// <summary>Bezeichnung der freigegebenen Testumgebung.</summary>
    public required string Environment { get; init; }

    public required BuildSource BuildSource { get; init; }
    public required CaptureRules Capture { get; init; }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (SchemaVersion != SupportedSchemaVersion)
            errors.Add($"schemaVersion {SchemaVersion} wird nicht unterstützt (erwartet: {SupportedSchemaVersion}).");
        if (!Regex.IsMatch(Id, @"\A[a-z0-9][a-z0-9-]*\z"))
            errors.Add("id darf nur Kleinbuchstaben, Ziffern und Bindestriche enthalten.");
        if (Version < 1)
            errors.Add("version muss mindestens 1 sein.");
        if (string.IsNullOrWhiteSpace(ProductId))
            errors.Add("productId fehlt.");
        if (string.IsNullOrWhiteSpace(DisplayName))
            errors.Add("displayName fehlt.");
        if (string.IsNullOrWhiteSpace(Environment))
            errors.Add("environment fehlt.");

        if (Capture.Enabled)
        {
            if (Capture.ProcessNames.Count == 0 || Capture.ProcessNames.Any(string.IsNullOrWhiteSpace))
                errors.Add("capture.processNames muss bei aktiver Aufnahme gefüllt sein.");
            ValidatePattern(Capture.WindowTitlePattern, "capture.windowTitlePattern", errors);
            ValidatePattern(Capture.TestContextPattern, "capture.testContextPattern", errors);
        }
        else if (BuildSource == BuildSource.FileVersion)
        {
            errors.Add("buildSource fileVersion setzt eine aktive Aufnahme voraus.");
        }

        return errors;
    }

    private static void ValidatePattern(string? pattern, string field, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            errors.Add($"{field} muss bei aktiver Aufnahme gefüllt sein.");
            return;
        }

        try
        {
            // Ein Muster, das den leeren Titel akzeptiert, akzeptiert jedes Fenster.
            if (CaptureRules.Matches(pattern, ""))
                errors.Add($"{field} ist zu weit gefasst und trifft auch einen leeren Titel.");
        }
        catch (ArgumentException)
        {
            errors.Add($"{field} ist kein gültiger regulärer Ausdruck.");
        }
    }
}

public sealed record CaptureRules
{
    public required bool Enabled { get; init; }

    /// <summary>Hinweis für den Support, etwa warum die Aufnahme noch gesperrt ist.</summary>
    public string? Note { get; init; }

    /// <summary>Erlaubte Prozessnamen ohne „.exe“.</summary>
    public IReadOnlyList<string> ProcessNames { get; init; } = [];

    /// <summary>Regulärer Ausdruck für das freigegebene Hauptfenster.</summary>
    public string? WindowTitlePattern { get; init; }

    /// <summary>Regulärer Ausdruck, der im Fenstertitel die Testumgebung nachweist.</summary>
    public string? TestContextPattern { get; init; }

    /// <summary>Erlaubt statt des Hauptfensters dessen gerade geöffneten Dialog.</summary>
    public bool AllowOwnedDialogs { get; init; }

    internal static bool Matches(string pattern, string title)
    {
        try
        {
            return Regex.IsMatch(title, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
