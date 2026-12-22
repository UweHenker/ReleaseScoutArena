using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ReleaseScout.Core;

public enum SubmissionOutcome
{
    /// <summary>Gespeichert, auch wenn eine frühere Übertragung derselben ID schon erfolgreich war.</summary>
    Accepted,

    /// <summary>Der Server lehnt den Inhalt oder das Konto ab. Es wurde nichts gespeichert.</summary>
    Rejected,

    /// <summary>Unter dieser ID liegt bereits eine Meldung mit anderem Inhalt.</summary>
    Conflict,

    /// <summary>Unklar, ob die Meldung ankam. Mit derselben ID wiederholen.</summary>
    Unknown,
}

public sealed record SubmissionResult(SubmissionOutcome Outcome, string Message, SubmissionReceipt? Receipt = null);

/// <summary>Zugriff des Rekorders auf den Intranet-Dienst.</summary>
public sealed class ScoutClient(HttpClient http) : IDisposable
{
    /// <summary>Verwendet die Windows-Anmeldung. Weiterleitungen folgt der Client nicht, damit sie nicht abfließt.</summary>
    public static ScoutClient Connect(Uri server) => new(new HttpClient(new HttpClientHandler
    {
        UseDefaultCredentials = true,
        AllowAutoRedirect = false,
    })
    {
        BaseAddress = server,
        Timeout = TimeSpan.FromSeconds(100),
    });

    /// <summary>Prüft die Serveradresse. Unverschlüsselt ist nur der eigene Rechner erlaubt.</summary>
    public static Uri ParseServer(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException("Es ist kein Intranet-Dienst eingerichtet. Der Entwurf bleibt lokal gespeichert.");
        if (!Uri.TryCreate(value.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var server)
            || !(server.Scheme == Uri.UriSchemeHttps || (server.Scheme == Uri.UriSchemeHttp && server.IsLoopback)))
            throw new InvalidOperationException("Die Adresse des Intranet-Dienstes muss mit https:// beginnen.");
        return server;
    }

    /// <summary>Name des offenen Releases zu einem Build.</summary>
    public async Task<string> FindReleaseAsync(string productId, string build)
    {
        using var response = await SendAsync(() => http.GetAsync($"api/releases?productId={Uri.EscapeDataString(productId)}"));
        var releases = await ReadAsync<List<ReleaseInfo>>(response);
        return releases.FirstOrDefault(r => r.Build == build)?.Name
            ?? throw new InvalidOperationException($"Build {build} ist auf dem Server keinem offenen Release zugeordnet.");
    }

    public async Task<ReportDraft> CreateDraftAsync(DraftRequest request)
    {
        using var response = await SendAsync(() => http.PostAsJsonAsync("api/drafts", request, JsonDefaults.Options));
        return await ReadAsync<ReportDraft>(response);
    }

    public async Task<SubmissionResult> SubmitAsync(ReportPackage package)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/reports", package, JsonDefaults.Options);
            if (response.IsSuccessStatusCode)
            {
                var receipt = await response.Content.ReadFromJsonAsync<SubmissionReceipt>(JsonDefaults.Options);
                return receipt?.SubmissionId == package.SubmissionId
                    ? new(SubmissionOutcome.Accepted, "Die Meldung ist bei der QS eingegangen.", receipt)
                    : new(SubmissionOutcome.Unknown, "Die Antwort des Servers ist unverständlich. Bitte erneut einreichen.");
            }

            var message = await ErrorAsync(response);
            return response.StatusCode switch
            {
                HttpStatusCode.Conflict => new(SubmissionOutcome.Conflict, message),
                >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError => new(SubmissionOutcome.Rejected, message),
                _ => new(SubmissionOutcome.Unknown, message),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or JsonException)
        {
            return new(SubmissionOutcome.Unknown,
                "Die Übertragung wurde nicht bestätigt. Der Entwurf bleibt lokal und kann gefahrlos erneut eingereicht werden.");
        }
    }

    public void Dispose() => http.Dispose();

    private static async Task<HttpResponseMessage> SendAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            return await send();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            throw new InvalidOperationException("Der Intranet-Dienst ist nicht erreichbar. Der Entwurf bleibt lokal gespeichert.", ex);
        }
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) where T : class
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(await ErrorAsync(response));
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(JsonDefaults.Options)
                ?? throw new JsonException("Leere Antwort.");
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or IOException)
        {
            throw new InvalidOperationException("Die Antwort des Intranet-Dienstes ist unverständlich.", ex);
        }
    }

    private static async Task<string> ErrorAsync(HttpResponseMessage response)
    {
        try
        {
            if (await response.Content.ReadFromJsonAsync<ApiError>(JsonDefaults.Options) is { } error)
                return error.Message;
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or IOException)
        {
            // Der Fehler stammt nicht vom Dienst selbst, etwa von einem Proxy.
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Die Firmenanmeldung wurde vom Intranet-Dienst nicht angenommen.",
            HttpStatusCode.Forbidden => "Ihr Konto ist für Release Scout nicht freigeschaltet.",
            _ => $"Der Intranet-Dienst meldet Fehler {(int)response.StatusCode}.",
        };
    }
}
