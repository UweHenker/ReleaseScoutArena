using System.Text.Json;

namespace ReleaseScout.Core;

public sealed record ProfileCatalog(IReadOnlyList<ApplicationProfile> Profiles, IReadOnlyList<string> Errors)
{
    /// <summary>Lädt alle <c>*.profile.json</c>. Ein fehlerhaftes Profil blockiert die übrigen nicht.</summary>
    public static ProfileCatalog Load(string directory)
    {
        if (!Directory.Exists(directory))
            return new([], [$"Profilordner nicht gefunden: {directory}"]);

        var profiles = new List<ApplicationProfile>();
        var errors = new List<string>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.profile.json").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            try
            {
                var profile = JsonSerializer.Deserialize<ApplicationProfile>(File.ReadAllText(file), JsonDefaults.Options)
                    ?? throw new JsonException("Datei ist leer.");
                var problems = profile.Validate();
                if (problems.Count > 0)
                    errors.AddRange(problems.Select(p => $"{name}: {p}"));
                else if (profiles.Any(p => p.Id == profile.Id))
                    errors.Add($"{name}: Profil-ID „{profile.Id}“ ist mehrfach vorhanden.");
                else
                    profiles.Add(profile);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                errors.Add($"{name}: {ex.Message}");
            }
        }

        return new(profiles, errors);
    }
}
