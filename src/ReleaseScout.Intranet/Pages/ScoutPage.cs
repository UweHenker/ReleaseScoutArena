using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages;

/// <summary>Gemeinsame Auswahl von Anwendung und Quartal sowie Rückmeldung nach Formularen.</summary>
public abstract class ScoutPage(ScoutDb db, TimeProvider time) : PageModel
{
    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? Problem { get; set; }

    protected ScoutDb Db { get; } = db;

    protected TimeProvider Time { get; } = time;

    public IReadOnlyList<SelectListItem> Products { get; private set; } = [];

    public IReadOnlyList<SelectListItem> Quarters { get; private set; } = [];

    protected async Task LoadFiltersAsync(string? product, Quarter? quarter)
    {
        var profiles = await Db.Profiles.AsNoTracking().OrderBy(p => p.Version).ToListAsync();
        Products = [.. profiles.GroupBy(p => p.ProductId)
            .Select(g => new SelectListItem(g.Last().ApplicationName, g.Key, g.Key == product)).OrderBy(i => i.Text, StringComparer.CurrentCulture)];
        var known = await Db.Reports.Select(r => r.Quarter).Union(Db.Points.Select(p => p.Quarter)).ToListAsync();
        Quarters = [.. known.Append(Quarter.Current(Time)).Distinct().OrderByDescending(q => q.Key)
            .Select(q => new SelectListItem(q.ToString(), q.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), q == quarter))];
    }

    /// <summary>Führt eine Aktion aus und merkt sich Erfolg oder Ablehnung für die nächste Seite.</summary>
    protected async Task TryAsync(Func<Task> action, string success)
    {
        try
        {
            await action();
            Message = success;
        }
        catch (RuleViolationException ex)
        {
            Problem = ex.Message;
        }
    }
}

public static class Display
{
    public static string Text(this ReportStatus status) => status switch
    {
        ReportStatus.Open => "Offen",
        ReportStatus.Question => "Rückfrage",
        ReportStatus.Confirmed => "Bestätigt",
        ReportStatus.Duplicate => "Duplikat",
        _ => "Verworfen",
    };

    public static string Text(this ReportEventKind kind) => kind switch
    {
        ReportEventKind.Question => "Rückfrage",
        ReportEventKind.Answer => "Antwort",
        ReportEventKind.Confirmed => "Bestätigt",
        ReportEventKind.Duplicate => "Als Duplikat verknüpft",
        ReportEventKind.Rejected => "Verworfen",
        _ => "Entscheidung zurückgenommen",
    };

    public static string Local(this DateTime utc) => utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public static string Signed(this int points) => points.ToString("+0;−0;0", System.Globalization.CultureInfo.InvariantCulture);
}
