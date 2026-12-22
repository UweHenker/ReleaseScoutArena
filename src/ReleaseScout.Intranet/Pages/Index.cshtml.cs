using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages;

public sealed class IndexModel(ScoutDb db) : PageModel
{
    public const int Limit = 200;

    public IReadOnlyList<Report> Reports { get; private set; } = [];

    public async Task OnGetAsync() =>
        Reports = await db.Reports.AsNoTracking().VisibleTo(User)
            .Include(r => r.Participant).Include(r => r.ReleaseBuild).Include(r => r.Profile)
            .OrderByDescending(r => r.ReceivedAtUtc).Take(Limit).ToListAsync();
}
