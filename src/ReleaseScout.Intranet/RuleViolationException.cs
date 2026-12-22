namespace ReleaseScout.Intranet;

/// <summary>Eine Aktion ist fachlich nicht möglich. Die Meldung ist für die Oberfläche bestimmt.</summary>
public sealed class RuleViolationException(string message) : Exception(message);
