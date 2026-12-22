using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using ReleaseScout.Core;

namespace ReleaseScout.Recorder;

/// <summary>Vorschau der Meldung. Gesendet wird genau das, was hier ausgewählt ist.</summary>
public partial class ReportWindow
{
    private readonly RecordingSession session;
    private readonly List<ReportStepItem> steps = [];
    private ReportDocument report;
    private bool busy;

    public ReportWindow(RecordingSession session, SessionStore store)
    {
        InitializeComponent();
        this.session = session;
        report = session.OpenReport();
        var document = session.Document;
        foreach (var entry in document.Entries)
        {
            var item = EntryItem.From(entry, entry.Image is null ? null : store.ImagePath(document.Id, entry.Image));
            var step = new ReportStepItem(item, report.Steps.Single(s => s.EntryId == entry.Id));
            step.PropertyChanged += (_, _) => RefreshSelection();
            steps.Add(step);
        }

        StepList.ItemsSource = steps;
        Show(report);
        ReportMessage.Text = report.SubmittedAt is null
            ? "Bitte prüfen. Gesendet werden nur ausgewählte Einträge und Bilder."
            : "Diese Meldung ist bereits eingereicht.";
        Refresh();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (busy)
        {
            e.Cancel = true;
            return;
        }

        if (report.SubmittedAt is not null)
            return;
        try
        {
            session.SaveReport(Read());
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            e.Cancel = MessageBox.Show(this, $"Der Entwurf wurde nicht gespeichert: {ex.Message}\nTrotzdem schließen?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes;
        }
    }

    private async void OnDraft(object sender, RoutedEventArgs e) => await RunAsync("Der KI-Entwurf wird erstellt …", async client =>
    {
        var current = Read();
        session.SaveReport(current);
        report = current;
        var document = session.Document;
        var kinds = document.Entries.ToDictionary(x => x.Id, x => x.Kind);
        var draft = await client.CreateDraftAsync(new()
        {
            Application = document.ApplicationName,
            Environment = document.Environment,
            Build = document.Build,
            Notes = [.. current.Steps.Where(s => s.Include && !string.IsNullOrWhiteSpace(s.Text))
                .Select(s => new DraftNote(s.EntryId, kinds[s.EntryId], s.Text))],
        });
        report = current.Apply(draft, document);
        session.SaveReport(report);
        Show(report);
        return "KI-Entwurf übernommen. Bitte jede Angabe prüfen und offene Fragen klären.";
    });

    private async void OnSubmit(object sender, RoutedEventArgs e) => await RunAsync("Die Meldung wird gesendet …", async client =>
    {
        var (updated, result) = await session.SubmitAsync(Read(), client);
        report = updated;
        return result.Message;
    });

    private async Task RunAsync(string progress, Func<ScoutClient, Task<string>> action)
    {
        if (busy)
            return;
        busy = true;
        ReportMessage.Text = progress;
        Refresh();
        try
        {
            using var client = ScoutClient.Connect(ScoutClient.ParseServer(ServerSettings.Address));
            ReportMessage.Text = await action(client);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            // Eine beim Senden vorab gespeicherte Zuordnung zum Release nicht verlieren.
            if (report.SubmittedAt is null)
                report = Reload() ?? report;
            ReportMessage.Text = ex.Message;
        }
        finally
        {
            busy = false;
            Refresh();
        }
    }

    private ReportDocument? Reload()
    {
        try
        {
            return session.OpenReport();
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return null;
        }
    }

    private void Refresh()
    {
        var editable = !busy && report.SubmittedAt is null;
        ReportForm.IsEnabled = editable;
        SubmitButton.IsEnabled = editable;
        DraftButton.IsEnabled = editable;
        CloseButton.IsEnabled = !busy;
        var document = session.Document;
        ReportInfo.Text = $"{document.ApplicationName} · {document.Environment}\n"
            + $"Release {report.Release ?? "wird beim Senden zugeordnet"} · Build {document.Build}"
            + (document.Interruptions.Count > 0 ? "\nDie Aufnahme war unterbrochen. Das steht auch in der Meldung." : "");
        RefreshSelection();
    }

    private void RefreshSelection() => SelectionText.Text =
        $"Ausgewählt: {steps.Count(s => s.Include)} von {steps.Count} Einträgen, "
        + $"{steps.Count(s => s.Include && s.IncludeImage)} von {steps.Count(s => s.Image is not null)} Bildern.";

    private void Show(ReportDocument source)
    {
        TitleBox.Text = source.Title;
        PreconditionsBox.Text = source.Preconditions;
        ExpectedBox.Text = source.Expected;
        ActualBox.Text = source.Actual;
        QuestionsBox.Text = source.OpenQuestions;
        foreach (var (step, selection) in steps.Zip(source.Steps))
            step.Text = selection.Text;
    }

    private ReportDocument Read() => report with
    {
        Title = TitleBox.Text,
        Preconditions = PreconditionsBox.Text,
        Expected = ExpectedBox.Text,
        Actual = ActualBox.Text,
        OpenQuestions = QuestionsBox.Text,
        Steps = [.. steps.Select(s => s.ToSelection())],
    };

    private static bool IsExpected(Exception ex) =>
        ex is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException;
}
