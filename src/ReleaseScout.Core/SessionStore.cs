using System.Text.Json;

namespace ReleaseScout.Core;

/// <summary>Eintrag der Sitzungsliste. <see cref="Document"/> ist null, wenn die Datei nicht lesbar ist.</summary>
public sealed record StoredSession(Guid Id, SessionDocument? Document, bool InUse, int MissingImages, bool Submitted);

/// <summary>
/// Legt je Session einen Ordner mit session.json und Bildern an. Dateien werden erst vollständig
/// geschrieben und dann umbenannt, damit ein Abbruch keinen halben Stand hinterlässt.
/// </summary>
public sealed class SessionStore(string root)
{
    private const string DocumentName = "session.json";
    private const string ReportName = "report.json";
    private const string LockName = "session.lock";
    private const string ImagesName = "images";

    public string Root { get; } = root;

    public string ImagePath(Guid id, string image) => Path.Combine(ImagesDirectory(id), Path.GetFileName(image));

    /// <summary>Sperrt die Session für diesen Prozess. Windows gibt die Sperre auch bei Absturz frei.</summary>
    internal FileStream Lock(Guid id)
    {
        Directory.CreateDirectory(ImagesDirectory(id));
        return new FileStream(Path.Combine(SessionDirectory(id), LockName), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }

    internal void Save(SessionDocument document) =>
        WriteAtomically(Path.Combine(SessionDirectory(document.Id), DocumentName),
            JsonSerializer.SerializeToUtf8Bytes(document, JsonDefaults.Options));

    internal void Save(Guid id, ReportDocument report) =>
        WriteAtomically(Path.Combine(SessionDirectory(id), ReportName),
            JsonSerializer.SerializeToUtf8Bytes(report, JsonDefaults.Options));

    internal ReportDocument? LoadReport(Guid id)
    {
        var path = Path.Combine(SessionDirectory(id), ReportName);
        return File.Exists(path) ? Read<ReportDocument>(path) : null;
    }

    internal byte[] ReadImage(Guid id, string image) => File.ReadAllBytes(ImagePath(id, image));

    internal void SaveImage(Guid id, string image, byte[] png) => WriteAtomically(ImagePath(id, image), png);

    internal void DeleteImage(Guid id, string image) => File.Delete(ImagePath(id, image));

    internal SessionDocument Load(Guid id)
    {
        var document = Read<SessionDocument>(Path.Combine(SessionDirectory(id), DocumentName));
        if (document.Id != id || document.SchemaVersion != SessionDocument.CurrentSchemaVersion)
            throw new JsonException("Die Session passt nicht zum erwarteten Format.");
        return document;
    }

    /// <summary>Entfernt Bilder, auf die nach einem Abbruch kein Schritt verweist.</summary>
    internal void DeleteUnreferencedImages(SessionDocument document)
    {
        var known = document.Entries.Select(e => e.Image).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(ImagesDirectory(document.Id)))
        {
            if (!known.Contains(Path.GetFileName(file)))
                File.Delete(file);
        }
    }

    public IReadOnlyList<StoredSession> List()
    {
        if (!Directory.Exists(Root))
            return [];

        var sessions = new List<StoredSession>();
        foreach (var directory in Directory.EnumerateDirectories(Root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(directory), "D", out var id))
                continue;

            SessionDocument? document = null;
            var missing = 0;
            var submitted = false;
            try
            {
                document = Load(id);
                missing = document.Entries.Count(e => e.Image is not null && !File.Exists(ImagePath(id, e.Image)));
                submitted = LoadReport(id)?.SubmittedAt is not null;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // Unlesbare Sessions bleiben in der Liste, damit der Support sie verwerfen kann.
            }

            sessions.Add(new(id, document, IsInUse(id), missing, submitted));
        }

        return [.. sessions.OrderByDescending(s => s.Document?.StartedAt ?? DateTimeOffset.MinValue)];
    }

    /// <summary>Löscht eine Session samt Bildern. Eine gerade geöffnete Session wird abgelehnt.</summary>
    public void Discard(Guid id)
    {
        Lock(id).Dispose();
        Directory.Delete(SessionDirectory(id), recursive: true);
    }

    private bool IsInUse(Guid id)
    {
        var path = Path.Combine(SessionDirectory(id), LockName);
        if (!File.Exists(path))
            return false;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private string SessionDirectory(Guid id) => Path.Combine(Root, id.ToString("D"));

    private string ImagesDirectory(Guid id) => Path.Combine(SessionDirectory(id), ImagesName);

    private static T Read<T>(string path) where T : class
    {
        // Lesen darf das Ersetzen der Datei durch einen anderen Rekorder nicht blockieren.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<T>(stream, JsonDefaults.Options) ?? throw new JsonException("Die Datei ist leer.");
    }

    private static void WriteAtomically(string path, byte[] content)
    {
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }

        // Virenscanner und parallele Leser halten Dateien unter Windows kurz fest.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 10 && ex is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(20);
            }
        }
    }
}
