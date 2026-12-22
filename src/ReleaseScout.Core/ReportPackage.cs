namespace ReleaseScout.Core;

/// <summary>Schritt oder Fund einer Meldung. <see cref="Id"/> ist die ID des aufgezeichneten Eintrags.</summary>
public sealed record ReportStep
{
    public required Guid Id { get; init; }
    public required int Number { get; init; }
    public required EntryKind Kind { get; init; }
    public required string Text { get; init; }
    public byte[]? Png { get; init; }
}

/// <summary>Meldepaket, wie es der Rekorder sendet. Enthält nur ausgewählte Inhalte.</summary>
public sealed record ReportPackage
{
    public const int CurrentSchemaVersion = 1;
    public const int MaxSteps = 200;
    public const int MaxTitleLength = 200;
    public const int MaxTextLength = 4000;
    public const int MaxImageBytes = 8 * 1024 * 1024;
    public const int MaxTotalImageBytes = 20 * 1024 * 1024;

    /// <summary>Platz für alle Bilder in Base64 und für die Texte.</summary>
    public const int MaxRequestBytes = 32 * 1024 * 1024;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public required int SchemaVersion { get; init; }

    /// <summary>Bleibt bei jeder Wiederholung derselben Einreichung gleich.</summary>
    public required Guid SubmissionId { get; init; }

    public required string ProfileId { get; init; }
    public required int ProfileVersion { get; init; }
    public required string ProductId { get; init; }
    public required string Environment { get; init; }
    public required string Release { get; init; }
    public required string Build { get; init; }
    public required string Title { get; init; }
    public string? Preconditions { get; init; }
    public required IReadOnlyList<ReportStep> Steps { get; init; }
    public required string Expected { get; init; }
    public required string Actual { get; init; }
    public string? OpenQuestions { get; init; }

    /// <summary>Die Aufnahme war mindestens einmal unterbrochen.</summary>
    public bool WasInterrupted { get; init; }

    public IReadOnlyList<string> Validate()
    {
        // JSON kann trotz Typ leere Listenelemente enthalten.
        if (Steps.Any(s => s is null))
            return ["Ein Eintrag ist leer."];
        var errors = new List<string>();
        if (SchemaVersion != CurrentSchemaVersion)
            errors.Add($"Das Meldeformat {SchemaVersion} wird nicht unterstützt.");
        if (SubmissionId == Guid.Empty)
            errors.Add("Die Einreichungs-ID fehlt.");

        Required(ProfileId, "Profil", MaxTitleLength);
        Required(ProductId, "Produkt", MaxTitleLength);
        Required(Environment, "Testumgebung", MaxTitleLength);
        Required(Release, "Release", MaxTitleLength);
        Required(Build, "Build", MaxTitleLength);
        Required(Title, "Titel", MaxTitleLength);
        Required(Expected, "Soll", MaxTextLength);
        Required(Actual, "Ist", MaxTextLength);
        Limited(Preconditions, "Voraussetzungen", MaxTextLength);
        Limited(OpenQuestions, "Offene Fragen", MaxTextLength);

        if (Steps.Count is 0 or > MaxSteps)
            errors.Add($"Eine Meldung braucht 1 bis {MaxSteps} Einträge.");
        if (Steps.Select(s => s.Id).Distinct().Count() != Steps.Count)
            errors.Add("Einträge sind doppelt enthalten.");
        if (Steps.Where((s, i) => s.Number != i + 1).Any())
            errors.Add("Die Reihenfolge der Einträge ist unvollständig.");
        foreach (var step in Steps)
        {
            Required(step.Text, $"Eintrag {step.Number}", MaxTextLength);
            if (step.Png is { } png && (png.Length > MaxImageBytes || !png.AsSpan().StartsWith(PngSignature)))
                errors.Add($"Das Bild zu Eintrag {step.Number} ist kein PNG oder größer als {MaxImageBytes / 1024 / 1024} MB.");
        }

        if (Steps.Sum(s => (long)(s.Png?.Length ?? 0)) > MaxTotalImageBytes)
            errors.Add($"Alle Bilder zusammen dürfen höchstens {MaxTotalImageBytes / 1024 / 1024} MB groß sein.");
        return errors;

        void Required(string value, string field, int maximum)
        {
            if (string.IsNullOrWhiteSpace(value))
                errors.Add($"{field} fehlt.");
            Limited(value, field, maximum);
        }

        void Limited(string? value, string field, int maximum)
        {
            if (value?.Length > maximum)
                errors.Add($"{field} ist länger als {maximum} Zeichen.");
        }
    }
}

public sealed record SubmissionReceipt(Guid SubmissionId, DateTimeOffset ReceivedAt);

public sealed record ReleaseInfo(string Name, string Build);

public sealed record ApiError(string Message);
