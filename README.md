# User Management API

An ASP.NET Core 8 Minimal API for a fictional HR and IT directory. It supports creating, finding, updating and deleting users. The in-memory store starts empty and resets on restart. Use synthetic names and addresses when trying the demo.

## Run the integration tests

Install the .NET 8 SDK and run these commands from the repository root. No database, account, credentials or extra NuGet packages are needed.

```sh
dotnet build Tests -c Release -warnaserror
dotnet run --project Tests -c Release --no-build
```

The [test runner](Tests/Program.cs) starts Kestrel on a temporary loopback port, generates a temporary token and issues real HTTP requests. Its 32 checks cover CRUD, validation, stable pagination, missing records, concurrent registration and the middleware pipeline. A deliberate exception from the test-only route produces one expected error log. The final line should read **All 32 checks passed.**

## Try it locally

In PowerShell, generate a fresh token in the current session. Keep the same terminal open.

```powershell
$env:ApiToken = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
dotnet run --project UserManagementAPI.csproj --urls http://127.0.0.1:5080
```

Alternatively, this Bash example starts the app and exercises each operation in the same shell. Wait for the listening message before running the requests.

```bash
export ApiToken="$(openssl rand -hex 32)"
dotnet run --project UserManagementAPI.csproj --urls http://127.0.0.1:5080 &
api_pid=$!
base=http://127.0.0.1:5080/users
auth="Authorization: Bearer $ApiToken"

# The first record in a fresh process receives ID 1.
curl -i -H "$auth" -H 'Content-Type: application/json' -d '{"name":"Alex Morgan","email":"alex@example.org"}' "$base"
curl -i -H "$auth" "$base?skip=0&take=10"
curl -i -H "$auth" "$base/1"
curl -i -H "$auth" -X PUT -H 'Content-Type: application/json' -d '{"name":"Alex Lee","email":"lee@example.org"}' "$base/1"
curl -i -H "$auth" -X DELETE "$base/1"
curl -i -H "$auth" "$base/1"   # 404
curl -i "$base"              # 401
kill "$api_pid"
unset ApiToken auth
```

## HTTP contract

| Request | Success | Behaviour |
| --- | --- | --- |
| GET /users | 200 | Array in ascending ID order. Default skip is 0 and take is 50. Take must be 1–100. |
| GET /users/{id} | 200 | Return one record or 404. |
| POST /users | 201 | Return the new record and its Location header. |
| PUT /users/{id} | 200 | Replace both fields on an existing user. |
| DELETE /users/{id} | 204 | Delete the record and free its email address. |

POST and PUT accept a JSON object with `name` and `email`. Both are trimmed. Names must contain 1–80 characters and email addresses must have a dotted domain and at most 254 characters. The server assigns IDs. Invalid input returns 400, a missing record returns 404 and a duplicate address returns 409. Errors use one JSON shape, for example `{"error":"User not found."}`.

## Implementation

- [UserEndpoints.cs](UserEndpoints.cs) maps the five routes. [User.cs](Models/User.cs) separates incoming fields from stored records.
- [UserStore.cs](Services/UserStore.cs) keeps records ordered by ID. A case-insensitive email index and one lock keep duplicate checks and changes atomic.
- [Program.cs](Program.cs) installs JSON error handling, token authentication and request logging in that order. The authentication middleware registers an audit callback before returning a 401. The logger records the method, path and final status without query strings, headers or payloads.
- [Development notes](COPILOT.md) describe how Microsoft Copilot helped generate and debug the implementation.

This is a loopback teaching project. It uses one shared bearer secret and volatile storage. A production service would need managed identities, per-user access controls, HTTPS and persistent storage.
