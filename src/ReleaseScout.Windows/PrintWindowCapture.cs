using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReleaseScout.Core;
using static ReleaseScout.Windows.NativeMethods;

namespace ReleaseScout.Windows;

/// <summary>
/// Lässt das Fenster sich selbst zeichnen (PrintWindow). Es wird nie der Bildschirm kopiert, daher können
/// darüberliegende fremde Fenster nicht ins Bild geraten.
/// </summary>
public sealed class PrintWindowCapture : IWindowCapture
{
    public CaptureResult Capture(ApplicationProfile profile, WindowBinding binding)
    {
        if (Check() is { } before)
            return CaptureResult.Failed(before);

        var target = profile.Capture.AllowOwnedDialogs ? ActiveDialogOf(binding) ?? binding.Handle : binding.Handle;
        var result = Print(target);

        // Der Zustand kann sich während der Aufnahme geändert haben, etwa durch einen Prozessneustart.
        return result.Png is not null && Check() is { } after ? CaptureResult.Failed(after) : result;

        string? Check() => WindowGuard.Reject(profile, binding, WindowFinder.Inspect(binding.Handle));
    }

    private static nint? ActiveDialogOf(WindowBinding binding)
    {
        var popup = GetLastActivePopup(binding.Handle);
        if (popup == 0 || popup == binding.Handle || !IsWindowVisible(popup))
            return null;
        _ = GetWindowThreadProcessId(popup, out var processId);
        return processId == binding.ProcessId ? popup : null;
    }

    private static CaptureResult Print(nint window)
    {
        if (!IsWindowVisible(window))
            return CaptureResult.Failed("Das Testfenster ist nicht sichtbar.");
        if (IsIconic(window))
            return CaptureResult.Failed("Das Testfenster ist minimiert.");
        if (IsHungAppWindow(window))
            return CaptureResult.Failed("Die getestete Anwendung reagiert nicht.");
        if (!GetWindowRect(window, out var bounds) || bounds.Width <= 0 || bounds.Height <= 0)
            return CaptureResult.Failed("Die Größe des Testfensters ist nicht lesbar.");

        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, bounds.Width, bounds.Height);
        try
        {
            if (memory == 0 || bitmap == 0)
                return CaptureResult.Failed("Windows stellt keinen Bildspeicher bereit.");
            var previous = SelectObject(memory, bitmap);
            var printed = PrintWindow(window, memory, PwRenderFullContent);
            SelectObject(memory, previous);
            if (!printed)
                return CaptureResult.Failed("Windows konnte das Testfenster nicht aufnehmen.");

            var full = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var image = new FormatConvertedBitmap(new CroppedBitmap(full, VisibleArea(window, bounds)),
                PixelFormats.Bgr24, null, 0);
            return IsSingleColor(image)
                ? CaptureResult.Failed("Das Testfenster liefert nur ein leeres Bild.")
                : CaptureResult.Success(EncodePng(image));
        }
        catch (Exception ex) when (ex is COMException or OutOfMemoryException or ArgumentException)
        {
            return CaptureResult.Failed("Das Bild des Testfensters konnte nicht verarbeitet werden.");
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    /// <summary>Schneidet den unsichtbaren Größenänderungsrand ab, der sonst schwarz erscheint.</summary>
    private static Int32Rect VisibleArea(nint window, NativeRect bounds)
    {
        var all = new Int32Rect(0, 0, bounds.Width, bounds.Height);
        if (DwmGetWindowAttribute(window, DwmwaExtendedFrameBounds, out NativeRect frame, Marshal.SizeOf<NativeRect>()) != 0)
            return all;
        var area = new Int32Rect(frame.Left - bounds.Left, frame.Top - bounds.Top, frame.Width, frame.Height);
        return area.X >= 0 && area.Y >= 0 && area.Width > 0 && area.Height > 0
            && area.X + area.Width <= bounds.Width && area.Y + area.Height <= bounds.Height ? area : all;
    }

    private static bool IsSingleColor(BitmapSource image)
    {
        var stride = image.PixelWidth * 3;
        var pixels = new byte[stride * image.PixelHeight];
        image.CopyPixels(pixels, stride, 0);
        for (var i = 3; i < pixels.Length; i++)
        {
            if (pixels[i] != pixels[i - 3])
                return false;
        }

        return true;
    }

    private static byte[] EncodePng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
