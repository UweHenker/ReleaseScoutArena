using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using ReleaseScout.Core;
using ReleaseScout.Windows;

namespace ReleaseScout.Recorder;

public partial class MainWindow
{
    private readonly SessionStore store = new(DataDirectory());
    private readonly PrintWindowCapture capture = new();
    private readonly ProfileCatalog catalog = ProfileCatalog.Load(Path.Combine(AppContext.BaseDirectory, "profiles"));
    private RecordingSession? session;
    private bool capturing;

    public MainWindow()
    {
        InitializeComponent();
        ProfileBox.ItemsSource = catalog.Profiles;
        ProfileBox.SelectedIndex = catalog.Profiles.Count > 0 ? 0 : -1;
        StartButton.IsEnabled = catalog.Profiles.Count > 0;
        MessageText.Text = string.Join(Environment.NewLine, catalog.Errors);
        ShowStart();
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    private ApplicationProfile? SessionProfile => session?.Document is { } document
        ? catalog.Profiles.FirstOrDefault(p => p.Id == document.ProfileId && p.Version == document.ProfileVersion)
        : null;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel)
            LeaveSession("Der Rekorder wurde geschlossen.");
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        base.OnClosed(e);
    }

    private static string DataDirectory() =>
        Environment.GetEnvironmentVariable("RELEASESCOUT_DATA") is { Length: > 0 } configured
            ? Path.GetFullPath(configured)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ReleaseScoutArena", "sessions");

    // ---- Übersicht

    private void ShowStart()
    {
        SessionView.Visibility = Visibility.Collapsed;
        StartView.Visibility = Visibility.Visible;
        IReadOnlyList<StoredSession> stored = [];
        Try(() => stored = store.List());
        SessionList.ItemsSource = stored.Select(SessionItem.From).ToList();
        var open = stored.Count(s => !s.InUse && s.Document is not { Status: SessionStatus.Completed });
        RecoveryText.Text = open == 0
            ? ""
            : $"Nicht abgeschlossene Aufnahmen: {open}. Zum Fortsetzen öffnen oder verwerfen.";
        OnSessionSelected(this, null);
        RefreshWindows();
    }

    private void OnProfileChanged(object sender, RoutedEventArgs e)
    {
        BuildBox.Clear();
        RefreshWindows();
    }

    private void OnRefreshWindows(object sender, RoutedEventArgs e) => RefreshWindows();

    private void RefreshWindows()
    {
        if (ProfileBox.SelectedItem is not ApplicationProfile profile)
            return;
        ProfileText.Text = profile.Capture.Note is { } note ? $"{profile.Environment}\n{note}" : profile.Environment;
        var items = AllowedWindows(profile);
        items.Add(new("Ohne Fensterbild (nur Text)", null));
        WindowBox.ItemsSource = items;
        WindowBox.SelectedIndex = 0;
    }

    private void OnWindowChanged(object sender, RoutedEventArgs e)
    {
        var build = (ProfileBox.SelectedItem as ApplicationProfile)?.BuildSource == BuildSource.FileVersion
            ? (WindowBox.SelectedItem as WindowItem)?.Window?.FileVersion
            : null;
        if (build is not null)
            BuildBox.Text = build;
        BuildBox.IsReadOnly = build is not null;
    }

    private void OnStart(object sender, RoutedEventArgs e) => Try(() =>
    {
        var profile = (ApplicationProfile)ProfileBox.SelectedItem;
        // Zustand neu lesen: Seit der Auswahl kann das Fenster geschlossen oder gewechselt worden sein.
        WindowSnapshot? window = null;
        if ((WindowBox.SelectedItem as WindowItem)?.Window is { } selected)
        {
            window = WindowFinder.Inspect(selected.Handle);
            if (WindowGuard.Reject(profile, WindowBinding.For(selected), window) is { } reason)
                throw new InvalidOperationException(reason);
        }

        session = RecordingSession.Start(store, profile, window, BuildBox.Text);
        MessageText.Text = "Die Aufnahme läuft. Bilder entstehen nur, wenn Sie einen Eintrag festhalten.";
        ShowSession();
    });

    private void OnSessionSelected(object sender, RoutedEventArgs? e)
    {
        var selected = (SessionList.SelectedItem as SessionItem)?.Session;
        OpenButton.IsEnabled = selected is { InUse: false, Document: not null };
        DiscardButton.IsEnabled = selected is { InUse: false };
    }

    private void OnOpen(object sender, RoutedEventArgs e) => Try(() =>
    {
        session = RecordingSession.Open(store, ((SessionItem)SessionList.SelectedItem).Session.Id);
        MessageText.Text = session.Document.Status == SessionStatus.Interrupted
            ? "Diese Aufnahme wurde unterbrochen. „Fortsetzen“ nimmt weiter auf, „Stopp“ schließt sie ab."
            : "";
        ShowSession();
    });

    private void OnDiscard(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Diese Sitzung mit allen Bildern endgültig löschen?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        if (Try(() => store.Discard(((SessionItem)SessionList.SelectedItem).Session.Id)))
            MessageText.Text = "Die Sitzung wurde gelöscht.";
        ShowStart();
    }

    // ---- Sitzung

    private void ShowSession()
    {
        StartView.Visibility = Visibility.Collapsed;
        SessionView.Visibility = Visibility.Visible;
        EntryBox.Clear();
        RebindBox.ItemsSource = SessionProfile is { } profile ? AllowedWindows(profile) : [];
        ImageCheck.IsChecked = true;
        RefreshSession();
        RefreshEntries();
    }

    private void RefreshSession()
    {
        if (session is null)
            return;
        var document = session.Document;
        var (label, color) = document.Status switch
        {
            SessionStatus.Recording => ("● Aufnahme läuft", "#B42318"),
            SessionStatus.Paused => ("Pausiert", "#475467"),
            SessionStatus.Interrupted => ("Unterbrochen", "#9A3412"),
            _ => ("Abgeschlossen", "#05603A"),
        };
        StatusText.Text = label;
        StatusBanner.Background = (Brush)new BrushConverter().ConvertFromInvariantString(color)!;
        SessionText.Text = $"{document.ApplicationName} · Build {document.Build} · {document.Environment}"
            + (document.Interruptions.Count > 0 ? $"\n{document.Interruptions.Count}× unterbrochen, zuletzt: {document.Interruptions[^1].Reason}" : "");

        var recording = document.Status == SessionStatus.Recording;
        PauseButton.IsEnabled = recording;
        ResumeButton.IsEnabled = document.Status is SessionStatus.Paused or SessionStatus.Interrupted;
        StopButton.IsEnabled = document.Status != SessionStatus.Completed;
        BackButton.IsEnabled = !recording && !capturing;
        ReportButton.IsEnabled = document.Status == SessionStatus.Completed && document.Entries.Count > 0;
        EntryPanel.IsEnabled = recording && !capturing;
        ImageCheck.IsEnabled = session.HasWindow;
        WindowPanel.Visibility = document.Status != SessionStatus.Completed && SessionProfile?.Capture.Enabled == true
            ? Visibility.Visible
            : Visibility.Collapsed;
        WindowLabel.Content = session.HasWindow ? "Testfenster ver_bunden. Anderes Fenster wählen:" : "Kein Testfenster ver_bunden. Fenster wählen:";
    }

    private void RefreshEntries()
    {
        if (session is null)
            return;
        var document = session.Document;
        EntryList.ItemsSource = document.Entries
            .Select(e => EntryItem.From(e, e.Image is null ? null : store.ImagePath(document.Id, e.Image)))
            .ToList();
        EntryScroll.ScrollToEnd();
    }

    private void OnPause(object sender, RoutedEventArgs e) => Change(s => s.Pause(), "Pausiert. Es wird nichts festgehalten.");

    private void OnResume(object sender, RoutedEventArgs e) => Change(s => s.Resume(), "Die Aufnahme läuft wieder.");

    private void OnStop(object sender, RoutedEventArgs e) =>
        Change(s => s.Stop(), "Die Aufnahme ist abgeschlossen und lokal gespeichert. Sie können jetzt die Meldung vorbereiten.");

    private void OnRebindOpened(object? sender, EventArgs e)
    {
        if (SessionProfile is { } profile)
            RebindBox.ItemsSource = AllowedWindows(profile);
    }

    private void OnRebind(object sender, RoutedEventArgs e)
    {
        if (RebindBox.SelectedItem is not WindowItem { Window: { } window } || SessionProfile is not { } profile)
        {
            MessageText.Text = "Bitte zuerst ein geöffnetes Testfenster auswählen.";
            return;
        }

        Change(s =>
        {
            var current = WindowFinder.Inspect(window.Handle);
            if (WindowGuard.Reject(profile, WindowBinding.For(window), current) is { } reason)
                throw new InvalidOperationException(reason);
            s.BindWindow(profile, current!);
        }, "Das Testfenster ist verbunden.");
    }

    private void OnStep(object sender, RoutedEventArgs e) => AddEntry(EntryKind.Step);

    private void OnFinding(object sender, RoutedEventArgs e) => AddEntry(EntryKind.Finding);

    private async void AddEntry(EntryKind kind)
    {
        if (session is not { } current)
            return;
        SessionEntry? entry = null;
        if (!Try(() => entry = current.AddEntry(kind, EntryBox.Text)))
            return;

        EntryBox.Clear();
        MessageText.Text = $"Eintrag {entry!.Number} gespeichert.";
        if (ImageCheck.IsChecked == true && current.HasWindow && SessionProfile is { } profile)
        {
            capturing = true;
            RefreshSession();
            try
            {
                var problem = await Task.Run(() => current.AttachImage(entry.Id, profile, capture));
                if (problem is not null)
                    MessageText.Text = $"Eintrag {entry.Number} ohne Bild gespeichert: {problem}";
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                MessageText.Text = $"Eintrag {entry.Number} ohne Bild gespeichert: {ex.Message}";
            }
            finally
            {
                capturing = false;
            }
        }

        RefreshSession();
        RefreshEntries();
        EntryBox.Focus();
    }

    private void OnRemoveImage(object sender, RoutedEventArgs e)
    {
        var item = (EntryItem)((FrameworkElement)sender).DataContext;
        Change(s => s.RemoveImage(item.Id), "Das Bild wurde gelöscht.");
        RefreshEntries();
    }

    private void OnReport(object sender, RoutedEventArgs e) => Try(() =>
    {
        new ReportWindow(session!, store) { Owner = this }.ShowDialog();
        MessageText.Text = session!.OpenReport().SubmittedAt is { } at
            ? $"Die Meldung wurde am {at.ToLocalTime():dd.MM.yyyy HH:mm} eingereicht."
            : "Der Meldungsentwurf ist lokal gespeichert.";
    });

    private void OnBack(object sender, RoutedEventArgs e)
    {
        MessageText.Text = "";
        LeaveSession("Die Aufnahme wurde vor dem Stopp verlassen.");
        ShowStart();
    }

    private void LeaveSession(string reason)
    {
        if (session is null)
            return;
        Try(() => session.Interrupt(reason));
        session.Dispose();
        session = null;
    }

    // ---- Windows-Ereignisse

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        var reason = e.Reason switch
        {
            SessionSwitchReason.SessionLock => "Windows wurde gesperrt.",
            SessionSwitchReason.ConsoleDisconnect => "Die Windows-Sitzung wurde getrennt.",
            SessionSwitchReason.RemoteDisconnect => "Die Remotedesktop-Sitzung wurde getrennt.",
            SessionSwitchReason.SessionLogoff => "Die Windows-Sitzung wurde beendet.",
            _ => null,
        };
        if (reason is not null)
            InterruptFromSystem(reason);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
            InterruptFromSystem("Windows wurde in den Ruhezustand versetzt.");
    }

    private void InterruptFromSystem(string reason)
    {
        var message = $"{reason} „Fortsetzen“ nimmt die Aufnahme wieder auf.";
        try
        {
            // Sofort anhalten, nicht erst wenn die Oberfläche wieder an der Reihe ist.
            session?.Interrupt(reason);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            message = ex.Message;
        }

        Dispatcher.BeginInvoke(() =>
        {
            RefreshSession();
            if (session?.Document.Status == SessionStatus.Interrupted)
                MessageText.Text = message;
        });
    }

    // ---- Hilfen

    private static List<WindowItem> AllowedWindows(ApplicationProfile profile) =>
        [.. WindowFinder.FindAllowed(profile).Select(w => new WindowItem($"{w.Title} (Prozess {w.ProcessId})", w))];

    private void Change(Action<RecordingSession> action, string success)
    {
        if (session is { } current && Try(() => action(current)))
            MessageText.Text = success;
        RefreshSession();
    }

    private bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            MessageText.Text = ex.Message;
            return false;
        }
    }

    private static bool IsExpected(Exception ex) =>
        ex is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException;
}
