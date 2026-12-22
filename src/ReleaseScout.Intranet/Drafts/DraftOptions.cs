namespace ReleaseScout.Intranet.Drafts;

public enum DraftAdapter
{
    /// <summary>Kein Modellzugang. Der Support schreibt die Meldung von Hand.</summary>
    None,

    /// <summary>Fester Ablauf ohne Modell, für Tests und den Pilot ohne Freigabe.</summary>
    Test,

    /// <summary>Dienst mit OpenAI-kompatibler Chat-Schnittstelle, intern betrieben oder extern.</summary>
    OpenAiCompatible,
}

public sealed class DraftOptions
{
    public DraftAdapter Adapter { get; set; }

    /// <summary>Basisadresse einschließlich Version, etwa https://ki.intern/v1.</summary>
    public string? BaseUrl { get; set; }

    public string? Model { get; set; }

    /// <summary>Nur über Umgebungsvariable oder appsettings.Local.json setzen.</summary>
    public string? ApiKey { get; set; }

    public int TimeoutSeconds { get; set; } = 60;

    // Metadaten, die zusätzlich zu den Notizen an das Modell gehen dürfen.
    public bool IncludeApplication { get; set; } = true;
    public bool IncludeEnvironment { get; set; } = true;
    public bool IncludeBuild { get; set; } = true;

    public void Validate()
    {
        if (TimeoutSeconds is < 1 or > 90)
            throw new InvalidOperationException("Drafts:TimeoutSeconds muss zwischen 1 und 90 liegen.");
        if (Adapter != DraftAdapter.OpenAiCompatible)
            return;
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri)
            || !(uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
            throw new InvalidOperationException("Drafts:BaseUrl muss mit https:// beginnen.");
        if (string.IsNullOrWhiteSpace(Model))
            throw new InvalidOperationException("Drafts:Model ist nicht konfiguriert.");
    }
}
