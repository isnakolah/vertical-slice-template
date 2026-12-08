# 0007: Domain events are delivered through a transactional outbox

**Status:** proposed. Nothing is implemented yet; the [Open questions](#open-questions) carry the defaults this text assumes.

## Context

Domain events work like this today, all in the code as it stands:

- An entity adds an event to `IHasDomainEvent.Events` (`ApplicationUser.Create`, `CreateFromProvider` and `Activate`). After `base.SaveChangesAsync` commits, `ApplicationDbContext.SaveChangesAsync` takes the events and calls `IEventPublisher.Publish` for each one.
- Some handlers publish directly, with no save: `PasswordForgotCommand` and `EmailConfirmResendCommand` (on purpose, so the response takes as long whether an account has the address or not), and after their save the two toggle commands, the kill switch and `UserProfileChange` (the `Invalidate*CacheEvent`s).
- The generated `GeneratedEventPublisher` starts a `Task.Run` per event, opens a scope, runs every handler of the event in parallel, catches whatever escapes and logs it, and returns at once.

That design has these problems:

1. **An event can be lost after its change commits.** The event lives only in the server's memory between the commit and the end of its `Task.Run`. A deploy, a crash or a scale-in in that window drops it: the user is created and never gets the confirmation email. Nothing records that it was lost.
2. **A failure is never retried.** `AccountEmailSender` and `SendEmailWhenUserActivatedEvent` log `EmailErrors.SendFailed` and return. One SMTP timeout means a user who can't confirm their address until they ask again, and an activation email that's never sent.
3. **Shutdown doesn't wait.** The host doesn't know about the fire-and-forget tasks, so it stops them mid-handler.
4. **Handlers can't report failure as a value.** `INotificationHandler.Handle` returns `Task`, so a handler can only log or throw. That's at odds with the errors-as-values rule, and it's why the senders swallow their errors.
5. **Events hold entities.** `UserCreatedEvent(ApplicationUser User)` and `UserActivatedEvent` carry the tracked entity into another thread and scope. The handlers already reload the user by ID because the reference can't be trusted there. An event that holds an entity also can't be stored.
6. **The cache events don't belong here.** `Invalidate*CacheEvent` handlers increment a counter in `UserCacheVersionInMemoryStore`, a per-server singleton. Running that on a background task only adds a window in which the server serves stale cached answers after its own write.

## Decision

An event raised during a save is written, in the **same transaction** as the change, to an `OutboxMessage` table. A background dispatcher on every server claims due messages, runs their handlers in a fresh scope, and marks each message done, retries it with backoff, or dead-letters it. Delivery is **at least once**: a handler may run more than once for one event, never zero times once its change has committed.

```
 request path                                          every server
 ────────────                                          ────────────
 Handler                                               OutboxDispatcher (BackgroundService)
   │  entity.Raise(...) or outbox.Enqueue(event)         │  wakes on a local signal, or every PollInterval
   ▼                                                     ▼
 ApplicationDbContext.SaveChangesAsync                 claim up to BatchSize due rows
   │  BEGIN TRAN                                         │  UPDATE TOP(n) … WITH (READPAST, UPDLOCK, ROWLOCK)
   │  save the entities (IDs assigned)                   │  SET LockedUntil = now + Lease  OUTPUT …
   │  build each event, serialize, add OutboxMessage     ▼
   │  save the outbox rows                             per message, in its own scope:
   │  COMMIT                                             │  run each handler not yet in CompletedHandlers
   ▼                                                     │  null      → record the handler as done
 signal the local dispatcher ──────────────────────►     │  error     → retryable? backoff : dead-letter
                                                         ▼
                                                       all done → ProcessedOn = now
```

### 1. Events are stored values with stable keys

- An event is a `sealed record` of values: strong IDs, strings, numbers, enums, dates. A member that is an entity (`IBaseEntity`), a delegate, a stream or a type the serializer can't round-trip is a build error (new diagnostic). `UserCreatedEvent(ApplicationUser User)` becomes `UserCreatedEvent(ApplicationUserId UserId)`; `UserActivatedEvent` likewise.
- Each event declares a stored key: `[Event(EventKeys.UserManagement.UserCreated)]`, a `const` in `Features.<Feature>/EventKeys.cs`, following the same rules as feature keys (`ELG024`'s pattern): a constant, never a literal, never derived from a class or namespace name, never changed once shipped. The key, not the CLR type name, is what the row stores, so renaming or moving the record never strands pending messages.
- An event's shape may only grow: a new member needs a default, so rows written by the previous version still deserialize. Removing or retyping a member means a new event with a new key, and the old one kept until its rows have drained.
- An entity can't build an event before the database has given it an ID, so it raises a factory instead: `Raise(() => new UserCreatedEvent(Id))`. The context calls it after the first save, when `Id` is set. `IHasDomainEvent.Events` becomes the list of these factories.

### 2. The row commits with the change

- `ApplicationDbContext.SaveChangesAsync` does what it does today, then, **only when the save raised events**, opens a transaction (or joins the caller's), saves the entities, builds each event from its factory, serializes it, adds one `OutboxMessage` per event, saves again and commits. A save that raises no event — almost every save — costs exactly what it costs today.
- A handler with nothing to save, or whose event isn't about one entity, enqueues directly: `outbox.Enqueue(new PasswordResetRequestedEvent(email))`, then `SaveChangesOrErrorAsync`. `IOutbox` adds to the same context, so the row commits with whatever else that save holds.
- If the outbox insert fails, the whole save fails and returns the same `SaveErrors` it would today. There's no state in which the change committed and the event didn't.
- After the commit, the context signals the local dispatcher, so on the server that made the change delivery starts within milliseconds rather than at the next poll.
- `IEventPublisher`, `GeneratedEventPublisher` and its `Task.Run` are deleted. Nothing in the app runs a handler fire-and-forget any more.

### 3. The `OutboxMessage` row

| Column | Type | Purpose |
|---|---|---|
| `Id` | `uniqueidentifier`, sequential (v7) | Primary key; handlers can use it as an idempotency key |
| `EventKey` | `nvarchar(256)` | The event's stored key |
| `Payload` | `nvarchar(max)` | The event as JSON |
| `OccurredOn` | `datetime2` | When the change committed |
| `NextAttemptOn` | `datetime2` | When it may next be claimed; `OccurredOn` at first |
| `Attempts` | `int` | Completed attempts |
| `CompletedHandlers` | `nvarchar(max)` | Handlers that have succeeded, so a retry runs only the rest |
| `LockedUntil`, `LockedBy` | `datetime2?`, `nvarchar(128)?` | The claim's lease and the server holding it |
| `ProcessedOn` | `datetime2?` | Set when every handler has succeeded |
| `DeadOn`, `LastErrorCode` | `datetime2?`, `nvarchar(128)?` | Set when it's given up; the last error's `Code`, never its message or payload |
| `TraceParent` | `varchar(55)?` | The W3C trace context of the request that raised it |

One filtered index, `(NextAttemptOn) WHERE ProcessedOn IS NULL AND DeadOn IS NULL`, serves the claim query, so its cost stays flat however many processed rows the table holds.

The row isn't an `IBaseEntity`: it has no audit fields, no soft delete and no tenant, and the query filters don't apply to it.

### 4. The dispatcher

- `OutboxDispatcher` is a `BackgroundService` on every server. It wakes on the local signal or every `Outbox:PollInterval` (default 2 seconds), and claims up to `Outbox:BatchSize` (default 20) due rows in one statement: `UPDATE TOP(@n) … WITH (READPAST, UPDLOCK, ROWLOCK) SET LockedUntil = @leaseEnd, LockedBy = @server OUTPUT inserted.* WHERE <due> AND (LockedUntil IS NULL OR LockedUntil < @now)`. `READPAST` lets servers claim different rows without waiting on each other; a server that dies mid-batch loses its lease after `Outbox:Lease` (default 5 minutes) and another server claims those rows.
- Each message runs in its own DI scope, so handlers don't share a `DbContext`. Its handlers run one after another, in a stable order, each one skipped if `CompletedHandlers` already has it. A handler is named in `CompletedHandlers` by its type's full name; renaming a handler while it has pending messages makes it run once more for them, which at-least-once already allows.
- After the handlers, one `UPDATE` records the result: `ProcessedOn` when all succeeded; otherwise `Attempts + 1`, the completed handlers, `LastErrorCode`, a cleared lease and `NextAttemptOn = now + backoff`.
- **Backoff:** exponential from 5 seconds, doubling, capped at 30 minutes, with full jitter. After `Outbox:MaxAttempts` (default 10, about 2½ hours of trying) the message is dead: `DeadOn` set, logged at error level with the message ID, event key, handler and error code.
- Shutdown stops claiming, lets running handlers finish within the host's shutdown timeout and records what finished. What didn't is picked up again when its lease expires.
- The dispatcher has no signed-in user. A tenant-filtered query in a handler therefore throws, as it does in any background job today, until it opts out of `QueryFilters.Tenant` by name. Saves a handler makes are stamped with no user, as today.
- The request's trace continues: the dispatcher starts an `Activity` linked to `TraceParent` and opens a log scope with the message ID and event key.

### 5. Handlers return errors as values

```csharp
public interface INotificationHandler<in TEvent> where TEvent : INotification
{
    /// <summary>Null when done. An error means not done: the dispatcher retries or dead-letters by its kind.</summary>
    Task<Error?> Handle(TEvent notification, CancellationToken cancellationToken);
}
```

- **Retried:** `UnavailableError` and `UnexpectedError`, such as `EmailErrors.SendFailed`, `EmailErrors.NotConfigured` and `PersistenceErrors.SaveFailed`.
- **Dead at once:** every other kind. A `ValidationError` like `EmailErrors.RecipientInvalid` or a `NotFoundError` won't change on retry.
- A handler that treats an outcome as success returns null for it, as the handlers do today when the user no longer exists or is already verified.
- An exception that escapes a handler is a bug, not a way to report failure. The dispatcher is a boundary like `ExceptionHandlingFilter`: it catches it, logs it and treats it as `UnexpectedError` (retried).
- `AccountEmailSender` and `SendEmailWhenUserActivatedEvent` return their `SaveErrors` and `SendEmailErrors` instead of logging and returning, so a failed send is retried.
- A handler that needs the message ID (to dedupe with an email provider, say) or the attempt number injects the scoped `IDeliveryContext`.

**Handlers must be idempotent, or tolerate running twice.** The cases today:

| Handler | Run twice means | Accepted? |
|---|---|---|
| `SendEmailConfirmationWhenUserCreatedEventHandler`, `SendEmailConfirmationWhenRequestedEventHandler`, `SendPasswordResetWhenRequestedEventHandler` | A second email with a new token. Issuing a token replaces earlier ones, so the first email's link stops working; the newest works. | Yes. A send that times out after the server accepted it is the only way to get here. |
| `SendEmailWhenUserActivatedEvent` | A second "activated" email | Yes |
| `SendActivationRequestWhenUserCreatedEventHandler` | A second log line | Yes |

### 6. What stays in-process

The `Invalidate*CacheEvent`s and their handlers are deleted. The four places that publish them call `ICacheVersionStore` directly after their save succeeds: an in-memory increment that can't fail, done before the response, so the server that made a change never answers from its stale cache. Getting other servers to drop their cached answers is the caching work's problem, as ADR 0005 already says, and is solved the way feature flags were (a version row read on a poll), not by a queue that one server consumes.

A rule for later events: if the work must happen even when this server dies right after the commit, it's an outbox event. If it only adjusts this server's memory, it's a direct call after the save.

### 7. Housekeeping

- Processed rows are deleted after `Outbox:RetainProcessed` (default 7 days), by the dispatcher in small batches once an hour. Their payloads are cleared as soon as they're processed: `PasswordResetRequestedEvent` holds an email address, which shouldn't sit in a table for a week.
- Dead rows are kept, payload included, until someone acts on them. A `requeue-outbox` command, run like `grant-system-admin`, resets `DeadOn`, `Attempts` and `NextAttemptOn` for the IDs or event key it's given. An admin endpoint for dead messages is not part of this decision.
- Logged and exported as metrics: due messages, the age of the oldest one, dead messages, attempts and outcomes per event key. `/health/ready` doesn't change: a backlog of email isn't a reason to take a server out of rotation.

### Where the code lives

The kernel gets what any app with events would want unchanged: `INotification`, the new `INotificationHandler`, `[Event]`, `IOutbox`, `IDeliveryContext` and the retry rule (error kind → retry or dead, the backoff curve) as a pure function. The generator replaces `GeneratedEventPublisher` with a generated event registry (event key → type, serializer, the handlers to run) and reports the new diagnostics. The `OutboxMessage` entity, its migration, the `SaveChangesAsync` change, the SQL Server claim query, the dispatcher and the cleanup stay in `apps/api`, because they know this app's database. They move to the kernel when a second app with a database wants them, behind a store interface.

## Client-visible contract

No endpoint is added or removed, and no request or success schema changes.

| Endpoint | Change in this ADR |
|---|---|
| `POST api/v1/auth/password/forgot`, `POST api/v1/auth/email/resend` | They now write an outbox row before answering, so they can fail: a 500 `server.error` (from `PersistenceErrors.SaveFailed`) joins their documented responses, and `contracts/openapi/api.json` changes. They still answer 204 whether or not an account has the address, and still take the same time either way: both paths write one row. |
| Every endpoint whose save raises an event (user creation, sign-up, provider sign-in, activation) | No schema change. They can now fail if the outbox row can't be written, with the same errors their save already documents. |
| Emails those endpoints trigger | Sent within moments on the server that made the change, and at most `PollInterval` later when that server dies first. A failed send is retried for about 2½ hours instead of being dropped. A user may, rarely, get the same email twice. |

## Migration

Each stage is one issue, refined as `AGENTS.md` describes, and leaves the build green.

1. **Events as values.** Event keys and `[Event]`, the diagnostics, entity-free events raised through factories, and the new `Handle` signature with the senders returning their errors. The in-memory publisher stays for now, discarding returned errors with a log, so behaviour doesn't change yet.
2. **Outbox.** The table and migration, the transactional write in `SaveChangesAsync`, `IOutbox` for the two anonymous commands, the dispatcher with claim, retry, backoff and dead-letter, and the local signal. `IEventPublisher` and `GeneratedEventPublisher` are deleted.
3. **Cache invalidation in-process.** Delete the `Invalidate*CacheEvent`s; call `ICacheVersionStore` after the save. (Independent of 1–2; can go first.)
4. **Operations.** Payload clearing and retention, `requeue-outbox`, metrics and the trace link.

## Verification

- **Atomicity:** a save whose outbox insert fails (forced by an interceptor) leaves neither the entity nor the row; a save whose entity insert fails leaves no row.
- **No loss:** create a user, stop the host before the dispatcher runs, start a new host on the same database: the confirmation email is sent once.
- **Retry:** an email service that fails twice then succeeds gives one email, `Attempts = 2`, `ProcessedOn` set. One that always fails gives `DeadOn` after `MaxAttempts`, logged with its code. A `ValidationError` is dead after one attempt.
- **Partial success:** with two handlers where the second fails once, the first runs exactly once and the second twice.
- **Competing servers:** two `WebApplicationFactory` hosts on one SQL Server database and 200 events: every event processed exactly once when nothing fails, none by both servers.
- **Lease recovery:** a claimed row whose lease has expired is claimed and processed by another server.
- **Constant time:** `password/forgot` issues the same database commands for a known and an unknown address.
- **Diagnostics:** an event holding an entity, an event without a key, a literal key and a duplicate key each fail the build with their diagnostic; renaming an event record with a pending row still delivers it.
- **Deterministic tests:** tests drain the outbox with `IOutboxDispatcher.DrainAsync()` instead of waiting, replacing `RecordingEmailService.WaitForAsync`'s polling.

## Consequences

- An event survives crashes, deploys and SMTP outages, and each failure is retried and then visible, instead of logged once and forgotten.
- Saves that raise events take one more round trip and an explicit transaction. Other saves are unchanged.
- One more table, one more background service, and a backlog to watch.
- Handlers must tolerate running twice. Today's do, with the duplicate-email caveat above.
- The claim query is SQL Server's. The in-memory provider, used in tests and `DevDatabase__Provider=inmemory`, gets a plain query in its place, which is safe because it only ever has one process.
- The anonymous email endpoints write to the database on every call. They're rate-limited (`[PasswordRateLimited]`), and retention bounds the rows.
- If `EnableRetryOnFailure` is ever turned on, the transaction in `SaveChangesAsync` has to run inside the execution strategy.

## Alternatives considered

- **Keep `Task.Run` and add retries in memory (Polly).** Fixes problem 2 only: a crash still loses the event and its retries.
- **Wolverine with its EF Core outbox.** Mature, with durable inbox and outbox and SQL Server support, and the design closest to this one. It brings its own handler discovery and pipeline, which would sit beside the generated pipelines, and its error model is exceptions with policies, against ET0001–ET0015. We borrow its ideas: leased claims, a local wake-up, retry by failure kind.
- **MassTransit's EF Core outbox.** Needs a transport even when everything runs in one process, and from v9 it's commercially licensed.
- **DotNetCore.CAP.** An outbox with publish/subscribe by topic name. It's built around a broker, its subscribers are discovered by attribute at runtime, and failures are exceptions.
- **Hangfire.** A job queue, not an outbox: its enqueue isn't part of the EF transaction without `TransactionScope`, and it adds its own schema and dashboard for what is a dozen lines of claim and retry.
- **One row per (event, handler).** Retries per handler without `CompletedHandlers`, but needs a stored key per handler, and a handler added later never sees events already written. Tracking completed handlers on one row gets the first without the second.
- **A broker (Service Bus, RabbitMQ) now.** Nothing outside this app consumes the events. When something does, publishing to the broker is one more handler on the outbox, which keeps the delivery guarantee end to end.

## Open questions

Each default below is assumed by the text above and can change without changing the design.

1. **Broker now or later?** Later: no app outside `apps/api` consumes events today.
2. **Defaults:** `PollInterval` 2 s, `BatchSize` 20, `Lease` 5 min, `MaxAttempts` 10 with backoff from 5 s doubling to a 30 min cap, `RetainProcessed` 7 days.
3. **Ordering.** None guaranteed, between events or between servers. No handler today depends on order. A future need for per-entity order would add an ordering key and claim only the oldest due row per key.
4. **Acting user.** The dispatcher runs with no signed-in user. Storing the raising user on the row and running the handlers as them would stamp audit fields, but would also let a deactivated user's events act with their rights; not done.
5. **Dead-letter surface.** A command (`requeue-outbox`) now; an admin endpoint only if operators need one.
