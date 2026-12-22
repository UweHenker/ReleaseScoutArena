using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages.Admin;

public sealed class PointsModel(ScoutDb db, TimeProvider time, PointService points) : ScoutPage(db, time)
{
    public string? Product { get; private set; }

    public Quarter Quarter { get; private set; }

    public int CurrentRule { get; private set; }

    public IReadOnlyList<PointRule> Rules { get; private set; } = [];

    public IReadOnlyList<Participant> Participants { get; private set; } = [];

    public IReadOnlyList<LedgerRow> Ledger { get; private set; } = [];

    public async Task OnGetAsync(string? product, string? quarter)
    {
        Quarter = Data.Quarter.TryParse(quarter, out var parsed) ? parsed : Data.Quarter.Current(Time);
        await LoadFiltersAsync(product, Quarter);
        Product = (Products.FirstOrDefault(p => p.Value == product) ?? Products.FirstOrDefault())?.Value;
        if (Product is null)
            return;
        Rules = await Db.Rules.AsNoTracking().Include(r => r.CreatedBy).Where(r => r.ProductId == Product).OrderByDescending(r => r.Id).ToListAsync();
        CurrentRule = Rules.Count > 0 ? Rules[0].Points : PointRule.DefaultPoints;
        Participants = await Db.Participants.AsNoTracking().OrderBy(p => p.DisplayName).ToListAsync();
        Ledger = await points.LedgerAsync(Product, Quarter);
    }

    public async Task<IActionResult> OnPostRuleAsync(string? product, string? quarter, int amount, string? reason)
    {
        await TryAsync(() => points.SetRuleAsync(product ?? "", amount, reason, User.ParticipantId()), "Der Regelwert gilt ab der nächsten Bestätigung.");
        return RedirectToPage(new { product, quarter });
    }

    public async Task<IActionResult> OnPostCorrectAsync(Guid operationId, int participantId, string? product, string? quarter, int amount, string? reason)
    {
        await TryAsync(async () =>
        {
            if (!Data.Quarter.TryParse(quarter, out var selected))
                throw new RuleViolationException("Bitte ein Quartal wählen.");
            await points.CorrectAsync(operationId, participantId, product ?? "", selected, amount, reason, User.ParticipantId());
        }, "Die Korrektur ist gebucht.");
        return RedirectToPage(new { product, quarter });
    }
}
