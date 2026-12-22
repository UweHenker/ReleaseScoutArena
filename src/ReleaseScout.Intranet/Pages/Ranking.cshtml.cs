using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages;

/// <summary>Zeigt nur Namen und Summen, keine Meldungstexte oder Bilder. Auch für den Teamraum gedacht.</summary>
public sealed class RankingModel(ScoutDb db, TimeProvider time, PointService points) : ScoutPage(db, time)
{
    public const int RefreshSeconds = 30;

    public string ApplicationName { get; private set; } = "";

    public Quarter Quarter { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public int OpenReports { get; private set; }

    public int ConfirmedReports { get; private set; }

    public IReadOnlyList<RankingRow> Rows { get; private set; } = [];

    public async Task OnGetAsync(string? product, string? quarter)
    {
        // Ohne Auswahl folgt die Anzeige im Teamraum automatisch dem laufenden Quartal.
        Quarter = Data.Quarter.TryParse(quarter, out var parsed) ? parsed : Data.Quarter.Current(Time);
        UpdatedAt = Time.GetLocalNow();
        await LoadFiltersAsync(product, Quarter);
        if ((Products.FirstOrDefault(p => p.Value == product) ?? Products.FirstOrDefault()) is not { } selected)
            return;
        product = selected.Value;
        ApplicationName = selected.Text;
        Rows = await points.RankingAsync(product, Quarter);
        var reports = Db.Reports.Where(r => r.ReleaseBuild!.ProductId == product && r.Quarter == Quarter);
        OpenReports = await reports.CountAsync(r => r.Status == ReportStatus.Open || r.Status == ReportStatus.Question);
        ConfirmedReports = await reports.CountAsync(r => r.Status == ReportStatus.Confirmed);
    }
}
