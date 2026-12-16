namespace UserManagementAPI.Middleware;

public sealed class JsonErrorMiddleware(RequestDelegate next, ILogger<JsonErrorMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var response = context.Response;
        try
        {
            await next(context);
            // Minimal API binding failures and routes without handlers can produce an empty response.
            if (!response.HasStarted && response.StatusCode >= 400 &&
                response.ContentLength is null or 0 && string.IsNullOrEmpty(response.ContentType))
            {
                response.ContentLength = null;
                await WriteError(response, response.StatusCode);
            }
        }
        catch (BadHttpRequestException badRequest) when (!response.HasStarted)
        {
            response.Clear();
            await WriteError(response, badRequest.StatusCode);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (!response.HasStarted)
        {
            logger.LogError("Unhandled {ExceptionType} on request {RequestId}", ex.GetType().Name, context.TraceIdentifier);
            response.Clear();
            await WriteError(response, StatusCodes.Status500InternalServerError);
        }
    }

    private static Task WriteError(HttpResponse response, int status)
    {
        response.StatusCode = status;
        string error = status switch
        {
            400 => "Invalid request. Check the JSON body and query parameters.",
            404 => "Route not found.",
            405 => "Method not allowed.",
            413 => "Request body too large.",
            415 => "Expected an application/json body.",
            500 => "Internal server error.",
            _ => "Request failed."
        };
        return response.WriteAsJsonAsync(new { error });
    }
}
