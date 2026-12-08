namespace Engrama.Core;

public enum FailureKind
{
    NotFound,
    Invalid,
    Conflict,
}

/// <summary>
/// A failure that is part of normal use (ADR-006). The message is read by the assistant, so it says
/// what to do next.
/// </summary>
public sealed record Failure(FailureKind Kind, string Message)
{
    /// <summary>
    /// Reports every problem at once, so that the assistant can fix the call in one attempt.
    /// </summary>
    public static Failure Invalid(IEnumerable<string> problems) =>
        new(FailureKind.Invalid, string.Join('\n', problems));
}
