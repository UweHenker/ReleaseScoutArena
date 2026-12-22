using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using ReleaseScout.Core;

namespace ReleaseScout.Recorder;

/// <summary>Auswahl eines Testfensters. Ohne <see cref="Window"/> entsteht eine reine Textsitzung.</summary>
internal sealed record WindowItem(string Label, WindowSnapshot? Window);

internal sealed record SessionItem(StoredSession Session, string Label)
{
    public static SessionItem From(StoredSession session)
    {
        if (session.InUse)
            return new(session, "In einem anderen Rekorder geöffnet");
        if (session.Document is not { } document)
            return new(session, $"Nicht lesbar ({session.Id})");

        var notes = new List<string> { $"Einträge: {document.Entries.Count}" };
        if (document.Interruptions.Count > 0)
            notes.Add($"{document.Interruptions.Count}× unterbrochen");
        if (session.MissingImages > 0)
            notes.Add($"fehlende Bilder: {session.MissingImages}");
        var state = session.Submitted ? "Eingereicht"
            : document.Status == SessionStatus.Completed ? "Abgeschlossen" : "Unvollständig";
        return new(session,
            $"{state} · {document.StartedAt.ToLocalTime():dd.MM.yyyy HH:mm} · {document.ApplicationName} · {string.Join(", ", notes)}");
    }
}

internal sealed record EntryItem(Guid Id, string Heading, string Text, BitmapSource? Image, string? ImageNote)
{
    public Visibility ImageVisibility => Image is null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility NoteVisibility => ImageNote is null ? Visibility.Collapsed : Visibility.Visible;

    public static EntryItem From(SessionEntry entry, string? imagePath)
    {
        var heading = $"{entry.Number}. {(entry.Kind == EntryKind.Finding ? "Fund" : "Schritt")} · {entry.At.ToLocalTime():HH:mm:ss}";
        try
        {
            return new(entry.Id, heading, entry.Text, imagePath is null ? null : LoadImage(imagePath), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            return new(entry.Id, heading, entry.Text, null, "Das Bild zu diesem Eintrag fehlt oder ist nicht lesbar.");
        }
    }

    private static BitmapImage LoadImage(string path)
    {
        // Vollständig laden, damit die Datei anschließend gelöscht werden kann.
        using var stream = File.OpenRead(path);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
