using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages;

public sealed class IndexModel(ScoutDb db, TimeProvider time) : ScoutPage(db, time)
{
    public const int Limit = 200;

    public IReadOnlyList<Report> Reports { get; private set; } = [];

    /// <summary>Anzahl je Status für Anwendung und Quartal, unabhängig vom Statusfilter.</summary>
    public IReadOnlyDictionary<ReportStatus, int> Counts { get; private set; } = new Dictionary<ReportStatus, int>();

    public ReportStatus? Status { get; private set; }

    public async Task OnGetAsync(string? product, string? quarter, ReportStatus? status)
    {
        Status = status;
        Quarter? selected = Quarter.TryParse(quarter, out var parsed) ? parsed : null;
        await LoadFiltersAsync(product, selected);

        var reports = Db.Reports.AsNoTracking().VisibleTo(User);
        if (!string.IsNullOrEmpty(product))
            reports = reports.Where(r => r.ReleaseBuild!.ProductId == product);
        if (selected is { } only)
            reports = reports.Where(r => r.Quarter == only);
        Counts = await reports.GroupBy(r => r.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);
        if (status is not null)
            reports = reports.Where(r => r.Status == status);
        Reports = await reports.Include(r => r.Participant).Include(r => r.ReleaseBuild).Include(r => r.Profile)
            .OrderByDescending(r => r.ReceivedAtUtc).Take(Limit).ToListAsync();
    }
}
