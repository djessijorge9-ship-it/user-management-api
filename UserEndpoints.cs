using UserManagementAPI.Models;
using UserManagementAPI.Services;

namespace UserManagementAPI;

public static class UserEndpoints
{
    public static void MapUsers(this WebApplication app)
    {
        var users = app.MapGroup("/users");
        users.MapGet("/", List);
        users.MapGet("/{id:int}", (int id, UserStore store) =>
            store.Find(id) is User user ? Results.Ok(user) : Missing());
        users.MapPost("/", Create);
        users.MapPut("/{id:int}", Update);
        users.MapDelete("/{id:int}", (int id, UserStore store) =>
            store.Delete(id) ? Results.NoContent() : Missing());
    }

    private static IResult List(UserStore store, int skip = 0, int take = 50)
    {
        if (skip < 0 || take is < 1 or > 100)
            return Results.BadRequest(new { error = "Use skip >= 0 and take between 1 and 100." });
        return Results.Ok(store.Page(skip, take));
    }

    private static IResult Create(UserInput input, UserStore store)
    {
        if (input.Validate(out var name, out var email) is string error)
            return Results.BadRequest(new { error });
        var user = store.Create(name, email);
        return user is null ? Conflict() : Results.Created($"/users/{user.Id}", user);
    }

    private static IResult Update(int id, UserInput input, UserStore store)
    {
        if (input.Validate(out var name, out var email) is string error)
            return Results.BadRequest(new { error });

        var (status, user) = store.Update(id, name, email);
        return status switch
        {
            WriteStatus.Missing => Missing(),
            WriteStatus.DuplicateEmail => Conflict(),
            WriteStatus.Saved => Results.Ok(user),
            _ => throw new InvalidOperationException("Unknown update result.")
        };
    }

    private static IResult Conflict() => Results.Conflict(new { error = "Email already registered." });
    private static IResult Missing() => Results.NotFound(new { error = "User not found." });
}
