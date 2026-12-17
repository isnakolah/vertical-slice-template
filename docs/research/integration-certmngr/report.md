# What to take from IntegrationCertmngr

IntegrationCertmngr is a .NET 10 product built from an API, a BFF, a React frontend and an Aspire AppHost, with Azure Service Bus between them. It was read, not built or run. Paths to it are relative to its `source/backend/` unless shown otherwise. Each item below says what it does there, why it's good, and how it would fit this template. Many of its patterns throw exceptions. Here they become `Error` values behind an `[ErrorAdapter]`, as AGENTS.md requires.

It is strongest in operations: the outbox relay, telemetry, failure tests and dead-letter tooling. It is weak in domain modelling (entities with no behaviour), deduplication of incoming events, and keeping personal data out of logs. The [Avoid](#avoid) list covers those.

## Take now

These fit the template as it is today, with no broker, BFF or frontend.

### 1. Outbox details for ADR 0007

**Where it lives:**
- `api/…Api.Business/Services/Messaging/OutboxPublisher.cs`
- `api/…Integration.PostgreSql/Repositories/OutboxRepository.cs:15-52`
- `…/Interceptors/ForUpdateSkipLockedInterceptor.cs`
- `api/…Api/Workers/OutboxRelayWorker.cs`

Their outbox works much like [ADR 0007](../../adr/0007-transactional-outbox.md). These details are worth writing into it:

- **Order within a key.** A row is claimed only when no older unsent row has the same `SessionId`. This is the design that [open question 3](../../adr/0007-transactional-outbox.md#L197) leaves for later, and it costs one `NOT EXISTS` in the claim query.
  ```csharp
  .Where(m => !db.OutboxMessages.Any(older =>
      older.SessionId != null && older.SessionId == m.SessionId
      && older.SentAt == null && older.Id < m.Id))
  ```
- **The message id is set when the row is written.** Every retry carries the same id, so a later broker or inbox can drop duplicates.
- **The payload is stored as text,** "so the sent bytes are the bytes that were written". Headers must be strings, and anything else is refused when the row is written.
- **Indexes are partial** (`WHERE sent_at IS NULL`), and sent rows are deleted after a retention period.
- **SQL hints come from tagged queries.** `TagWith("ForUpdateSkipLocked")` plus a `DbCommandInterceptor` appends `FOR UPDATE SKIP LOCKED`. It throws when no transaction is open, because a lock without one protects nothing. This is a clean way to add per-database hints such as `READPAST` or `UPDLOCK` without raw SQL. Here the adapter would return an error, not throw.
- **One thing we should not copy.** Their relay never gives up on a row, because later rows in the same session depend on it. It logs at Error on every attempt instead. That rule is only right with ordering. Our ADR dead-letters after `MaxAttempts`, and that should stay as the default unless an ordering key is set.

### 2. Failure-injection tests for persistence

**Where it lives:** `tests/…Api.IntegrationTests/Persistence/LostCommitAcknowledgementInterceptor.cs`, `FailingCommitInterceptor.cs`, `TransactionRunnerShould.cs`, `OutboxShould.cs:90-202`

- One `DbTransactionInterceptor` throws *after* the commit succeeds. This simulates a lost commit acknowledgement, which is the hard case for retrying.
- Another fails the commit itself.
- The outbox tests run two relays at once and check that no row is sent twice and order is kept.

When the outbox lands, these are the tests that prove its claims. They also test `SaveChangesOrErrorAsync` under retry.

Also worth taking: **a save that is safe to retry** (`api/…Integration.PostgreSql/TransactionRunner.cs:7-61`).
- It runs inside `CreateExecutionStrategy().ExecuteAsync`.
- It saves with `acceptAllChangesOnSuccess: false` and calls `AcceptAllChanges()` only after the commit.
- It rolls tracked entities back to their original values between attempts.
- It refuses to start when the context already has unsaved changes.

This matters as soon as `EnableRetryOnFailure` meets an explicit transaction, which is the outbox write.

### 3. Real-database tests with Testcontainers

**Where it lives:** `tests/…Api.IntegrationTests/Infrastructure/DatabaseFixture.cs`, `ApiFactory.cs:73-86`

- **One container per run.** xUnit v3 `[assembly: AssemblyFixture(typeof(DatabaseFixture))]` starts one Postgres for the whole run. It stores data in memory (tmpfs) and migrates once, before any host starts.
- **No reset between tests.** Each test works under a fresh organisation id, so no test sees another's rows, and Respawn isn't needed.
- **One host per class.** Each test class shares a host. `Reset()` restores the fakes and empties the caches before each test.

Today the database tests here run only when `DATABASE_TESTS_CONNECTION` is set. With Testcontainers they would run on every `dotnet test` where Docker is available, and skip otherwise. Our tenant model already supports isolating data by organisation.

### 4. Migration data tests

**Where it lives:** `tests/…/Persistence/AddScopeAuditsMigrationShould.cs:20-45,138-144`

1. Create a throwaway database.
2. Migrate to the migration *before* the one under test.
3. Insert rows the old schema allows, with raw SQL.
4. Run `IMigrator.MigrateAsync(target)` and check the backfill.
5. Drop the database `WITH (FORCE)`.

The template has nothing that tests a migration that moves data. This pattern would sit next to the migration tests that already live in `Database/`.

### 5. Telemetry and HTTP resilience defaults

**Where it lives:** `common/…ServiceDefaults/`

The template has no OpenTelemetry and no `HttpClient` resilience. These are the pieces worth copying:

- **The OTLP exporter turns on only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set.** Health probes are left out of tracing.
- **Span processors run before export:**
  - `NpgsqlQueryTextActivityProcessor` removes `db.query.text`, so no SQL or values leave the process.
  - `HttpStatusCodeSuccessProcessor` marks 400 and 422 as Ok, so validation failures don't count as errors.
  - Readiness probes run inside `SuppressInstrumentationScope`, so health polling creates no spans.
- **`HttpClientResilienceExtensions.cs:40-62` applies `AddStandardResilienceHandler` to every client.**
  - Timeouts were sized from a load test.
  - Any value can be overridden from a config section, which is read only when it exists.
  - `Retry.DisableForUnsafeHttpMethods()` means a slow POST is never sent twice.
  - `Common.UnitTests/…/HttpClientResilienceExtensionsShould.cs:61-95` checks that with a counting handler: a GET is tried 4 times, a POST once.
- **Correlation id.**
  - A middleware takes `X-Correlation-ID` from the request or falls back to the trace id.
  - It puts the id on the response, the span and the log scope.
  - A delegating handler forwards it on outgoing calls.
  - Unlike theirs, ours should limit and sanitise the incoming header.

This fits the kernel if it stays free of EF Core: an `AddVerticalSliceTelemetry()` beside `AddVerticalSliceKernel()`. Polly's `ExecutionRejectedException` and `HttpRequestException` would map to our existing `UnavailableError` (503 with `Retry-After`) in the `[ErrorAdapter]` that `OAuthHttp` already uses, and to nothing more general.

### 6. Health checks built from probes, and options checked at startup

**Probe-based health checks** (`api/…Api/Infrastructure/DependencyProbeHealthChecks.cs`)
- Each capability registers an `IDependencyHealthProbe`.
- An `IConfigureOptions<HealthCheckServiceOptions>` turns every probe into a health check.
- `IsCritical` decides whether a failure is Unhealthy (503) or Degraded (still 200).
- Each probe has its own timeout.

This would extend `/health/ready`, which today waits only on the feature-flag snapshot, to the database, Redis once it's wired, and SMTP. The new capabilities don't need to touch one central list.

**Options validated at startup** (`api/…Api.Business/ServiceCollectionExtensions.cs:18-54`)
- Options use `.Validate(…, "message").ValidateOnStart()`.
- Each message says what goes wrong if the value is bad, for example "an empty list would silently stop every standard change from regenerating".
- `Web.IntegrationTests/Configuration/ExternalUrlsOptionsShould.cs:23-60` sets a bad value and checks that startup fails naming the key.

No options in this template are checked at startup.

### 7. Rules about the compiled code

**Where it lives:** `tests/…Architecture.Tests/BusinessClockShould.cs`, `LoggerMessageEventIdsShould.cs`

- **No direct clock reads.** Mono.Cecil scans the IL of the business assemblies and fails on any read of `DateTime.UtcNow` or `DateTimeOffset.Now`. Coverlet's instrumentation is allowed.
- **Unique log event ids.** A test checks that every `[LoggerMessage]` EventId is unique across all assemblies. Each id range is reserved in `source/.eventids.md`, and alerts and runbooks refer to those ids.

The template already has [`UtcNowService`](../../../packages/dotnet/VerticalSlice.Kernel/Clock/UtcNowService.cs#L4). It also owns a Roslyn generator, so these rules fit better as **analyzer diagnostics** than as IL tests: an `ELG` rule against `DateTime.UtcNow`, `DateTimeOffset.Now` and `new HttpClient()` in `Features.*`. That reports the problem at the line, where AGENTS.md says rules belong.

### 8. Business date for tests

**Where it lives:** `common/…Common.Business/Services/Time/TestDateMiddleware.cs`, `common/…Common/Time/TestDatePropagationHandler.cs`

- An `X-Test-Date` header sets the business date for one request.
- It is honoured only when the `IsTestEndpointsEnabled` feature flag is on.
- It is forwarded only to the app's own services, never to third parties.

With our feature flags and `IDateTimeService`, this lets Postman journeys test expiry, such as tokens, reset links and the outbox `ExpiresOn`, without waiting. The flag must be off by default and impossible to turn on in Production.

## Take when the template grows

### When a broker or event consumer arrives

- **The consumer sorts every failure** (`api/…Messaging/ServiceBusListener.cs:147-238`).
  - It parses the message as a CloudEvent.
  - It checks the event type against an allowlist from config.
  - It dispatches in a fresh scope.
  - It dead-letters bad JSON and unknown types, each with a named reason.
  - Retryable failures are re-queued with backoff and a retry count. Permanent failures are dead-lettered at once.

  For us that means a retryable or permanent `Error` kind, not exception types.
- **A test that the event lists match** (`tests/…/OrganizationsEventAllowlistShould.cs:24-54`). The processors, the published constants and the allowlist in `appsettings` must agree. An allowlisted type with no processor loops until the broker dead-letters it.
- **Versioned events** (`EventProcessors/Certificates/CertificateEventProcessor.cs`). One processor per `*.v1` and `*.v2` type, both mapping to one internal record through a generic base. This fits the "a new shape means a new key" rule in ADR 0007.
- **Dead-letter tool** (`tools/Ra.CertificationManager.DeadLetters/`, README runbook).
  - `inspect` reads without locking.
  - `replay` is a dry run by default.
  - It reports each message as one result: `Replayed`, `WouldReplay`, `SendFailed`, `SentNotRemoved`, `NotFound` or `Ambiguous`.
  - It stamps `ReplayedFrom*` properties on the copy and exits non-zero when anything failed.
  - The README maps each dead-letter reason to its action.

  This is a model for ADR 0007's `requeue-outbox` command.
- **Drop-folder event simulator** (`tools/…EventProducer.Simulator/`). One folder per topic; drop a JSON file and it is published. The file then moves to `Processed/` or `Failed/`. A `FileSystemWatcher` with a sweep as fallback catches new files.
- **One health probe per subscription**, and a span processor that stops empty receive polls from being recorded.
- **Our own gap to close first:** they have no inbox, so incoming events aren't deduplicated. Add one.

### When an Aspire AppHost replaces docker-compose

**Where it lives:** `IntegrationCertmngr/source/aspire/Program.cs`

- The Service Bus emulator declares its topics in code.
- Postgres has a fixed host port, so the EF design-time factories keep working.
- Azurite's image version is pinned.
- `WaitFor` and `WaitForCompletion` set the start order, including a one-shot dev-certificate export.
- `AZURE_TOKEN_CREDENTIALS=dev` stops `DefaultAzureCredential` from waiting on managed identity.
- The simulator is referenced only in Debug builds.

### When a BFF or frontend arrives

- **Sign-in and tokens** (`bff/…Web/Program.cs:53-60`, `Infrastructure/SecurityServiceCollectionExtensions.cs`, `RejectSessionCookieWhenAccountNotInCacheEvents.cs`)
  - Two OIDC schemes sign into one `__Host-session` cookie.
  - Tokens stay in a server-side MSAL cache.
  - The cookie is rejected when the cache has lost the account.
- **Requests from the SPA**
  - The SPA gets its CSRF token from `/auth/me`.
  - `/auth/login` checks that `returnUrl` is local.
  - Logout sends `Clear-Site-Data`.
- **The BFF calls the API through typed use cases, not a proxy.** It forwards the API's ProblemDetails, including `Retry-After`.
- **Integration tests go through the generated client** (`tests/…/Infrastructure/ApiFactory.cs:446-488`). Every test also checks that the client and the contract agree.
- **Endpoint tests run once per kind of caller,** through `TheoryData<TestIdp>`.

### CI and release

**Where it lives:** `IntegrationCertmngr/pipelines/`

- **Versions** come from MinVer and git tags. An untagged build adds `.g<sha>`.
- **The image is built once** and promoted to each environment by digest.
- **Production releases check that:**
  - the tag points at HEAD and equals `v$version`;
  - the commit is on `main`;
  - Trivy finds no unfixed HIGH issues.
- **Values reach scripts through `env:`,** never inline `$(...)`.
- **Migrations go through plan, review and apply:**
  1. Plan: the pending SQL is written to the run summary.
  2. Review: a person approves it.
  3. Apply: the bundles run, after checking that the last migration hasn't moved since the plan.

### Agent instructions

- **The deletion check** (their `CLAUDE.md:166-174`). If you delete the logic under test and the test still passes, the test is worthless. This is one line worth adding to AGENTS.md's Tests rule.
- **`.claude/skills/pre-review/SKILL.md`**
  - Two phases: a read-only review, then fix only what the user picks.
  - It lists every new flag and call site before writing any finding.
  - It treats claims in commit messages as hypotheses to check.

  AGENTS.md asks for instructions that work in any tool, so this would go in as a plain repository document.

## Avoid

- **Entities with only public setters, and rules in extension methods.** `ChangeStatus` doesn't check whether the transition is allowed.
- **The audit interceptor groups changes by entity *type*.** Several rows of one type merge into one audit row with the wrong `EntityId` (`AuditSaveChangesInterceptor.cs:119-149`). If we copy the audit pattern, group by entity instance. It is otherwise good: field-level diffs written by a separate `AuditDbContext` that joins the change's transaction.
- **Every domain error mapped to 422,** whatever its status, and `Location: /` on created responses.
- **Full event bodies and payloads logged at Information.** `ShowPII` is on in Development.
- **No inbox and no deduplication by message id,** despite at-least-once delivery and a replay tool.
- **A worker that stops the whole app** with `StopApplication()` when it stops.
- **Build settings.** No `TreatWarningsAsErrors`, even with `AnalysisMode=All`. Six separate `Directory.Packages.props` files.
- **NSwag configs copied between projects** that have drifted (the nullable settings differ). Code generation must be run in a fixed order by hand.
- **A 668-line test factory.** FakeItEasy referenced by a production project. FluentAssertions 8 referenced with no assertions using it.
- **A middleware that rewrites response bodies** to localise validation details.

## Suggested order

1. Add to ADR 0007: the ordering key, a message id fixed at write time, partial indexes, tagged-query lock hints, and the failure-injection tests (items 1 and 2).
2. Add an analyzer rule for clock and `HttpClient` use in features (item 7).
3. Add `ValidateOnStart` with startup tests, and probe-based readiness checks (item 6).
4. Add telemetry and resilience defaults in the kernel (item 5).
5. Move the real-database tests to Testcontainers and add migration data tests (items 3 and 4).
6. Add the test-date header behind a feature flag (item 8).
