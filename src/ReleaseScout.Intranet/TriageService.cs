using Microsoft.EntityFrameworkCore;
using ReleaseScout.Core;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet;

/// <param name="OperationId">Vom Formular vergeben. Erneutes Senden derselben ID bleibt ohne Wirkung.</param>
/// <param name="Version">Stand der Meldung, auf dem die Entscheidung beruht.</param>
public sealed record TriageAction(Guid OperationId, Guid ReportId, int Version, int ActorId, string? Text);

/// <summary>Entscheidungen der QS. Verlauf, Status und Punktebuchung werden gemeinsam gespeichert.</summary>
public sealed class TriageService(ScoutDb db, TimeProvider time)
{
    public Task ConfirmAsync(TriageAction action) => ApplyAsync(action, ReportEventKind.Confirmed, async report =>
    {
        RequireUndecided(report);
        report.Status = ReportStatus.Confirmed;
        var product = report.ReleaseBuild!.ProductId;
        var points = await db.Rules.Where(r => r.ProductId == product).OrderByDescending(r => r.Id)
            .Select(r => (int?)r.Points).FirstOrDefaultAsync() ?? PointRule.DefaultPoints;
        Book(report, action, points, "Fund bestätigt");
    });

    public Task RejectAsync(TriageAction action) => ApplyAsync(action, ReportEventKind.Rejected, async report =>
    {
        RequireUndecided(report);
        RequireText(action, "Bitte begründen, warum der Fund verworfen wird.");
        await RequireNoDuplicatesAsync(report);
        report.Status = ReportStatus.Rejected;
    });

    public Task MarkDuplicateAsync(TriageAction action, Guid mainId) => ApplyAsync(action, ReportEventKind.Duplicate, async report =>
    {
        RequireUndecided(report);
        await RequireNoDuplicatesAsync(report);
        var main = await db.Reports.Include(r => r.ReleaseBuild).SingleOrDefaultAsync(r => r.Id == mainId);
        if (main is null || main.Id == report.Id || main.ReleaseBuild!.ProductId != report.ReleaseBuild!.ProductId
            || main.Status is ReportStatus.Duplicate or ReportStatus.Rejected)
            throw new RuleViolationException("Bitte einen gültigen Hauptfund derselben Anwendung wählen.");
        // Sichert zu, dass der Hauptfund nicht gleichzeitig selbst zum Duplikat wird.
        main.Version++;
        report.Status = ReportStatus.Duplicate;
        report.DuplicateOfId = main.Id;
    });

    public Task AskAsync(TriageAction action) => ApplyAsync(action, ReportEventKind.Question, report =>
    {
        RequireUndecided(report);
        RequireText(action, "Bitte eine Rückfrage eingeben.");
        report.Status = ReportStatus.Question;
        return Task.CompletedTask;
    });

    public Task AnswerAsync(TriageAction action) => ApplyAsync(action, ReportEventKind.Answer, report =>
    {
        if (report.ParticipantId != action.ActorId)
            throw new RuleViolationException("Nur wer den Fund gemeldet hat, kann die Rückfrage beantworten.");
        if (report.Status != ReportStatus.Question)
            throw new RuleViolationException("Zu dieser Meldung ist keine Rückfrage offen.");
        RequireText(action, "Bitte eine Antwort eingeben.");
        report.Status = ReportStatus.Open;
        return Task.CompletedTask;
    });

    /// <summary>Nimmt eine Entscheidung zurück und gleicht eine Gutschrift durch eine Gegenbuchung aus.</summary>
    public Task RevokeAsync(TriageAction action) => ApplyAsync(action, ReportEventKind.Revoked, async report =>
    {
        if (report.Status is ReportStatus.Open or ReportStatus.Question)
            throw new RuleViolationException("Zu dieser Meldung gibt es keine Entscheidung, die sich zurücknehmen lässt.");
        RequireText(action, "Bitte begründen, warum die Entscheidung zurückgenommen wird.");
        report.Status = ReportStatus.Open;
        report.DuplicateOfId = null;
        var credited = await db.Points.Where(p => p.ReportId == report.Id).SumAsync(p => p.Points);
        if (credited != 0)
            Book(report, action, -credited, $"Bestätigung widerrufen: {action.Text!.Trim()}");
    });

    private async Task ApplyAsync(TriageAction action, ReportEventKind kind, Func<Report, Task> change)
    {
        if (await IsRepeatAsync())
            return;
        if (action.Text?.Length > ReportPackage.MaxTextLength)
            throw new RuleViolationException($"Der Text ist länger als {ReportPackage.MaxTextLength} Zeichen.");

        var report = await db.Reports.Include(r => r.ReleaseBuild).SingleOrDefaultAsync(r => r.Id == action.ReportId)
            ?? throw new RuleViolationException("Die Meldung ist nicht vorhanden.");
        if (report.Version != action.Version)
            throw Changed();
        await change(report);
        report.Version++;
        db.Events.Add(new()
        {
            Id = action.OperationId,
            ReportId = report.Id,
            Kind = kind,
            ParticipantId = action.ActorId,
            AtUtc = time.GetUtcNow().UtcDateTime,
            Text = string.IsNullOrWhiteSpace(action.Text) ? null : action.Text.Trim(),
        });
        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateException ex)
        {
            db.ChangeTracker.Clear();
            if (await IsRepeatAsync())
                return;
            if (ex is DbUpdateConcurrencyException)
                throw Changed();
            throw;
        }

        async Task<bool> IsRepeatAsync()
        {
            if (action.OperationId == Guid.Empty)
                throw new RuleViolationException("Die Vorgangs-ID fehlt. Bitte die Seite neu laden.");
            var earlier = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == action.OperationId);
            if (earlier is not null && (earlier.ReportId != action.ReportId || earlier.Kind != kind || earlier.ParticipantId != action.ActorId))
                throw Changed();
            return earlier is not null;
        }
    }

    private void Book(Report report, TriageAction action, int points, string reason) => db.Points.Add(new()
    {
        OperationId = action.OperationId,
        ParticipantId = report.ParticipantId,
        ProductId = report.ReleaseBuild!.ProductId,
        Quarter = report.Quarter,
        ReportId = report.Id,
        Points = points,
        Reason = reason,
        CreatedById = action.ActorId,
        CreatedAtUtc = time.GetUtcNow().UtcDateTime,
    });

    private static void RequireUndecided(Report report)
    {
        if (report.Status is not (ReportStatus.Open or ReportStatus.Question))
            throw new RuleViolationException("Über diese Meldung ist bereits entschieden.");
    }

    private async Task RequireNoDuplicatesAsync(Report report)
    {
        if (await db.Reports.AnyAsync(r => r.DuplicateOfId == report.Id))
            throw new RuleViolationException("Andere Meldungen verweisen auf diesen Hauptfund. Bitte zuerst deren Entscheidung zurücknehmen.");
    }

    private static void RequireText(TriageAction action, string message)
    {
        if (string.IsNullOrWhiteSpace(action.Text))
            throw new RuleViolationException(message);
    }

    private static RuleViolationException Changed() =>
        new("Die Meldung wurde inzwischen geändert. Bitte den aktuellen Stand prüfen und erneut entscheiden.");
}
