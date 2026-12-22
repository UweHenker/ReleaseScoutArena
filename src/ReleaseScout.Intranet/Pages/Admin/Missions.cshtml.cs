using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Core;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages.Admin;

/// <summary>Eingabefelder einer neuen oder bestehenden Mission.</summary>
public sealed record MissionForm(Mission? Mission, IReadOnlyList<ReleaseBuild> Releases);

public sealed class MissionsModel(ScoutDb db, TimeProvider time) : ScoutPage(db, time)
{
    public IReadOnlyList<Mission> Missions { get; private set; } = [];

    public IReadOnlyList<ReleaseBuild> Releases { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Missions = await Db.Missions.AsNoTracking().OrderByDescending(m => m.IsOpen).ThenByDescending(m => m.Id).ToListAsync();
        Releases = await Db.Releases.AsNoTracking().OrderByDescending(r => r.IsOpen).ThenByDescending(r => r.Id).ToListAsync();
    }

    public async Task<IActionResult> OnPostSaveAsync(int? id, string? title, string? task, int releaseId, bool isOpen)
    {
        await TryAsync(async () =>
        {
            (title, task) = (title?.Trim(), task?.Trim());
            if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(task)
                || title.Length > ReportPackage.MaxTitleLength || task.Length > ReportPackage.MaxTextLength)
                throw new RuleViolationException("Bitte Titel und Auftrag angeben.");
            if (!await Db.Releases.AnyAsync(r => r.Id == releaseId))
                throw new RuleViolationException("Bitte einen vorhandenen Build wählen.");
            if (id is null)
            {
                Db.Missions.Add(new() { Title = title, Task = task, ReleaseBuildId = releaseId, IsOpen = isOpen });
            }
            else
            {
                var mission = await Db.Missions.FindAsync(id) ?? throw new RuleViolationException("Die Mission ist nicht vorhanden.");
                (mission.Title, mission.Task, mission.ReleaseBuildId, mission.IsOpen) = (title, task, releaseId, isOpen);
            }

            await Db.SaveChangesAsync();
        }, "Die Mission ist gespeichert.");
        return RedirectToPage();
    }
}
