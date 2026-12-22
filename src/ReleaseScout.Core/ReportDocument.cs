namespace ReleaseScout.Core;

/// <summary>Auswahl und Wortlaut eines aufgezeichneten Eintrags für die Meldung.</summary>
public sealed record ReportSelection
{
    public required Guid EntryId { get; init; }
    public required string Text { get; init; }
    public required bool Include { get; init; }
    public required bool IncludeImage { get; init; }
}

/// <summary>Lokaler Meldungsentwurf (report.json). Bleibt bis zur bestätigten Einreichung bearbeitbar.</summary>
public sealed record ReportDocument
{
    /// <summary>Wird beim Anlegen vergeben und gespeichert, also vor dem ersten Versand.</summary>
    public required Guid SubmissionId { get; init; }

    public string Title { get; init; } = "";
    public string Preconditions { get; init; } = "";
    public string Expected { get; init; } = "";
    public string Actual { get; init; } = "";
    public string OpenQuestions { get; init; } = "";
    public required IReadOnlyList<ReportSelection> Steps { get; init; }

    /// <summary>Vom Server zugeordnetes Release. Bleibt für Wiederholungen unverändert.</summary>
    public string? Release { get; init; }

    public DateTimeOffset? SubmittedAt { get; init; }

    /// <summary>Einträge sind vorausgewählt, Bilder nicht: Jedes Bild wird bewusst freigegeben.</summary>
    public static ReportDocument For(SessionDocument session) => new()
    {
        SubmissionId = Guid.NewGuid(),
        Steps = [.. session.Entries.Select(e => new ReportSelection
        {
            EntryId = e.Id,
            Text = e.Text,
            Include = true,
            IncludeImage = false,
        })],
    };

    /// <summary>
    /// Übernimmt einen KI-Entwurf. Eigene Eingaben des Supports bleiben erhalten: Gefüllt werden nur leere
    /// Felder, umformuliert nur unveränderte Einträge.
    /// </summary>
    public ReportDocument Apply(ReportDraft draft, SessionDocument session)
    {
        var questions = OpenQuestions.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Concat(draft.OpenQuestions).Distinct();
        return this with
        {
            Title = Fill(Title, draft.Title),
            Preconditions = Fill(Preconditions, draft.Preconditions),
            Expected = Fill(Expected, draft.Expected),
            Actual = Fill(Actual, draft.Actual),
            OpenQuestions = string.Join(System.Environment.NewLine, questions),
            Steps = [.. Steps.Select(s =>
                draft.Steps.FirstOrDefault(d => d.StepId == s.EntryId) is { } reworded
                && session.Entries.Any(e => e.Id == s.EntryId && e.Text == s.Text)
                    ? s with { Text = reworded.Text }
                    : s)],
        };

        static string Fill(string current, string? proposed) =>
            string.IsNullOrWhiteSpace(current) ? proposed ?? "" : current;
    }

    /// <summary>Stellt ausschließlich ausgewählte Inhalte zusammen.</summary>
    public ReportPackage ToPackage(SessionDocument session, Func<string, byte[]> readImage)
    {
        var entries = session.Entries.ToDictionary(e => e.Id);
        return new()
        {
            SchemaVersion = ReportPackage.CurrentSchemaVersion,
            SubmissionId = SubmissionId,
            ProfileId = session.ProfileId,
            ProfileVersion = session.ProfileVersion,
            ProductId = session.ProductId,
            Environment = session.Environment,
            Release = Release ?? "",
            Build = session.Build,
            Title = Title.Trim(),
            Preconditions = Optional(Preconditions),
            Expected = Expected.Trim(),
            Actual = Actual.Trim(),
            OpenQuestions = Optional(OpenQuestions),
            WasInterrupted = session.Interruptions.Count > 0,
            Steps = [.. Steps.Where(s => s.Include).Select((s, i) => new ReportStep
            {
                Id = s.EntryId,
                Number = i + 1,
                Kind = entries[s.EntryId].Kind,
                Text = s.Text.Trim(),
                Png = s.IncludeImage && entries[s.EntryId].Image is { } image ? readImage(image) : null,
            })],
        };

        static string? Optional(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
