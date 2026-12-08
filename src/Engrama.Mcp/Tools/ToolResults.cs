using Engrama.Core;
using ModelContextProtocol.Protocol;

namespace Engrama.Mcp.Tools;

/// <summary>
/// Turns the outcome of a handler into a tool result, in one place (ADR-006). Expected failures reach the
/// assistant with their message. Exceptions are logged and reach it as a generic message, without details
/// of the host.
/// </summary>
internal sealed partial class ToolResults(ILogger<ToolResults> logger)
{
    public const string InternalErrorMessage =
        "The tool failed because of an internal error, which was logged. Nothing was changed by this call. "
        + "Try again later, or tell the user.";

    public async Task<CallToolResult> RunAsync<T>(
        string tool, Func<Task<Result<T>>> handle, Func<T, string> describe)
        where T : class
    {
        try
        {
            var result = await handle();

            return result.TryGetValue(out var value, out var failure)
                ? Text(describe(value), isError: false)
                : Text(failure.Message, isError: true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
#pragma warning disable CA1031 // Every exception must become a tool result, as ADR-006 decides.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailure(exception, tool);
            return Text(InternalErrorMessage, isError: true);
        }
    }

    private static CallToolResult Text(string text, bool isError) =>
        new() { Content = [new TextContentBlock { Text = text }], IsError = isError };

    [LoggerMessage(Level = LogLevel.Error, Message = "The tool {Tool} failed.")]
    private partial void LogFailure(Exception exception, string tool);
}
