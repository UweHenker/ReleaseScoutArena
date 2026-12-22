using ReleaseScout.Core;

namespace ReleaseScout.Intranet.Data;

public enum ParticipantRole
{
    Support,
    Qa,

    /// <summary>Hat zusätzlich alle Rechte der QS.</summary>
    Admin,
}

/// <summary>Einem Firmenkonto zugeordneter Teilnehmer.</summary>
public sealed class Participant
{
    public int Id { get; set; }

    /// <summary>Kontoname wie von Windows gemeldet, in Großbuchstaben.</summary>
    public required string Account { get; set; }

    public required string DisplayName { get; set; }
    public required ParticipantRole Role { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Für die Einreichung freigegebene Fassung eines Anwendungsprofils.</summary>
public sealed class ApprovedProfile
{
    public required string ProfileId { get; set; }
    public required int Version { get; set; }
    public required string ProductId { get; set; }
    public required string ApplicationName { get; set; }
    public required string Environment { get; set; }
}

/// <summary>Build eines Releases. Ein Release kann mehrere Builds haben.</summary>
public sealed class ReleaseBuild
{
    public int Id { get; set; }
    public required string ProductId { get; set; }
    public required string Name { get; set; }
    public required string Build { get; set; }
    public bool IsOpen { get; set; } = true;
}

public sealed class Report
{
    /// <summary>Einreichungs-ID des Rekorders. Als Schlüssel verhindert sie doppelte Meldungen.</summary>
    public required Guid Id { get; set; }

    /// <summary>Prüfsumme des gesamten Pakets zur Erkennung widersprüchlicher Wiederholungen.</summary>
    public required string ContentHash { get; set; }

    public required int ParticipantId { get; set; }
    public Participant? Participant { get; set; }
    public required int ReleaseBuildId { get; set; }
    public ReleaseBuild? ReleaseBuild { get; set; }
    public required string ProfileId { get; set; }
    public required int ProfileVersion { get; set; }
    public ApprovedProfile? Profile { get; set; }
    public required DateTime ReceivedAtUtc { get; set; }
    public required string Title { get; set; }
    public string? Preconditions { get; set; }
    public required string Expected { get; set; }
    public required string Actual { get; set; }
    public string? OpenQuestions { get; set; }
    public required bool WasInterrupted { get; set; }
    public List<ReportEntry> Entries { get; set; } = [];
}

public sealed class ReportEntry
{
    public Guid ReportId { get; set; }
    public required Guid Id { get; set; }
    public required int Number { get; set; }
    public required EntryKind Kind { get; set; }
    public required string Text { get; set; }
    public ReportImage? Image { get; set; }
}

/// <summary>Eigene Tabelle, damit Listen und Texte ohne Bilddaten geladen werden.</summary>
public sealed class ReportImage
{
    public Guid ReportId { get; set; }
    public Guid EntryId { get; set; }
    public required byte[] Png { get; set; }
}

/// <summary>Buchung im Punktekonto. Wird nur ergänzt, nie geändert. Regeln und Oberfläche folgen mit RS-06.</summary>
public sealed class PointEntry
{
    public int Id { get; set; }

    /// <summary>Eindeutiger Vorgang, damit eine Wiederholung nicht doppelt bucht.</summary>
    public required Guid OperationId { get; set; }

    public required int ParticipantId { get; set; }
    public Participant? Participant { get; set; }
    public required string ProductId { get; set; }
    public Guid? ReportId { get; set; }
    public Report? Report { get; set; }
    public required int Points { get; set; }
    public required string Reason { get; set; }
    public required int CreatedById { get; set; }
    public Participant? CreatedBy { get; set; }
    public required DateTime CreatedAtUtc { get; set; }
}
