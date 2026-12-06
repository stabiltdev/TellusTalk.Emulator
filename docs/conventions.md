# Conventions

How code and tests are written here. A convention is a summary that cites its source; if this page and the code
disagree, the code is right and the page is a bug.

## Names

**Source:** code: `Stabilt.TellusTalk.Emulator.slnx`, `src/`, `tests/`

- The repository is named after the product, `TellusTalk.Emulator`; the organisation it lives in already says whose it
  is.
- Everything .NET inside it carries the company prefix, as .NET's namespace guidelines and NuGet's prefix reservation
  ask: the solution `Stabilt.TellusTalk.Emulator.slnx`, and each project, assembly, root namespace and package,
  `Stabilt.TellusTalk.Emulator[.<part>]`. A project's tests are `<project>.Tests`.
- The Aspire package is the exception for namespaces: its root namespace is `Aspire.Hosting`, and its resource lives in
  `Aspire.Hosting.ApplicationModel`, as in Aspire's own integrations, so an AppHost finds it without a `using`.
- The Testcontainers package is not: a test file needs a `using` for any module, so it keeps its own namespace,
  `Stabilt.TellusTalk.Emulator.Testcontainers`, and Testcontainers' names for its types, `…Builder` and `…Container`.
- Nor is the client package, for the same reason: it keeps its own namespace, `Stabilt.TellusTalk.Emulator.Client`.
- The container image is the repository's name in lower case with hyphens: `ghcr.io/stabiltdev/tellustalk-emulator`.

## Endpoints

**Source:** [ADR 20261115-serve-the-emulators-own-api-without-a-version](decisions/20261115-serve-the-emulators-own-api-without-a-version.md);
code: `src/Stabilt.TellusTalk.Emulator/Http/`, `tests/Stabilt.TellusTalk.Emulator.Tests/Http/EndpointConventionTests.cs`

- An endpoint is an `internal sealed class` named with an `Endpoint` suffix that implements `IEndpoint`. Its `Map` only
  wires the route, and any filters, to a `private static Handle`; `MapEndpoints` finds every one at startup, so
  `Program.cs` lists none. `EndpointConventionTests` fails on an endpoint that is not sealed or lacks the suffix.
- One file per endpoint, in the folder of the resource it serves: `Messages/`, `Replies/`, `Reports/`, `Sending/`, `Page/`. What only
  one endpoint uses, such as a small request or response record, stays in its file.
- The read API lives under `api/`, without a version: the image's version is the API's. TellusTalk's own paths,
  `send/v1` alone for now, keep TellusTalk's names, versions, status codes and headers.
- `send/v1` requires authentication; `BasicAuthenticationHandler` accepts any credentials and refuses a request without
  them with TellusTalk's own `401`. Nothing else requires it.
- Each kind of answer `send/v1` gives is a type of its own in `Sending/HttpResults/` that writes it in TellusTalk's
  form: a `TextResult` made by `Refusals`, or `SendAccepted`. Its `Handle` returns them as `Results<…>`, which so names
  every answer it gives.
- A handler marks each service it takes `[FromServices]`, though minimal APIs would infer it, so a reader tells the
  services from what the request carries.

## The read API's answers

**Source:** [ADR 20261108-follow-observed-behaviour-before-the-specification](decisions/20261108-follow-observed-behaviour-before-the-specification.md);
code: `src/Stabilt.TellusTalk.Emulator/Messages/MessageResponse.cs`, `tests/Stabilt.TellusTalk.Emulator.Tests/Api/ReadApiTests.cs`

- An answer is a `…Response` record built by a `static From(...)` from the domain object; its parts are records of their
  own in the same file, each with its own `From`. A response with a field named `From` calls its factory `Of`, as
  `ReplyResponse` does.
- An enum goes out as itself and is written as its name in camelCase by the one `JsonStringEnumConverter` in
  `Program.cs`: `MessageState.Scheduled` is `"scheduled"`.
- The read API's JSON is a contract that tests in other repositories depend on, and `ReadApiTests` pins every value. A
  change to it is deliberate, and the README's description changes with it.
- A `400` or `415` from the read API carries `ApiError`: `{"message": "..."}`. An endpoint writes its own; one the
  framework leaves empty, when it cannot bind a request, is filled by `ReadApiBadRequests`.

## Reading a send request

**Source:** [ADR 20261108-accept-what-tellustalk-accepts-and-warn-about-the-rest](decisions/20261108-accept-what-tellustalk-accepts-and-warn-about-the-rest.md),
[ADR 20261108-know-every-field-of-every-send-schema](decisions/20261108-know-every-field-of-every-send-schema.md);
code: `src/Stabilt.TellusTalk.Emulator/Sending/Reading/`, and the request it reads in `src/Stabilt.TellusTalk.Emulator/Requests/`

- Code reads a request's fields through `SendRequest.Body`, whose properties are `JsonElement`s: `Body.SmsFlash`, never
  a lookup by name. A field the request left out is `JsonValueKind.Undefined`, one sent as null is `Null`.
- A new field goes on `SendRequestBody` with its `[JsonPropertyName]`, and its shape in `SendRequestRules.Shapes` when
  the schemas fix one; what K8 refuses or the specification forbids goes in `SendRequestRules`.
- `SendRequest.Fields` holds the fields as they arrived, or as an XML or form body's were converted, unknown ones
  included, for what is shown as sent: the page's other fields and the read API's `fields`.
- What the specification forbids becomes a `Warning` with a code from `WarningCodes`, never a refusal. A refusal of the
  emulator's own begins `TellusTalk Emulator:` and says it is the emulator's limit.
- A send object the reader takes is an `Accepted`; a list of them is an `AcceptedList`, a request for each, which
  `MessageFactory` makes one job of.
- A refusal TellusTalk was seen to give is a `RefusedByTellusTalk`, answered with K8's text as `text/html`; a body its
  validator refuses is a `RefusedByValidation`, answered with the errors as `application/json`; a server error it was
  seen to give is a `FailedInTellusTalk`, answered `500` with K8's text as `text/html`.

## Time and ids

**Source:** [ADR 20261108-mint-version-1-ids-as-tellustalk-does](decisions/20261108-mint-version-1-ids-as-tellustalk-does.md);
code: `BannedSymbols.txt`, `src/Stabilt.TellusTalk.Emulator/Ids/GuidExtensions.cs`

- Time comes from the injected `TimeProvider`. `DateTime.Now`, `DateTime.UtcNow` and `DateTimeOffset.UtcNow` are banned
  and fail the Release build.
- An id is `Guid.CreateVersion1(time.GetUtcNow()).ToString("N")`: a version 1 UUID in TellusTalk's form.

## Tests

**Source:** code: `tests/Shared/Support/`, `tests/Stabilt.TellusTalk.Emulator.Testcontainers.Tests/LocalImage.cs`

- xUnit v3 on Microsoft Testing Platform, and FluentAssertions 8, used under its licence for non-commercial and
  open-source work. Run them with `dotnet test --solution Stabilt.TellusTalk.Emulator.slnx`, narrowed with `--filter-class`.
- A test of behaviour over HTTP starts the whole host with `EmulatorFactory`, whose `FakeTimeProvider` starts at
  2026-11-07 22:00 UTC and whose `Reports` catches every delivery report instead of the network. `Settings` takes host
  settings before the first request. `ReportsOverTheNetwork` sends the reports through the emulator's own HTTP handler
  instead, for a test of what that handler puts on a request.
- `EmulatorFactory` and `ReportReceiver` live in `tests/Shared/Support` and are linked into each test project that runs
  the host. The client package's tests run it in memory through them, so the package reads the server's real answers.
- The Testcontainers package's tests are the only ones that need Docker: each starts a container of its own from
  `LocalImage.Builder()`, the image built from the repository that `TELLUSTALK_EMULATOR_TEST_IMAGE` names, and is
  skipped without it. CI builds and names the image before the tests.
- A test name is the rule it pins, as a sentence: `No_number_fails_by_default`.
- The report service's timer may start after a test has moved the fake clock, so a test waiting for a report moves the
  clock a second at a time rather than in one jump.
- Before code that shapes an answer is rewritten, a test pins what the answer is; the rewrite then keeps it green.
- Numbers come from PTS's range for fiction, `+46701740605` to `+46701740699`; names and texts are invented and name no
  real person, company or product.

## Code style

**Source:** code: `.editorconfig`, `Directory.Build.props`

- LINQ is a method chain, never query syntax, with one call per line once there are two; separate conditions are
  separate `Where` calls. An assertion chain stays on one line.
- A comment says what the code cannot: a constraint, a rejected alternative, a consequence out of sight. It never
  restates a name, and it describes the code as it is, not the change that made it.
- An argument guard such as `ArgumentNullException.ThrowIfNull` belongs on a public method of a public type only.
- An interface needs a purpose: something that uses the abstraction. A class without state is static and unregistered.
- Packages are versioned centrally in `Directory.Packages.props`.
- Analyzers run in every build and fail the Release build: build `-c Release` before pushing, and keep
  `dotnet format --verify-no-changes` clean. A suppression names its reason.
