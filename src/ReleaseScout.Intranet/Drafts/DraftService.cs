using System.Text.Json;
using ReleaseScout.Core;

namespace ReleaseScout.Intranet.Drafts;

public sealed record ModelStatement(string Text, IReadOnlyList<string> Evidence);

public sealed record ModelStep(string Id, string Text);

/// <summary>Vertrag für die Modellantwort. Fehlende oder zusätzliche Felder machen sie ungültig.</summary>
public sealed record ModelOutput
{
    public required ModelStatement? Title { get; init; }
    public required ModelStatement? Preconditions { get; init; }
    public required IReadOnlyList<ModelStep> Steps { get; init; }
    public required ModelStatement? Expected { get; init; }
    public required ModelStatement? Actual { get; init; }
    public required IReadOnlyList<string> OpenQuestions { get; init; }
}

/// <summary>Reicht nur freigegebene Eingaben an das Modell weiter und prüft jede Antwort.</summary>
public sealed class DraftService(IDraftModel model, DraftOptions options)
{
    private const int MaxQuestions = 10;
    private const int MaxQuestionLength = 300;

    public async Task<ReportDraft> CreateAsync(DraftRequest request, CancellationToken cancellation)
    {
        // Kurze Verweise statt GUIDs, damit das Modell sie zuverlässig wiedergibt.
        var ids = request.Notes.Select((n, i) => (Key: $"S{i + 1}", n.Id)).ToDictionary(x => x.Key, x => x.Id);
        var input = new ModelInput(
            options.IncludeApplication ? request.Application : null,
            options.IncludeEnvironment ? request.Environment : null,
            options.IncludeBuild ? request.Build : null,
            [.. request.Notes.Select((n, i) => new ModelNote($"S{i + 1}", n.Kind, n.Text))]);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        string answer;
        try
        {
            answer = await model.CompleteAsync(input, timeout.Token);
        }
        catch (OperationCanceledException ex) when (!cancellation.IsCancellationRequested)
        {
            throw new DraftUnavailableException("Das KI-Modell hat nicht rechtzeitig geantwortet.", ex);
        }

        return Check(Parse(answer), request, ids);
    }

    private static ModelOutput Parse(string answer)
    {
        try
        {
            var output = JsonSerializer.Deserialize<ModelOutput>(answer, JsonDefaults.Options);
            return output is not null && output.Steps.All(s => s is not null)
                ? output
                : throw new JsonException("Leere Antwort.");
        }
        catch (JsonException ex)
        {
            throw new DraftUnavailableException("Die Antwort des KI-Modells entspricht nicht dem vereinbarten Format.", ex);
        }
    }

    private static ReportDraft Check(ModelOutput output, DraftRequest request, Dictionary<string, Guid> ids)
    {
        var questions = output.OpenQuestions
            .Where(q => !string.IsNullOrWhiteSpace(q) && q.Length <= MaxQuestionLength)
            .Select(q => q.Trim()).Take(MaxQuestions).ToList();

        return new()
        {
            Application = request.Application,
            Environment = request.Environment,
            Build = request.Build,
            Title = Supported(output.Title, "Titel", ReportPackage.MaxTitleLength),
            Preconditions = Supported(output.Preconditions, "Voraussetzungen", ReportPackage.MaxTextLength),
            // Reihenfolge und Zuordnung kommen aus der Aufnahme. Unbekannte und doppelte Verweise entfallen.
            Steps = [.. output.Steps
                .Where(s => ids.ContainsKey(s.Id) && !string.IsNullOrWhiteSpace(s.Text) && s.Text.Length <= ReportPackage.MaxTextLength)
                .DistinctBy(s => s.Id)
                .Select(s => new DraftStep(ids[s.Id], s.Text.Trim()))
                .OrderBy(s => request.Notes.Select(n => n.Id).ToList().IndexOf(s.StepId))],
            Expected = Supported(output.Expected, "Soll", ReportPackage.MaxTextLength),
            Actual = Supported(output.Actual, "Ist", ReportPackage.MaxTextLength),
            OpenQuestions = questions,
        };

        string? Supported(ModelStatement? statement, string field, int maximum)
        {
            if (statement is not null && !string.IsNullOrWhiteSpace(statement.Text) && statement.Text.Length <= maximum
                && statement.Evidence.Any(id => id is not null && ids.ContainsKey(id)))
                return statement.Text.Trim();
            questions.Add($"{field}: Angabe fehlt in den Notizen.");
            return null;
        }
    }
}
