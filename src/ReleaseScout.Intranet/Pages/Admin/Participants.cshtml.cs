using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet.Pages.Admin;

public sealed class ParticipantsModel(ScoutDb db, TimeProvider time, IAccountDirectory accounts) : ScoutPage(db, time)
{
    public IReadOnlyList<Participant> Participants { get; private set; } = [];

    public async Task OnGetAsync() =>
        Participants = await Db.Participants.AsNoTracking().OrderByDescending(p => p.IsActive).ThenBy(p => p.DisplayName).ToListAsync();

    public async Task<IActionResult> OnPostAddAsync(string? account, string? displayName, ParticipantRole role)
    {
        await TryAsync(async () =>
        {
            var name = RequireName(displayName, role);
            var key = ParticipantClaims.Normalize(accounts.Resolve(account ?? ""));
            if (await Db.Participants.AnyAsync(p => p.Account == key))
                throw new RuleViolationException($"{key} ist bereits aufgenommen.");
            Db.Participants.Add(new() { Account = key, DisplayName = name, Role = role });
            await Db.SaveChangesAsync();
        }, "Das Konto ist aufgenommen.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSaveAsync(int id, string? displayName, ParticipantRole role, bool isActive)
    {
        await TryAsync(async () =>
        {
            var name = RequireName(displayName, role);
            var participant = await Db.Participants.FindAsync(id) ?? throw new RuleViolationException("Der Teilnehmer ist nicht vorhanden.");
            // Sonst könnte sich die letzte Admin-Person selbst aussperren.
            if (id == User.ParticipantId() && (role != ParticipantRole.Admin || !isActive))
                throw new RuleViolationException("Die eigene Admin-Rolle lässt sich nicht entziehen oder deaktivieren.");
            (participant.DisplayName, participant.Role, participant.IsActive) = (name, role, isActive);
            await Db.SaveChangesAsync();
        }, "Die Änderung ist gespeichert.");
        return RedirectToPage();
    }

    private string RequireName(string? displayName, ParticipantRole role)
    {
        if (!ModelState.IsValid || !Enum.IsDefined(role))
            throw new RuleViolationException("Die Angaben sind ungültig.");
        return displayName?.Trim() is { Length: > 0 and <= 100 } name
            ? name
            : throw new RuleViolationException("Bitte einen Anzeigenamen mit höchstens 100 Zeichen angeben.");
    }
}
