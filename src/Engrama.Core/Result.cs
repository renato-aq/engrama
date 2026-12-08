using System.Diagnostics.CodeAnalysis;

namespace Engrama.Core;

/// <summary>
/// Either a value or an expected failure (ADR-006). The value can only be read together with the
/// check for a failure.
/// </summary>
public sealed class Result<T>
    where T : class
{
    private readonly T? _value;
    private readonly Failure? _failure;

    private Result(T? value, Failure? failure)
    {
        _value = value;
        _failure = failure;
    }

    public static implicit operator Result<T>(T value) => new(value, null);

    public static implicit operator Result<T>(Failure failure) => new(null, failure);

    public bool TryGetValue([NotNullWhen(true)] out T? value, [NotNullWhen(false)] out Failure? failure)
    {
        value = _value;
        failure = _failure;
        return failure is null;
    }
}
