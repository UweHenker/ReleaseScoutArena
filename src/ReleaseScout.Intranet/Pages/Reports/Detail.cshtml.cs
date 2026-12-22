using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages.Reports;

public sealed class DetailModel(ScoutDb db) : PageModel
{
    public Report Report { get; private set; } = null!;

    public IReadOnlySet<Guid> Images { get; private set; } = new HashSet<Guid>();

    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        var report = await db.Reports.AsNoTracking().VisibleTo(User)
            .Include(r => r.Participant).Include(r => r.ReleaseBuild).Include(r => r.Profile)
            .Include(r => r.Entries.OrderBy(e => e.Number))
            .SingleOrDefaultAsync(r => r.Id == id);
        if (report is null)
            return NotFound();
        Report = report;
        Images = await db.Images.Where(i => i.ReportId == id).Select(i => i.EntryId).ToHashSetAsync();
        return Page();
    }
}
