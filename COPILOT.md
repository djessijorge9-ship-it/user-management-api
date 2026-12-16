# Development and debugging notes

Microsoft Copilot was used in a sequence of coding and debugging conversations. ChatGPT/Codex assisted with adapting the suggestions, implementing the API, writing and running the tests, and documenting the results. The application itself makes no calls to an AI service.

## 1. Scaffold the endpoints

Copilot proposed an ASP.NET Core Minimal API with a reusable host, a separate input record, all five user routes, and a 201 response with a Location header. The final project splits the handlers, store and middleware into separate files. The test runner uses the same host as the application.

## 2. Debug the scaffold

| Observed problem | Change and verification |
| --- | --- |
| The initial update switch used static readonly result objects as constant patterns. A small .NET 8 reproduction failed with CS9135. | Copilot explained the constant-pattern rule. The update now returns a status enum and an optional user. The Release build passes with warnings treated as errors. |
| The first draft checked for an existing email before trimming and inserted the record separately. Two requests could both pass the check. | Copilot suggested one lock and a case-insensitive index. The implementation trims first and checks uniqueness inside the write. Twelve concurrent requests with variants of the same email produced one 201, eleven 409s and one stored record. |
| The initial validation checked only for blank input, and the list handler silently adjusted invalid page sizes. | Copilot suggested stricter validation and client errors. The app checks name length, email syntax, domain and page limits. Tests cover malformed JSON, invalid query values and unchanged records after failed updates. |
| GET sorted the full collection for every request. | Copilot suggested an ordered collection. The current store copies only the requested page under the lock. Large offsets still require walking earlier entries. |

## 3. Debug middleware order

Copilot generated examples of exception handling, bearer validation and structured logging. Its first logging example used an inner finally block. A rejected token skips that middleware entirely, and an exception can unwind through it before the outer handler sets the 500 status.

A follow-up review with Copilot identified a response-start callback and an explicit audit path for authentication failures. The final code registers the same callback in the normal and rejected paths and guards against repeated registration. The integration tests check that 200, 401 and 500 responses are audited once and that the token and query data stay out of the audit. Only the test host maps the deliberate exception route.
