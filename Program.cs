using UserManagementAPI;
using UserManagementAPI.Middleware;
using UserManagementAPI.Services;

var app = ApiHost.Build(args);
app.Run();

public static class ApiHost
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var token = builder.Configuration["ApiToken"];
        if (string.IsNullOrWhiteSpace(token) || token.Length < 32 || token.Any(char.IsWhiteSpace))
            throw new InvalidOperationException("Set ApiToken to a random secret of at least 32 characters without spaces.");

        builder.Services.AddSingleton<UserStore>();
        builder.Services.AddSingleton(new TokenVerifier(token));
        builder.Services.AddSingleton<RequestAudit>();
        builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);

        var app = builder.Build();
        app.UseMiddleware<JsonErrorMiddleware>();
        app.UseMiddleware<TokenMiddleware>();
        app.UseMiddleware<RequestLoggingMiddleware>();
        app.MapUsers();
        return app;
    }
}
