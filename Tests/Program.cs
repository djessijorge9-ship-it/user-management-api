using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static System.Net.HttpStatusCode;

// Exercise the real middleware pipeline on a fresh, loopback-only Kestrel port.
var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
await using var app = ApiHost.Build(["--ApiToken", token, "--urls", "http://127.0.0.1:0",
    "--Logging:LogLevel:Default", "Information", "--Logging:LogLevel:Microsoft", "Warning",
    "--Logging:Console:LogLevel:Default", "None"]);
var logs = new TestLogs();
app.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
app.MapGet("/test/fault", IResult () => throw new InvalidOperationException("Test-only exception detail"));
await app.StartAsync();
using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
int passed = 0;

void Check(string scenario, bool success)
{
    if (!success) throw new InvalidOperationException($"Failed: {scenario}");
    Console.WriteLine($"PASS  {scenario}");
    passed++;
}

async Task ExpectError(string scenario, Task<HttpResponseMessage> request, HttpStatusCode expected)
{
    using var response = await request;
    var body = await response.Content.ReadFromJsonAsync<ErrorBody>();
    Check(scenario, response.StatusCode == expected && response.Content.Headers.ContentType?.MediaType == "application/json"
        && !string.IsNullOrWhiteSpace(body?.Error) && !body.Error.Contains("Test-only exception detail")
        && (expected != Unauthorized || response.Headers.WwwAuthenticate.Any(h => h.Scheme == "Bearer")));
}

async Task<UserRow> Create(string name, string email)
{
    using var response = await client.PostAsJsonAsync("/users", new { name, email });
    var user = await response.Content.ReadFromJsonAsync<UserRow>() ?? throw new Exception("Missing user");
    Check($"POST creates {name.Trim()} with a matching Location", response.StatusCode == Created
        && response.Headers.Location is { } location && new Uri(client.BaseAddress!, location).AbsolutePath == $"/users/{user.Id}"
        && user.Name == name.Trim() && user.Email == email.Trim());
    return user;
}

await ExpectError("Missing token", client.GetAsync("/users?probe=private-marker"), Unauthorized);
Check("One audit entry for the missing token", logs.Count("GET /users -> 401") == 1);
client.DefaultRequestHeaders.Authorization = new("Bearer", "wrong");
await ExpectError("Incorrect token", client.GetAsync("/users"), Unauthorized);
Check("One additional entry for the incorrect token", logs.Count("GET /users -> 401") == 2);
client.DefaultRequestHeaders.Authorization = new("Bearer", token);

var first = await Create("  Alex Doe  ", " alex@example.org ");
var second = await Create("Robin Kay", "robin@example.org");
var path = $"/users/{first.Id}";
Check("GET by ID returns the created user", await client.GetFromJsonAsync<UserRow>(path) == first);
var page = await client.GetFromJsonAsync<UserRow[]>("/users") ?? [];
Check("GET returns users ordered by distinct ID", page.Length is >= 2 and <= 50
    && page.Select(u => u.Id).SequenceEqual(page.Select(u => u.Id).Distinct().Order()));
var slice = await client.GetFromJsonAsync<UserRow[]>("/users?skip=1&take=1");
Check("Pagination skips one and returns one", slice is [var row] && row == page[1]);
Check("Both list requests log method, path and final status once each", logs.Count("GET /users -> 200") == 2);
foreach (var query in new[] { "skip=-1", "skip=abc", "take=0", "take=101" })
    await ExpectError($"Invalid pagination: {query}", client.GetAsync($"/users?{query}"), BadRequest);

using var malformed = new StringContent("{", Encoding.UTF8, "application/json");
await ExpectError("Malformed JSON", client.PostAsync("/users", malformed), BadRequest);
foreach (var name in new[] { "   ", new string('x', 81) })
    await ExpectError($"Invalid name of length {name.Length}", client.PostAsJsonAsync("/users",
        new { name, email = "invalid-name@example.org" }), BadRequest);
await ExpectError("Malformed email", client.PostAsJsonAsync("/users", new { name = "Sam", email = "bad" }), BadRequest);
var duplicate = new { name = "Robin", email = "  ROBIN@example.org  " };
await ExpectError("POST rejects a duplicate email", client.PostAsJsonAsync("/users", duplicate), Conflict);
await ExpectError("PUT rejects another user's email", client.PutAsJsonAsync(path, duplicate), Conflict);
await ExpectError("PUT validates changes", client.PutAsJsonAsync(path, new { name = "  ", email = first.Email }), BadRequest);
Check("Failed updates preserve both users", await client.GetFromJsonAsync<UserRow>(path) == first
    && await client.GetFromJsonAsync<UserRow>($"/users/{second.Id}") == second);

var update = new { name = "  Alex Reed ", email = " reed@example.org " };
var expected = new UserRow(first.Id, "Alex Reed", "reed@example.org");
using var edited = await client.PutAsJsonAsync(path, update);
Check("PUT trims and persists both fields", edited.StatusCode == OK
    && await edited.Content.ReadFromJsonAsync<UserRow>() == expected && await client.GetFromJsonAsync<UserRow>(path) == expected);
using var deleted = await client.DeleteAsync(path);
Check("DELETE returns 204 with no body", deleted.StatusCode == NoContent && await deleted.Content.ReadAsStringAsync() == "");
await ExpectError("GET after deletion", client.GetAsync(path), NotFound);
await ExpectError("PUT after deletion", client.PutAsJsonAsync(path, update), NotFound);
await ExpectError("Repeated DELETE", client.DeleteAsync(path), NotFound);

// Submit overlapping requests without waiting for any individual response.
string[] variants = ["parallel@example.org", "PARALLEL@example.org", "  Parallel@EXAMPLE.org  "];
var statuses = await Task.WhenAll(Enumerable.Range(0, 12).Select(async index =>
{
    var request = new { name = $"Guest {index}", email = variants[index % variants.Length] };
    using var response = await client.PostAsJsonAsync("/users", request);
    return response.StatusCode;
}));
Check("Concurrent duplicates produce one creation and eleven conflicts",
    statuses.Count(status => status == Created) == 1 && statuses.Count(status => status == Conflict) == 11);
var users = await client.GetFromJsonAsync<UserRow[]>("/users");
Check("Only one user has the shared email address", users?.Count(u =>
    string.Equals(u.Email.Trim(), variants[0], StringComparison.OrdinalIgnoreCase)) == 1);

await ExpectError("Unhandled exceptions return a generic JSON error", client.GetAsync("/test/fault"), InternalServerError);
await app.StopAsync();

Check("The fault logs only the final 500 status", logs.Messages.Where(m => m.Contains("/test/fault"))
    .SequenceEqual(["GET /test/fault -> 500"]));
Check("Logs omit tokens and query parameters", !logs.Messages.Any(s =>
    s.Contains(token) || s.Contains("private-marker") || s.Contains("skip=") || s.Contains("take=")));
Console.WriteLine($"All {passed} checks passed.");

record UserRow(int Id, string Name, string Email);
record ErrorBody(string Error);

sealed class TestLogs : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Messages { get; } = new();
    public int Count(string entry) => Messages.Count(m => m == entry);
    public ILogger CreateLogger(string categoryName) => this;
    public bool IsEnabled(LogLevel logLevel) => true;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error,
        Func<TState, Exception?, string> format) => Messages.Enqueue(format(state, error));
    public void Dispose() { }
}
