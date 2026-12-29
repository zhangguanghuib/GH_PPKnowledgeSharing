using Microsoft.AspNetCore.Http.Features;

namespace ConnectivityAgent;

public sealed class ExecutionLimitsMiddleware(RequestDelegate next, AgentSettings settings)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/a2a"))
        {
            await next(context);
            return;
        }

        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
            feature.MaxRequestBodySize = settings.MaxRequestBodyBytes;

        try
        {
            if (context.Request.ContentLength > settings.MaxRequestBodyBytes)
                throw new BadHttpRequestException("Request body exceeds limit.", StatusCodes.Status413PayloadTooLarge);
            // Read at most limit + 1; never buffer an unbounded chunked body.
            using var buffer = new MemoryStream();
            var bytes = new byte[4096];
            while (true)
            {
                int count = await context.Request.Body.ReadAsync(
                    bytes.AsMemory(0, Math.Min(bytes.Length, settings.MaxRequestBodyBytes + 1 - (int)buffer.Length)),
                    context.RequestAborted);
                if (count == 0) break;
                await buffer.WriteAsync(bytes.AsMemory(0, count), context.RequestAborted);
                if (buffer.Length > settings.MaxRequestBodyBytes)
                    throw new BadHttpRequestException("Request body exceeds limit.", StatusCodes.Status413PayloadTooLarge);
            }
            buffer.Position = 0;
            var original = context.Request.Body;
            context.Request.Body = buffer;
            try { await next(context); }
            finally { context.Request.Body = original; }
        }
        catch (BadHttpRequestException ex) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = ex.StatusCode;
            await context.Response.WriteAsJsonAsync(new
            {
                error = new { code = "invalid_request", message = "Invalid request or request body exceeds configured limit." }
            });
        }
    }
}
