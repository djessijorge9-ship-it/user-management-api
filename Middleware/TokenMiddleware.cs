using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace UserManagementAPI.Middleware;

// Demo authentication for one API client. No token is included in the repository.
public sealed class TokenVerifier(string token)
{
    private readonly byte[] expected = SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public bool Accepts(HttpRequest request)
    {
        var values = request.Headers.Authorization;
        if (values.Count != 1 || !AuthenticationHeaderValue.TryParse(values[0], out var header)
            || !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(header.Parameter))
            return false;

        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(header.Parameter));
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

public sealed class TokenMiddleware(RequestDelegate next, TokenVerifier tokens, RequestAudit audit)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (tokens.Accepts(context.Request))
        {
            await next(context);
            return;
        }

        // A rejected request stops here, before the logging middleware runs.
        audit.Register(context);
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = "Bearer";
        await context.Response.WriteAsJsonAsync(new { error = "A valid bearer token is required." });
    }
}
