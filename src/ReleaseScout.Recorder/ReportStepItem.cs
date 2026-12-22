using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media.Imaging;
using ReleaseScout.Core;

namespace ReleaseScout.Recorder;

/// <summary>Bearbeitbarer Eintrag der Meldungsvorschau.</summary>
internal sealed class ReportStepItem(EntryItem entry, ReportSelection selection) : INotifyPropertyChanged
{
    private bool include = selection.Include;
    private bool includeImage = selection.IncludeImage && entry.Image is not null;
    private string text = selection.Text;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Heading => entry.Heading;

    public BitmapSource? Image => entry.Image;

    public Visibility ImageVisibility => entry.ImageVisibility;

    public string? ImageNote => entry.ImageNote;

    public Visibility NoteVisibility => entry.NoteVisibility;

    public bool Include
    {
        get => include;
        set => Set(ref include, value);
    }

    public bool IncludeImage
    {
        get => includeImage;
        set => Set(ref includeImage, value);
    }

    public string Text
    {
        get => text;
        set => Set(ref text, value);
    }

    public ReportSelection ToSelection() => new()
    {
        EntryId = entry.Id,
        Text = Text,
        Include = Include,
        IncludeImage = IncludeImage,
    };

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        field = value;
        PropertyChanged?.Invoke(this, new(name));
    }
}
