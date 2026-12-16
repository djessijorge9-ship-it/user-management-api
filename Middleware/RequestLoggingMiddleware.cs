namespace UserManagementAPI.Middleware;

public sealed class RequestAudit(ILogger<RequestAudit> logger)
{
    private static readonly object Registered = new();

    public void Register(HttpContext context)
    {
        if (!context.Items.TryAdd(Registered, true)) return;
        // Wait for the outer error handler to choose the final HTTP status.
        context.Response.OnStarting(() =>
        {
            logger.LogInformation("{Method} {Path} -> {StatusCode}",
                context.Request.Method, context.Request.Path.Value, context.Response.StatusCode);
            return Task.CompletedTask;
        });
    }
}

public sealed class RequestLoggingMiddleware(RequestDelegate next, RequestAudit audit)
{
    public Task InvokeAsync(HttpContext context)
    {
        audit.Register(context);
        return next(context);
    }
}
