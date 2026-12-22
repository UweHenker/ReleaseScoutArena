using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Core;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages.Admin;

public sealed class ReleasesModel(ScoutDb db, TimeProvider time) : ScoutPage(db, time)
{
    public IReadOnlyList<ReleaseBuild> Releases { get; private set; } = [];

    public async Task OnGetAsync()
    {
        await LoadFiltersAsync(null, null);
        Releases = await Db.Releases.AsNoTracking().OrderByDescending(r => r.IsOpen).ThenByDescending(r => r.Id).ToListAsync();
    }

    public async Task<IActionResult> OnPostAddAsync(string? product, string? name, string? build)
    {
        await TryAsync(async () =>
        {
            (name, build) = (name?.Trim(), build?.Trim());
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(build)
                || name.Length > ReportPackage.MaxTitleLength || build.Length > ReportPackage.MaxTitleLength)
                throw new RuleViolationException("Bitte Release und Build angeben.");
            if (!await Db.Profiles.AnyAsync(p => p.ProductId == product))
                throw new RuleViolationException("Bitte eine freigegebene Anwendung wählen.");
            if (await Db.Releases.AnyAsync(r => r.ProductId == product && r.Build == build))
                throw new RuleViolationException($"Build {build} ist für diese Anwendung bereits angelegt.");
            Db.Releases.Add(new() { ProductId = product!, Name = name, Build = build });
            await Db.SaveChangesAsync();
        }, "Der Build ist angelegt und offen.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(int id, bool open)
    {
        await TryAsync(async () =>
        {
            var release = await Db.Releases.FindAsync(id) ?? throw new RuleViolationException("Der Build ist nicht vorhanden.");
            release.IsOpen = open;
            await Db.SaveChangesAsync();
        }, open ? "Der Build ist offen." : "Der Build ist geschlossen.");
        return RedirectToPage();
    }
}
