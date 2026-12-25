# Validation

How this API checks what clients send, and how to add, change, extend and test those checks. No library: the
rules are plain C# on the request or DTO, and a source generator writes the code that runs them.

**Contents:**
1. [The short version](#the-short-version)
2. [Where each check belongs](#where-each-check-belongs)
3. [What happens on a request](#what-happens-on-a-request)
4. [Writing rules](#writing-rules)
5. [Built-in rules](#built-in-rules)
6. [Messages, labels and keys](#messages-labels-and-keys)
7. [Nested objects, collections and request bodies](#nested-objects-collections-and-request-bodies)
8. [Checks the database decides: 404 and 409](#checks-the-database-decides-404-and-409)
9. [What clients receive](#what-clients-receive)
10. [Extending it](#extending-it)
11. [Validating outside HTTP](#validating-outside-http)
12. [Testing](#testing)
13. [Performance](#performance)
14. [Troubleshooting](#troubleshooting)
15. [Coming from FluentValidation](#coming-from-fluentvalidation)
16. [Files](#files)

## The short version

```csharp
public sealed record TodoCreateDTO : IValidatable
{
    public string Title { get; init; } = "";
    public string? Notes { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Title).NotEmpty().MaxLength(TodoLimits.TitleMaxLength);   // "Title must not be empty."
        rules.For(Notes).MaxLength(TodoLimits.NotesMaxLength);              // optional: checked only when given
    }
}
```

Implement `IValidatable` on the DTO and build. That's all. The endpoint now returns a 400 with
`{ "errors": { "title": ["Title must not be empty."] } }` when the rule fails, and its OpenAPI entry documents that
400. There's nothing to register.

## Where each check belongs

| The check | Where it goes | Response |
|---|---|---|
| The shape of one value: required, length, format, range, enum | `Validate` on the DTO that holds it | 400 |
| Several values together: an end date after a start date, a confirmation matching a password | `Validate` on the DTO that holds both | 400 |
| A route or query value, such as an ID that mustn't be empty | `Validate` on the request record (add `IValidatable` to it) | 400 |
| Whether something exists: the user, the permission, the organization | The handler | 404 |
| Whether a value is free: a taken email, slug or name | The handler | 409 |
| Whether the caller may do this | The handler's query, or `[Authorize]` | 404 (so outsiders can't probe IDs) or 401/403 |

`Validate` never touches the database or services. It runs before the handler, on every request, and in tests with
no setup, so it has to be cheap and certain. Anything that needs data is the handler's job (see
[Checks the database decides](#checks-the-database-decides-404-and-409)).

## What happens on a request

```
HTTP request
  → model binding (route, query, body)
  → ExceptionHandlingFilter        turns known exceptions into responses
    → ValidationFilter<TRequest>   Validation.Check(request): 400 if any rule fails, handler never runs
    → FeatureGateFilter
      → IRequestPipeline.Send
        → ValidationStep           the same check, for requests sent in-process (returns RequestErrors.Invalid → 400)
        → CachingStep
          → handler                404s and 409s for checks that need data
```

- `ValidationFilter` and `ValidationStep` only wrap a request that has rules: the request is `IValidatable`, or holds
  a member that is, at any depth. That's decided at build time (`[AppliesWhenValidated]`), so a request with no rules
  pays nothing.
- Both run the same generated validator, so a request sent from another handler is checked exactly like one sent
  over HTTP.
- The clock rules compare against comes from `IDateTimeService`, so tests can fix it.

## Writing rules

A rule starts with `rules.For(value)`, then chains checks. The field's name comes from the expression you pass, so
`rules.For(FirstName)` is reported as `firstName`, and its messages begin "First name".

```csharp
public void Validate(Rules rules)
{
    // A chain stops at its first failure, so a field gets one clear error.
    rules.For(FirstName).NotEmpty().MaxLength(50);

    // label: when the property name doesn't read well in a sentence.
    rules.For(Email, label: "Email address").NotEmpty().Email();

    // message: replaces the whole sentence.
    rules.For(Slug).Matches(SlugPattern(), message: "Use lowercase letters, numbers and hyphens, such as acme-inc.");

    // Policies report every requirement that fails, as a checklist.
    rules.For(Password).Password();

    // Conditions are plain C#.
    if (IsCompany)
        rules.For(CompanyName).NotEmpty();

    // Fields compared with each other: the message names both. "End date must be after start date."
    rules.For(EndDate).After(StartDate);

    // The clock: rules.Now and rules.Today come from IDateTimeService. "Due date must be after today."
    rules.For(DueDate).After(rules.Today);

    // A check that isn't a built-in rule: pass the condition and what it requires.
    rules.For(Addresses).Must(
        condition: Addresses.Count(a => a.IsPrimary) == 1,
        message: "must have exactly one primary address");

    // Each item of a list, keyed by position: "tags[2]".
    rules.ForEach(Tags, tag => tag.NotEmpty().MaxLength(30));

    // Run a later check only if an earlier one passed.
    if (!rules.For(PermissionTypes).NotEmpty().HasFailed)
        rules.ForEach(PermissionTypes, type => type.Check(IsKnownType(type.Value), "must be a valid permission type"));

    // A failure not tied to one rule chain, or one whose message names the client's own text.
    rules.Add(nameof(PermissionTypeToggles), $"'{key}' is not a supported permission type.");
}
```

Things to know:
- **Optional values are skipped.** Every rule except `NotEmpty` and `Required` passes `null` or `""`. To require a value,
  start with `NotEmpty()` (text, collections, IDs) or `Required()` (nullable structs and objects).
- **Non-nullable reference members are null-checked for you.** For `public string Title { get; init; }`, a JSON `null`
  is reported as "Title is required." before your rules run, and `Validate` isn't called while a required member
  is missing. So inside `Validate` you can use `Title` without null checks.
- **Messages never include the value.** It may be a password, or someone's real email typed into the wrong field.
  Use `rules.Add` with an interpolated message only where the value is the client's own key, as with permission types.

## Built-in rules

Every built-in rule takes an optional `message:` that replaces the whole sentence. Requirements are what follows the
label: "First name *must not be empty*."

**Text** (`StringRules.cs`, on `string?` and `SensitiveString`):

| Rule | Requirement | Notes |
|---|---|---|
| `NotEmpty()` | must not be empty | Fails on null, `""` and whitespace |
| `MaxLength(n)` | must be n characters or fewer | |
| `MinLength(n)` | must be at least n characters | |
| `Length(min, max)` | must be min to max characters | |
| `Matches(regex, requirement)` | is not in the correct format, or yours | Pass a `[GeneratedRegex]` method |
| `Email()` | must be a valid email address | Ignores surrounding spaces; handlers trim before saving |
| `PhoneNumber()` | must be a valid phone number | E.164: optional `+`, 2 to 15 digits, not starting with 0. Ignores surrounding spaces |
| `Url()` | must be an absolute http or https URL | |

**Policies** (`Policies.cs`): `Password()` requires a value, then reports each unmet requirement: 8 to 100
characters, an upper case letter, a lower case letter, a number, a special character.

**Comparisons** (`ComparisonRules.cs`, on any `IComparable<T>`; nullable versions skip `null`):

| Rule | Requirement |
|---|---|
| `GreaterThan(x)`, `GreaterThanOrEqual(x)` | must be greater than x / must be x or more |
| `LessThan(x)`, `LessThanOrEqual(x)` | must be less than x / must be x or less |
| `Between(min, max)` | must be between min and max |
| `After(x)`, `Before(x)` | must be after x / must be before x (dates and times) |
| `Equal(other)` | must match other (never shows either value) |

When `x` is another field or `rules.Today`, the message uses its name ("after start date"). Otherwise it uses the
value ("greater than 0").

**Presence** (`ComparisonRules.cs`):

| Rule | On | Requirement |
|---|---|---|
| `Required()` | `T?` structs and objects | is required |
| `NotEmpty()` | strongly typed IDs, `Guid` | must not be empty |
| `IsInEnum()` | enums | must be one of the allowed values (JSON and routes accept any number) |
| `OneOf<TEnum>()` | text | must be one of Active, Inactive, Suspended (the enum's names, case-sensitive; null passes) |

**Collections** (`ComparisonRules.cs`): `NotEmpty()`, `MinCount(n)`, `MaxCount(n)`. For rules on each item, use
`rules.ForEach`.

**Building blocks** (`Field.cs`), for checks with no named rule: `Must(condition, message)`, whose message follows the
label, in a `Validate` method; `Check(passes, requirement)` and `Fail(requirement)` when writing a named rule; and
`CheckAll((condition, requirement), ...)` to report several requirements at once. To write the whole sentence yourself, use
`rules.Add(nameof(Member), "...")`.

## Messages, labels and keys

- **Message** = label + requirement + ".": "First name must not be empty."
- **Label** = the property name in words: `FirstName` gives "First name", `Tags` item 3 gives "Tags item 3". Override it
  with `label:`.
- **Key** = the field's JSON path, as the client sent it: `firstName`, `newUser.email`, `addresses[0].postalCode`,
  `tags[2]`. Clients use keys to put each message next to its input, so treat them as part of the API contract.
  Renaming a property renames its key.

## Nested objects, collections and request bodies

The generator follows members, so a DTO's rules run wherever the DTO appears:

```csharp
public sealed record OrganizationUserCreateDTO : IValidatable
{
    public required string OrganizationEmail { get; init; }
    public required UserCreateRequestDTO NewUser { get; init; }   // its rules run too, keyed "newUser.*"

    public void Validate(Rules rules) => rules.For(OrganizationEmail).NotEmpty().Email();
}

public sealed record OrganizationCreateRequestDTO : IValidatable
{
    public AddressCreateDTO[] Addresses { get; init; } = [];        // each item's rules run, keyed "addresses[0].*"
    ...
}
```

- A member is followed when it's a public, settable property whose type (or item type, for arrays and lists) has
  rules. `[JsonIgnore]`, `[FromServices]` and `[FromKeyedServices]` members are skipped.
- **The `[FromBody]` member adds nothing to keys.** For `record SoloUserCreateCommand([FromBody] UserCreateRequestDTO UserCreateRequestDTO)`,
  errors are `email`, not `userCreateRequestDTO.email`, because that member *is* the JSON body.
- A command that only wraps a body DTO needs no rules of its own. Add `IValidatable` to the command only for its
  route or query values: `public void Validate(Rules rules) => rules.For(Id).NotEmpty();`.
- Reusing a DTO reuses its rules. `UserCreateRequestDTO` is checked the same way at registration and when an admin
  adds a user to an organization.
- To run a nested object's rules by hand, which is rarely needed: `rules.Validate(Child)`.

## Checks the database decides: 404 and 409

These go in the handler, after the request has passed its rules. Both are errors returned as values, listed in the
handler's outcome (see the [errors guide](../Errors/README.md)).

**Missing record: 404.** `FirstOrErrorAsync` returns the feature's not-found error when nothing matches.
(`FirstOrDefaultAsync` is ET0012 in feature code, and `FirstAsync` is ET0010.)

```csharp
(ApplicationUser user, UserErrors.NotFound? error) = await dbContext.GetQueryable<ApplicationUser>()
    .FirstOrErrorAsync(
        predicate: existing => existing.Id == request.Id,
        onMissing: () => new UserErrors.NotFound(request.Id),
        cancellationToken: cancellationToken);

if (error is UserErrors.NotFound)
    return error;
```

**Taken value: 409.** Ask for every unique value in one query, collect each clash, and return them together in an
error that implements `IHasFieldErrors`, so the client can fix all of them at once
(`Features.UserManagement/Commands/SoloUserCreateCommand.cs`):

```csharp
string normalizedEmail = request.UserCreateRequestDTO.Email.Trim().ToLower();
string phoneNumber = request.UserCreateRequestDTO.PhoneNumber.Trim();

var taken = await dbContext.GetQueryable<ApplicationUser>()
    .Where(existing => existing.Email.ToLower() == normalizedEmail || existing.PhoneNumber == phoneNumber)
    .Select(existing => new { Email = existing.Email.ToLower() == normalizedEmail, PhoneNumber = existing.PhoneNumber == phoneNumber })
    .ToListAsync(cancellationToken);

Rules clashes = new Rules();
if (taken.Any(existing => existing.Email))
    clashes.Add(nameof(UserCreateRequestDTO.Email), "Email is already in use.");
if (taken.Any(existing => existing.PhoneNumber))
    clashes.Add(nameof(UserCreateRequestDTO.PhoneNumber), "Phone number is already in use.");
if (!clashes.IsValid)
    return new UserErrors.DetailsTaken(clashes.Errors);
```

- **Keys match the 400's keys.** `clashes.Add` takes the C# path and turns it into the JSON key. For a nested member,
  give its path: `clashes.Add("NewUser.Email", ...)` is reported as `newUser.email`.
- **One clash only?** Build the error from `ValidationErrors.For("name", "A permission with this name already exists.")`.
- **Compare as you store.** Trim and normalize the same way the handler saves, or the check will miss.
- **Updates exclude the record itself:** `.Where(other => other.Id != request.Id && ...)`, so users keep their own email.
- **Keep a unique index on the column.** The check gives a clear message; the index stops two simultaneous requests
  from both getting through. The save then returns `PersistenceErrors.Duplicate`, which the handler answers with the
  same error, so a lost race looks to the client exactly like the check.

The endpoint writer reads the handler's outcome, so the 404 and 409 appear in OpenAPI, each with its `code`, without
any attributes.

## What clients receive

Every failure is `application/problem+json` (RFC 9457) with a stable `code` and a `traceId` that matches the
`Request-Id` header. Field failures add `errors`, keyed by field.

A broken rule, 400:

```json
{
  "type": "/problems/request.invalid",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "firstName": ["First name must not be empty."],
    "email": ["Email must be a valid email address."]
  },
  "code": "request.invalid",
  "traceId": "bf4a0eef6644bec8373f99945d151c4d"
}
```

A taken value, 409, with the same shape:

```json
{
  "type": "/problems/user.details_taken",
  "title": "The request conflicts with existing data.",
  "status": 409,
  "detail": "The request conflicts with existing data.",
  "errors": {
    "email": ["Email is already in use."],
    "phoneNumber": ["Phone number is already in use."]
  },
  "code": "user.details_taken",
  "traceId": "3b1846154fabd98aeccbb730439e736a"
}
```

A 404 or another failure without fields has `detail` and no `errors`.

A body that can't be read at all, such as a string where a number goes or a missing `required` member, is
`request.malformed` (400). It names the member when it can.

## Extending it

**A new rule** is an extension method on `Field<T>`. Return the field untouched when it passes, and only build the
message when it fails (`Check` and `Fail` do both):

```csharp
namespace VerticalSlice.Kernel;

public static partial class SlugRules
{
    /// <summary>Lowercase letters, numbers and single hyphens: "acme-inc".</summary>
    public static Field<string?> Slug(this Field<string?> field, string? message = null) =>
        field.Check(string.IsNullOrEmpty(field.Value) || Pattern().IsMatch(field.Value), "must be lowercase letters, numbers and single hyphens", message);

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex Pattern();
}
```

- **Where to put it:** rules any app could use go here, in the kernel's `Validation/` folder and the
  `VerticalSlice.Kernel` namespace, which every app imports globally. A rule only one app needs goes in that app's
  `Common/`, in its root namespace. A rule only one feature needs stays in that feature, as an `internal` class.
- **Pass optional values:** return the field when the value is `null` or empty, so `rules.For(Website).Slug()` only
  checks a value that's there. Only `NotEmpty` and `Required` fail on a missing value.
- **Respect earlier failures:** `Check` already skips when `field.HasFailed`. If you write your own condition, start
  with `field.HasFailed ||`, as `MaxLength` does.
- **Keep the requirement a constant, or interpolate only inside `Fail`:** messages are built on failure, so a valid
  request doesn't pay for them. `$"must be {max} characters or fewer"` inside the failing branch is fine.
- **Rules for other types** work the same way: `this Field<DateOnly> field`, `this Field<TId> field where TId : struct, IStronglyTypedId`.
- **Document every parameter** with a `<param>`, `message` included: a short noun phrase, as in `StringRules`. It's what shows when someone hovers the argument's name at a call.

**A new policy** reports several requirements at once, as `Password()` does: work out each condition, then call
`field.NotEmpty().CheckAll((ok1, "requirement 1"), (ok2, "requirement 2"))`.

**Shared limits:** keep numbers the API and its database agree on in one place, such as `TodoLimits.TitleMaxLength`,
and use them in both the rule and the entity configuration.

**A new validated type** needs nothing but `IValidatable`. A new request that holds it, directly, in a list or
nested, is validated automatically.

**A new pipeline step that only runs for validated requests:** mark it `[AppliesWhenValidated]` and list it in
the app's `Common/Pipeline/PipelineConfiguration.cs`.

## Validating outside HTTP

```csharp
ValidationErrors errors = Validation.Check(command, utcNow: clock.UtcNow);

if (!errors.IsValid)
    logger.LogWarning("Import row skipped: {Errors}", errors);
```

- Works for any object: a request, a DTO, a message read from a queue, a row from an import.
- `Validation.HasRules<T>()` tells you whether a type has rules at all.
- Requests sent through `IRequestPipeline` are checked by `ValidationStep`. A failure is returned, not thrown, as
  `RequestErrors.Invalid` with the same errors: the caller's outcome lists it (ET0011 requires that of every
  validated request), and inside an HTTP request it becomes the same 400.

## Testing

**The rules themselves:** no HTTP or database. Check the whole request, so keys come out as clients see them.

```csharp
[Fact]
public void Registration_KeysAtBodyRoot()
{
    var errors = Validation.Check(new SoloUserCreateCommand(NewUser(email: "not-an-email")));

    errors.ShouldHaveError("email", "Email must be a valid email address.");
    errors.ShouldHaveNoErrorFor("password");
}
```

`ShouldBeValid`, `ShouldHaveError(key, messages...)` and `ShouldHaveNoErrorFor(key)` are in
`Tests.Integration/ValidationRules/ValidationAssertions.cs`. Each feature's rules are covered in
`ValidationRules/FeatureRulesTests.cs`; the rules themselves in `ValidationRules/RulesTests.cs`. Pass `utcNow` to
`Validation.Check` to fix the clock.

**404s and 409s:** these need the database, so test them through the endpoint:

```csharp
response.StatusCode.Should().Be(HttpStatusCode.Conflict);

var problem = await response.ReadValidationProblemAsync();
problem.Errors["email"].Should().Equal("Email is already in use.");
```

**Over HTTP, outside .NET:** the Postman journeys check the same responses (`postman/collections/VerticalSlice Journeys`,
run with `bash apps/api/scripts/run-journeys.sh`).

**Generated metadata:** `GeneratedRegistrationsTests` checks that every endpoint with rules has the validation filter,
and that each endpoint documents what its handler returns.

## Performance

- Validating a valid request allocates only its `Rules` object. `Field<T>` is a struct, names come from the
  compiler, and keys, labels and messages are built only for failures. `RulesTests` guards this.
- The validator for each type is generated code, plain method calls registered at startup, with no reflection or
  dictionary lookups per request.
- Use `[GeneratedRegex]` for patterns: they're compiled at build time. `Email()` and `PhoneNumber()` are loops, not
  regular expressions.
- Database checks run in the handler, only for requests that passed their rules, and the handler pattern above asks
  for every unique value in one query.

## Troubleshooting

| Symptom | Likely cause |
|---|---|
| My rules don't run | The type isn't `IValidatable`, or the request doesn't reach it through a public settable property. A `{ get; }`-only property, a field, or a `[JsonIgnore]` member isn't followed. Rebuild: validators are generated. |
| The endpoint has no 400 in OpenAPI | The endpoint file wasn't regenerated. Build, then commit `Features.<Feature>/<Feature>Endpoints.cs`. CI fails when it's stale. |
| A key has the body's name in it (`userCreateRequestDTO.email`) | The member isn't marked `[FromBody]`. |
| "X is required." for a value I made optional | The property is a non-nullable reference type. Make it `string?` (or `X?`) if it's optional. |
| My rule fires on an empty optional value | A custom rule doesn't pass `null` or `""`. See [Extending it](#extending-it). |
| A taken value comes back as 200 or 500 | The handler isn't checking it, or compares differently from how it stores (trim, case). |
| A missing record comes back as 500 | Something on the path throws on a miss. Use `FirstOrErrorAsync` with the feature's not-found error (ET0010 and ET0012 catch the usual calls). |
| I want to see the generated validator | Rider: `VerticalSlice.Api` → Dependencies → Source Generators → `Validators.g.cs`. |

## Coming from FluentValidation

| FluentValidation | Here |
|---|---|
| `class XValidator : AbstractValidator<X>` | `X : IValidatable` with `Validate(Rules rules)` |
| `RuleFor(x => x.Name)` | `rules.For(Name)` |
| `.WithMessage("...")` | `message: "..."` on the rule |
| `.WithName("...")` | `label: "..."` on `For` |
| `.Cascade(CascadeMode.Stop)` | The default: a chain stops at its first failure |
| `.When(x => ...)` | `if (...)` |
| `.DependentRules(...)` | `if (!rules.For(X).NotEmpty().HasFailed) { ... }` |
| `RuleForEach(x => x.Items)` | `rules.ForEach(Items, item => ...)` |
| `.SetValidator(new ChildValidator())` | Nothing: a member that's `IValidatable` is checked automatically |
| `.Must(predicate).WithMessage("...")` | `.Must(condition: ..., message: "must be ...")`; the label is added in front |
| `.MustAsync(...)` with a database call | The handler: a 404 or 409, see above |
| `.EmailAddress()`, `.Matches(...)`, `.IsInEnum()`, `.MaximumLength(n)` | `.Email()`, `.Matches(...)`, `.IsInEnum()`, `.MaxLength(n)` |
| `validator.Validate(x)` | `Validation.Check(x)` |
| `"{PropertyValue}"` in messages | Not offered: messages never include values |

## Files

| File | What it holds |
|---|---|
| `IValidatable.cs` | The interface a type implements to have rules |
| `Rules.cs` | `For`, `ForEach`, `Add`, `Validate`, `Now`/`Today`, and `ValidationErrors` |
| `Field.cs` | The value being checked, and `Check`, `Must`, `Fail`, `CheckAll` for writing rules |
| `StringRules.cs`, `ComparisonRules.cs`, `Policies.cs` | The built-in rules |
| `PathNames.cs` | Turns C# expressions into JSON keys and readable labels |
| `Validation.cs` | `Check` and `HasRules`, and where generated validators register |
| `Pipeline/Filters/ValidationFilter.cs`, `Pipeline/Steps/ValidationStep.cs` | Run the checks for HTTP and in-process requests |
| `Errors/RequestErrors.cs` | `RequestErrors.Invalid`, the 400 a broken rule returns |
| `packages/dotnet/VerticalSlice.Generator/ValidatedTypes.cs`, `ValidatorsEmitter.cs` | Decide which types have rules and write their validators |
