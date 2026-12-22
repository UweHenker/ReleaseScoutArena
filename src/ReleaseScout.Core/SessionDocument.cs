namespace ReleaseScout.Core;

public enum SessionStatus
{
    Recording,
    Paused,
    Interrupted,
    Completed,
}

public enum EntryKind
{
    Step,
    Finding,
}

public sealed record SessionEntry
{
    public required Guid Id { get; init; }

    /// <summary>Fortlaufende Position in der Session, beginnend bei 1.</summary>
    public required int Number { get; init; }

    public required EntryKind Kind { get; init; }
    public required string Text { get; init; }
    public required DateTimeOffset At { get; init; }

    /// <summary>Dateiname im Bildordner der Session oder null.</summary>
    public string? Image { get; init; }
}

public sealed record Interruption(DateTimeOffset At, string Reason);

/// <summary>Lokal gespeicherter Stand einer Session (session.json).</summary>
public sealed record SessionDocument
{
    public const int CurrentSchemaVersion = 1;

    public required int SchemaVersion { get; init; }
    public required Guid Id { get; init; }
    public required SessionStatus Status { get; init; }
    public required string ProfileId { get; init; }
    public required int ProfileVersion { get; init; }
    public required string ProductId { get; init; }
    public required string ApplicationName { get; init; }
    public required string Environment { get; init; }
    public required string Build { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public IReadOnlyList<SessionEntry> Entries { get; init; } = [];

    /// <summary>Bleibt auch nach Wiederaufnahme und Abschluss erhalten.</summary>
    public IReadOnlyList<Interruption> Interruptions { get; init; } = [];
}
