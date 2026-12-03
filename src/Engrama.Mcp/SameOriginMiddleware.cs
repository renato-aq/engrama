namespace Engrama.Mcp;

internal static class SameOriginMiddleware
{
    /// <summary>
    /// Rejects browser requests made by other sites. The server has no authentication yet, so without
    /// this check any web page could try to reach the notes through localhost. Together with
    /// AllowedHosts, it also prevents DNS rebinding.
    /// </summary>
    public static IApplicationBuilder UseSameOriginOnly(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var origin = request.Headers.Origin.ToString();

            // MCP clients that are not browsers send no Origin header.
            if (origin.Length > 0
                && !string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            await next(context);
        });
}
