using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Core;
using ReleaseScout.Intranet.Data;
using ReleaseScout.Intranet.Drafts;

namespace ReleaseScout.Intranet.Api;

public static class ReportEndpoints
{
    public static void MapScoutApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(ParticipantClaims.ParticipantPolicy);

        api.MapGet("/releases", async (string productId, ScoutDb db) => Json(
            await db.Releases.Where(r => r.ProductId == productId && r.IsOpen)
                .OrderBy(r => r.Name).ThenBy(r => r.Build)
                .Select(r => new ReleaseInfo(r.Name, r.Build)).ToListAsync()));

        api.MapPost("/drafts", CreateDraftAsync);
        api.MapPost("/reports", SubmitAsync);

        api.MapGet("/reports/{id:guid}", async (Guid id, HttpContext context, ScoutDb db) =>
            await db.Reports.VisibleTo(context.User).Where(r => r.Id == id)
                .Select(r => new { r.Id, r.ReceivedAtUtc }).SingleOrDefaultAsync() is { } report
                ? Json(new SubmissionReceipt(report.Id, report.ReceivedAtUtc))
                : Error(StatusCodes.Status404NotFound, "Die Meldung ist nicht vorhanden."));

        api.MapGet("/reports/{id:guid}/images/{entryId:guid}", async (Guid id, Guid entryId, HttpContext context, ScoutDb db) =>
            await db.Reports.VisibleTo(context.User).Where(r => r.Id == id)
                .Join(db.Images.Where(i => i.EntryId == entryId), r => r.Id, i => i.ReportId, (_, i) => i.Png)
                .SingleOrDefaultAsync() is { } png
                ? Results.File(png, "image/png")
                : Error(StatusCodes.Status404NotFound, "Das Bild ist nicht vorhanden."));
    }

    private static async Task<IResult> CreateDraftAsync(HttpContext context, DraftService drafts, ILogger<DraftService> logger)
    {
        var (request, problem) = await ReadAsync<DraftRequest>(context);
        if (request is null)
            return problem!;
        if (request.Validate() is { Count: > 0 } errors)
            return Error(StatusCodes.Status400BadRequest, string.Join(Environment.NewLine, errors));
        try
        {
            return Json(await drafts.CreateAsync(request, context.RequestAborted));
        }
        catch (DraftUnavailableException ex)
        {
            // Bewusst ohne Notizen und Modellantwort.
            logger.LogWarning("Kein KI-Entwurf: {Reason} ({Cause})", ex.Message, ex.InnerException?.GetType().Name);
            return Error(StatusCodes.Status503ServiceUnavailable, ex.Message);
        }
    }

    private static async Task<IResult> SubmitAsync(HttpContext context, ScoutDb db, TimeProvider time)
    {
        var (package, problem) = await ReadAsync<ReportPackage>(context);
        if (package is null)
            return problem!;

        var participantId = context.User.ParticipantId();
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(package, JsonDefaults.Options)));

        // Vor allen anderen Prüfungen: Eine Wiederholung gelingt auch, wenn das Release inzwischen geschlossen ist.
        if (await FindExistingAsync() is { } repeated)
            return repeated;

        if (package.Validate() is { Count: > 0 } errors)
            return Error(StatusCodes.Status400BadRequest, string.Join(Environment.NewLine, errors));
        var profile = await db.Profiles.AsNoTracking()
            .SingleOrDefaultAsync(p => p.ProfileId == package.ProfileId && p.Version == package.ProfileVersion);
        if (profile is null || profile.ProductId != package.ProductId || profile.Environment != package.Environment)
            return Error(StatusCodes.Status422UnprocessableEntity,
                $"Das Profil {package.ProfileId} Version {package.ProfileVersion} ist für diese Anwendung nicht freigegeben.");
        var release = await db.Releases.AsNoTracking()
            .SingleOrDefaultAsync(r => r.ProductId == package.ProductId && r.Build == package.Build);
        if (release is not { IsOpen: true } || release.Name != package.Release)
            return Error(StatusCodes.Status422UnprocessableEntity,
                $"Build {package.Build} gehört zu keinem offenen Release {package.Release}.");

        var report = new Report
        {
            Id = package.SubmissionId,
            ContentHash = hash,
            ParticipantId = participantId,
            ReleaseBuildId = release.Id,
            ProfileId = package.ProfileId,
            ProfileVersion = package.ProfileVersion,
            ReceivedAtUtc = time.GetUtcNow().UtcDateTime,
            Quarter = Quarter.Current(time),
            Title = package.Title,
            Preconditions = package.Preconditions,
            Expected = package.Expected,
            Actual = package.Actual,
            OpenQuestions = package.OpenQuestions,
            WasInterrupted = package.WasInterrupted,
            Entries = [.. package.Steps.Select(s => new ReportEntry
            {
                Id = s.Id,
                Number = s.Number,
                Kind = s.Kind,
                Text = s.Text,
                Image = s.Png is null ? null : new() { Png = s.Png },
            })],
        };
        db.Reports.Add(report);
        try
        {
            // Eine Transaktion: Die Meldung ist vollständig sichtbar oder gar nicht.
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateException)
        {
            // Gleichzeitige Einreichung derselben ID: Der Primärschlüssel hat entschieden.
            db.ChangeTracker.Clear();
            if (await FindExistingAsync() is { } concurrent)
                return concurrent;
            throw;
        }

        return Json(new SubmissionReceipt(report.Id, report.ReceivedAtUtc), StatusCodes.Status201Created);

        async Task<IResult?> FindExistingAsync()
        {
            var existing = await db.Reports.AsNoTracking().Where(r => r.Id == package.SubmissionId)
                .Select(r => new { r.ContentHash, r.ParticipantId, r.ReceivedAtUtc }).SingleOrDefaultAsync();
            if (existing is null)
                return null;
            return existing.ParticipantId == participantId && existing.ContentHash == hash
                ? Json(new SubmissionReceipt(package.SubmissionId, existing.ReceivedAtUtc))
                : Error(StatusCodes.Status409Conflict,
                    "Unter dieser Einreichungs-ID liegt bereits eine Meldung mit anderem Inhalt vor. Es wurde nichts geändert.");
        }
    }

    /// <summary>
    /// Verlangt JSON als Inhaltstyp. Fremde Webseiten können solche Anfragen ohne Freigabe nicht mit der
    /// Windows-Anmeldung des Browsers absenden.
    /// </summary>
    private static async Task<(T? Value, IResult? Problem)> ReadAsync<T>(HttpContext context) where T : class
    {
        if (!context.Request.HasJsonContentType())
            return (null, Error(StatusCodes.Status415UnsupportedMediaType, "Die Anfrage muss JSON enthalten."));
        try
        {
            return await context.Request.ReadFromJsonAsync<T>(JsonDefaults.Options, context.RequestAborted) is { } value
                ? (value, null)
                : (null, Error(StatusCodes.Status400BadRequest, "Die Anfrage ist leer."));
        }
        catch (JsonException)
        {
            return (null, Error(StatusCodes.Status400BadRequest, "Die Anfrage ist unvollständig oder hat ein unbekanntes Format."));
        }
        catch (BadHttpRequestException ex)
        {
            return (null, Error(ex.StatusCode, ex.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? "Die Meldung ist zu groß." : "Die Anfrage ist unvollständig."));
        }
    }

    private static IResult Json<T>(T value, int status = StatusCodes.Status200OK) =>
        Results.Json(value, JsonDefaults.Options, statusCode: status);

    private static IResult Error(int status, string message) => Json(new ApiError(message), status);
}
