using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages.Reports;

public sealed class DetailModel(ScoutDb db, TimeProvider time, TriageService triage) : ScoutPage(db, time)
{
    private const int MaxCandidates = 200;

    public Report Report { get; private set; } = null!;

    public IReadOnlySet<Guid> Images { get; private set; } = new HashSet<Guid>();

    public IReadOnlyList<PointEntry> Bookings { get; private set; } = [];

    public IReadOnlyList<Report> MainCandidates { get; private set; } = [];

    public bool CanAnswer => Report.Status == ReportStatus.Question && Report.ParticipantId == User.ParticipantId();

    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        var report = await Db.Reports.AsNoTracking().AsSplitQuery().VisibleTo(User)
            .Include(r => r.Participant).Include(r => r.ReleaseBuild).Include(r => r.Profile).Include(r => r.DuplicateOf)
            .Include(r => r.Entries.OrderBy(e => e.Number))
            .Include(r => r.Events.OrderBy(e => e.AtUtc)).ThenInclude(e => e.Participant)
            .SingleOrDefaultAsync(r => r.Id == id);
        if (report is null)
            return NotFound();
        Report = report;
        Images = await Db.Images.Where(i => i.ReportId == id).Select(i => i.EntryId).ToHashSetAsync();
        Bookings = await Db.Points.AsNoTracking().Where(p => p.ReportId == id).OrderBy(p => p.Id).ToListAsync();
        if (User.IsQa())
        {
            MainCandidates = await Db.Reports.AsNoTracking()
                .Where(r => r.Id != id && r.ReleaseBuild!.ProductId == report.ReleaseBuild!.ProductId
                    && r.Status != ReportStatus.Duplicate && r.Status != ReportStatus.Rejected)
                .OrderByDescending(r => r.ReceivedAtUtc).Take(MaxCandidates).ToListAsync();
        }

        return Page();
    }

    public Task<IActionResult> OnPostConfirmAsync(Guid id, Guid operationId, int version, string? text) =>
        DecideAsync(id, () => triage.ConfirmAsync(Action(id, operationId, version, text)), "Der Fund ist bestätigt, die Punkte sind gebucht.");

    public Task<IActionResult> OnPostRejectAsync(Guid id, Guid operationId, int version, string? text) =>
        DecideAsync(id, () => triage.RejectAsync(Action(id, operationId, version, text)), "Der Fund ist verworfen.");

    public Task<IActionResult> OnPostDuplicateAsync(Guid id, Guid operationId, int version, Guid mainId) =>
        DecideAsync(id, () => triage.MarkDuplicateAsync(Action(id, operationId, version, null), mainId), "Die Meldung ist als Duplikat verknüpft.");

    public Task<IActionResult> OnPostQuestionAsync(Guid id, Guid operationId, int version, string? text) =>
        DecideAsync(id, () => triage.AskAsync(Action(id, operationId, version, text)), "Die Rückfrage ist gestellt.");

    public Task<IActionResult> OnPostRevokeAsync(Guid id, Guid operationId, int version, string? text) =>
        DecideAsync(id, () => triage.RevokeAsync(Action(id, operationId, version, text)), "Die Entscheidung ist zurückgenommen.");

    public async Task<IActionResult> OnPostAnswerAsync(Guid id, Guid operationId, int version, string? text)
    {
        if (!await Db.Reports.VisibleTo(User).AnyAsync(r => r.Id == id))
            return NotFound();
        await TryAsync(() => triage.AnswerAsync(Action(id, operationId, version, text)), "Die Antwort ist bei der QS.");
        return RedirectToPage(new { id });
    }

    private async Task<IActionResult> DecideAsync(Guid id, Func<Task> action, string success)
    {
        if (!User.IsQa())
            return Forbid();
        await TryAsync(action, success);
        return RedirectToPage(new { id });
    }

    private TriageAction Action(Guid id, Guid operationId, int version, string? text) =>
        new(operationId, id, version, User.ParticipantId(), text);
}
