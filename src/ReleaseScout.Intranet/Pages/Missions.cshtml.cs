using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages;

public sealed class MissionsModel(ScoutDb db, TimeProvider time) : ScoutPage(db, time)
{
    public IReadOnlyList<Mission> Missions { get; private set; } = [];

    public async Task OnGetAsync() =>
        Missions = await Db.Missions.AsNoTracking().Include(m => m.ReleaseBuild)
            .Where(m => m.IsOpen && m.ReleaseBuild!.IsOpen).OrderByDescending(m => m.Id).ToListAsync();
}
