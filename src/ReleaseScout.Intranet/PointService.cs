using Microsoft.EntityFrameworkCore;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet;

public sealed record RankingRow(int Rank, string DisplayName, int Points);

/// <summary>Buchung mit dem Stand des Teilnehmers für Anwendung und Quartal davor und danach.</summary>
public sealed record LedgerRow(PointEntry Entry, int Before, int After);

/// <summary>Regelwerte, Korrekturen und Auswertungen. Alle Stände werden aus den Buchungen berechnet.</summary>
public sealed class PointService(ScoutDb db, TimeProvider time)
{
    public const int MaxPoints = 1000;
    public const int MaxReasonLength = 500;

    public async Task SetRuleAsync(string productId, int points, string? reason, int actorId)
    {
        if (points is < 1 or > MaxPoints)
            throw new RuleViolationException($"Der Regelwert muss zwischen 1 und {MaxPoints} liegen.");
        await RequireProductAsync(productId);
        db.Rules.Add(new()
        {
            ProductId = productId,
            Points = points,
            Reason = RequireReason(reason),
            CreatedById = actorId,
            CreatedAtUtc = time.GetUtcNow().UtcDateTime,
        });
        await db.SaveChangesAsync();
    }

    public async Task CorrectAsync(Guid operationId, int participantId, string productId, Quarter quarter, int points, string? reason, int actorId)
    {
        if (operationId == Guid.Empty)
            throw new RuleViolationException("Die Vorgangs-ID fehlt. Bitte die Seite neu laden.");
        if (points == 0 || points is < -MaxPoints or > MaxPoints)
            throw new RuleViolationException($"Bitte zwischen 1 und {MaxPoints} Punkte zu- oder abbuchen.");
        reason = RequireReason(reason);
        if (await IsRepeatAsync())
            return;
        await RequireProductAsync(productId);
        if (!await db.Participants.AnyAsync(p => p.Id == participantId))
            throw new RuleViolationException("Bitte einen Teilnehmer wählen.");
        if (quarter.Key > Quarter.Current(time).Key)
            throw new RuleViolationException("Für ein künftiges Quartal lässt sich nichts buchen.");

        db.Points.Add(new()
        {
            OperationId = operationId,
            ParticipantId = participantId,
            ProductId = productId,
            Quarter = quarter,
            Points = points,
            Reason = reason,
            CreatedById = actorId,
            CreatedAtUtc = time.GetUtcNow().UtcDateTime,
        });
        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (!await IsRepeatAsync())
                throw;
        }

        async Task<bool> IsRepeatAsync()
        {
            var earlier = await db.Points.AsNoTracking().SingleOrDefaultAsync(p => p.OperationId == operationId);
            if (earlier is null)
                return false;
            return (earlier.ParticipantId, earlier.ProductId, earlier.Quarter, earlier.Points, earlier.Reason, earlier.ReportId)
                == (participantId, productId, quarter, points, reason, null)
                ? true
                : throw new RuleViolationException("Dieser Vorgang wurde bereits mit anderen Angaben gebucht. Bitte die Seite neu laden.");
        }
    }

    /// <summary>Gleichstände teilen sich einen Rang, der nächste Rang wird entsprechend übersprungen.</summary>
    public async Task<IReadOnlyList<RankingRow>> RankingAsync(string productId, Quarter quarter)
    {
        var totals = await db.Points.Where(p => p.ProductId == productId && p.Quarter == quarter)
            .GroupBy(p => p.ParticipantId).Select(g => new { g.Key, Points = g.Sum(p => p.Points) })
            .ToDictionaryAsync(g => g.Key, g => g.Points);
        var participants = await db.Participants.AsNoTracking().ToListAsync();
        var rows = participants
            .Where(p => totals.ContainsKey(p.Id) || (p.IsActive && p.Role == ParticipantRole.Support))
            .Select(p => (p.DisplayName, Points: totals.GetValueOrDefault(p.Id)))
            .OrderByDescending(r => r.Points).ThenBy(r => r.DisplayName, StringComparer.CurrentCulture).ToList();
        return [.. rows.Select(r => new RankingRow(rows.Count(other => other.Points > r.Points) + 1, r.DisplayName, r.Points))];
    }

    /// <summary>Buchungsverlauf, neueste zuerst.</summary>
    public async Task<IReadOnlyList<LedgerRow>> LedgerAsync(string productId, Quarter quarter)
    {
        var entries = await db.Points.AsNoTracking().Where(p => p.ProductId == productId && p.Quarter == quarter)
            .Include(p => p.Participant).Include(p => p.CreatedBy).OrderBy(p => p.Id).ToListAsync();
        var balances = new Dictionary<int, int>();
        var rows = new List<LedgerRow>();
        foreach (var entry in entries)
        {
            var before = balances.GetValueOrDefault(entry.ParticipantId);
            balances[entry.ParticipantId] = before + entry.Points;
            rows.Add(new(entry, before, before + entry.Points));
        }

        rows.Reverse();
        return rows;
    }

    private async Task RequireProductAsync(string productId)
    {
        if (!await db.Profiles.AnyAsync(p => p.ProductId == productId))
            throw new RuleViolationException("Bitte eine freigegebene Anwendung wählen.");
    }

    private static string RequireReason(string? reason) => reason?.Trim() switch
    {
        null or "" => throw new RuleViolationException("Bitte einen Grund angeben."),
        { Length: > MaxReasonLength } => throw new RuleViolationException($"Der Grund ist länger als {MaxReasonLength} Zeichen."),
        var text => text,
    };
}
