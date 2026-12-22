namespace ReleaseScout.TestApp;

/// <summary>Synthetischer Termin.</summary>
public sealed record Appointment(string Person, DateOnly Day, int Minutes)
{
    public const int DefaultMinutes = 15;

    public string DayText => Day.ToString("dd.MM.yyyy");

    /// <summary>
    /// ABSICHTLICHER FEHLER für den Beispielablauf: Beim Wechsel des Tages geht die gewählte Dauer verloren.
    /// Bitte nicht beheben, siehe docs/missionen.md.
    /// </summary>
    public Appointment ChangeTo(DateOnly day, int minutes) =>
        this with { Day = day, Minutes = day == Day ? minutes : DefaultMinutes };
}
