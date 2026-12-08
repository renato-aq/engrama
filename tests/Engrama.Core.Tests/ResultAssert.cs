using Xunit;

namespace Engrama.Core.Tests;

internal static class ResultAssert
{
    public static T Success<T>(Result<T> result)
        where T : class
    {
        Assert.True(result.TryGetValue(out var value, out var failure), failure?.Message);
        return value;
    }

    public static string Invalid<T>(Result<T> result)
        where T : class
    {
        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Invalid, failure.Kind);
        return failure.Message;
    }
}
