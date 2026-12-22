using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet;

/// <summary>
/// Ordnet das angemeldete Firmenkonto bei jeder Anfrage einem aktiven Teilnehmer zu. Rollen stammen nur aus der
/// Datenbank, eine Deaktivierung wirkt deshalb sofort.
/// </summary>
public sealed class ParticipantClaims(ScoutDb db) : IClaimsTransformation
{
    public const string IdClaim = "scout:participant";
    public const string NameClaim = "scout:name";
    public const string RoleClaim = "scout:role";

    public const string ParticipantPolicy = "Participant";
    public const string AdminPolicy = "Admin";

    public static string Normalize(string account) => account.Trim().ToUpperInvariant();

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not { IsAuthenticated: true, Name: { Length: > 0 } name } || principal.HasClaim(c => c.Type == IdClaim))
            return principal;

        var account = Normalize(name);
        var participant = await db.Participants.AsNoTracking().SingleOrDefaultAsync(p => p.Account == account && p.IsActive);
        if (participant is null)
            return principal;

        // Kopie, weil das Windows-Konto je Verbindung zwischengespeichert wird.
        var extended = new ClaimsPrincipal(principal.Identities);
        extended.AddIdentity(new ClaimsIdentity(
        [
            new(IdClaim, participant.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new(NameClaim, participant.DisplayName),
            new(RoleClaim, participant.Role.ToString()),
        ]));
        return extended;
    }
}

public static class ParticipantExtensions
{
    public static int ParticipantId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ParticipantClaims.IdClaim)!, System.Globalization.CultureInfo.InvariantCulture);

    public static bool IsQa(this ClaimsPrincipal user) =>
        user.FindFirstValue(ParticipantClaims.RoleClaim) is nameof(ParticipantRole.Qa) or nameof(ParticipantRole.Admin);

    public static bool IsAdmin(this ClaimsPrincipal user) =>
        user.FindFirstValue(ParticipantClaims.RoleClaim) is nameof(ParticipantRole.Admin);

    /// <summary>Support sieht eigene Meldungen, die QS alle.</summary>
    public static IQueryable<Report> VisibleTo(this IQueryable<Report> reports, ClaimsPrincipal user)
    {
        if (user.IsQa())
            return reports;
        var id = user.ParticipantId();
        return reports.Where(r => r.ParticipantId == id);
    }
}
