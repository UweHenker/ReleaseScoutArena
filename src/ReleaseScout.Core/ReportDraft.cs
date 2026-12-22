namespace ReleaseScout.Core;

public sealed record DraftNote(Guid Id, EntryKind Kind, string Text);

/// <summary>Eingabe für den KI-Entwurf: geprüfte Notizen und Metadaten, niemals Bilder.</summary>
public sealed record DraftRequest
{
    public required string Application { get; init; }
    public required string Environment { get; init; }
    public required string Build { get; init; }
    public required IReadOnlyList<DraftNote> Notes { get; init; }

    public IReadOnlyList<string> Validate()
    {
        if (Notes.Any(n => n is null))
            return ["Ein Eintrag ist leer."];
        var errors = new List<string>();
        if (Notes.Count is 0 or > ReportPackage.MaxSteps)
            errors.Add($"Ein Entwurf braucht 1 bis {ReportPackage.MaxSteps} Einträge.");
        if (Notes.Select(n => n.Id).Distinct().Count() != Notes.Count)
            errors.Add("Einträge sind doppelt enthalten.");
        if (Notes.Any(n => string.IsNullOrWhiteSpace(n.Text) || n.Text.Length > ReportPackage.MaxTextLength))
            errors.Add("Ein Eintrag ist leer oder zu lang.");
        if (new[] { Application, Environment, Build }.Any(v => v.Length > ReportPackage.MaxTitleLength))
            errors.Add("Die Metadaten sind zu lang.");
        return errors;
    }
}

public sealed record DraftStep(Guid StepId, string Text);

/// <summary>Geprüfter Entwurf. Null bedeutet: aus den Notizen nicht belegbar, siehe offene Fragen.</summary>
public sealed record ReportDraft
{
    public required string Application { get; init; }
    public required string Environment { get; init; }
    public required string Build { get; init; }
    public required string? Title { get; init; }
    public required string? Preconditions { get; init; }
    public required IReadOnlyList<DraftStep> Steps { get; init; }
    public required string? Expected { get; init; }
    public required string? Actual { get; init; }
    public required IReadOnlyList<string> OpenQuestions { get; init; }
}
