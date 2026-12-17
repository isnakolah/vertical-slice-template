using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>
/// Defines a request that states, beside its handler, who may send it and what decides its answer.
/// </summary>
/// <typeparam name="TRequest">The request itself.</typeparam>
/// <remarks>
/// Nothing calls <see cref="Promises"/> in production. The request promise tests send every request through the real
/// API, as random callers, about entities in random states, and check that the answer and what was saved are what these
/// statements predict. <c>promises.txt</c> lists each request's statements, so a change to who may send one shows in
/// review. See <c>docs/adr/0010-promises.md</c>.
/// </remarks>
/// <example>
/// <code>
/// public static void Promises(RequestPromises&lt;TodoCompleteCommand&gt; promises) => promises
///     .About&lt;Todo, TodoErrors.NotFound&gt;(seenBy: Audience.ItsMembers)
///     .Allows(Audience.ItsMembers)
///     .Decides((todo, request, caller) => todo.Complete(caller.Now));
/// </code>
/// </example>
public interface IHasRequestPromises<TRequest>
    where TRequest : IHasRequestPromises<TRequest>
{
    /// <summary>States who may send the request and what decides its answer.</summary>
    /// <param name="promises">The statements to fill in.</param>
    static abstract void Promises(RequestPromises<TRequest> promises);
}

/// <summary>Specifies people by how they stand with the entity a request is about.</summary>
/// <remarks>
/// Combine values with <c>|</c>: <c>Audience.Itself | Audience.ItsAdmins | Audience.SystemAdmins</c> is the user the
/// request is about, the admins of their organizations, and system admins. "Its organization" is the organization the
/// entity belongs to, the organization itself, or, for a user, each organization they're a member of in any status.
/// </remarks>
[Flags]
public enum Audience
{
    /// <summary>Anyone, signed in or not.</summary>
    Anyone = 1,

    /// <summary>Anyone signed in.</summary>
    SignedIn = 2,

    /// <summary>Active system admins (<see cref="ApplicationUser.IsSystemAdmin"/>).</summary>
    SystemAdmins = 4,

    /// <summary>Active members of its organization, its admins included.</summary>
    ItsMembers = 8,

    /// <summary>Active admins of its organization.</summary>
    ItsAdmins = 16,

    /// <summary>The user the request is about.</summary>
    Itself = 32,
}

/// <summary>Specifies what a request does once its caller may send it.</summary>
public enum RequestEffect
{
    /// <summary>Nothing has been stated yet.</summary>
    None,

    /// <summary>Answers with the entity and changes nothing.</summary>
    Reads,

    /// <summary>Answers with the entity, or an error, as an entity method decides, and changes nothing.</summary>
    ReadsIf,

    /// <summary>Answers with a list that holds an entity exactly when the caller can see it.</summary>
    Lists,

    /// <summary>Answers as an entity method decides, and saves what it decided.</summary>
    Decides,

    /// <summary>Creates an entity, as a factory the promise names makes it.</summary>
    Creates,

    /// <summary>Deletes the entity.</summary>
    Deletes,

    /// <summary>Leaves exactly one row that a condition picks out, holding what the request sent.</summary>
    Leaves,

    /// <summary>Succeeds for any input it's sent.</summary>
    Answers,

    /// <summary>Refuses, with one error, any input that matches nothing it knows, and changes nothing.</summary>
    Refuses,
}

/// <summary>Collects what a request promises: who sees what it's about, who may send it, and what it does.</summary>
/// <typeparam name="TRequest">The request.</typeparam>
public sealed class RequestPromises<TRequest>
{
    /// <summary>Gets the entity the request's route names; <see langword="null"/> for none.</summary>
    public Type? Subject { get; private set; }

    /// <summary>Gets the error a caller who can't see <see cref="Subject"/> gets, the same as for an ID that doesn't exist.</summary>
    public Type? NotFound { get; private set; }

    /// <summary>Gets who can see <see cref="Subject"/>, or each entity a <see cref="RequestEffect.Lists"/> request lists.</summary>
    public Audience SeenBy { get; private set; }

    /// <summary>Gets who may send the request; anyone else who can see its subject gets <see cref="RequestErrors.Forbidden"/>.</summary>
    public Audience AllowedFor { get; private set; }

    /// <summary>Gets what the request does once its caller may send it.</summary>
    public RequestEffect Effect { get; private set; }

    /// <summary>
    /// Gets the entity type a <see cref="RequestEffect.Lists"/> or <see cref="RequestEffect.Creates"/> request lists or
    /// creates.
    /// </summary>
    public Type? Result { get; private set; }

    /// <summary>Gets the errors a <see cref="RequestEffect.Refuses"/> request refuses with, any one of them each time.</summary>
    public IReadOnlyList<Type> Refusals { get; private set; } = [];

    /// <summary>
    /// Gets the error a <see cref="RequestEffect.Deletes"/> request gets about an entity already deleted, when it isn't
    /// <see cref="NotFound"/>; <see langword="null"/> when it is.
    /// </summary>
    public Type? Gone { get; private set; }

    /// <summary>
    /// Gets the decision or the factory: for <see cref="RequestEffect.Decides"/> and <see cref="RequestEffect.ReadsIf"/>,
    /// <c>Func&lt;TEntity, TRequest, RequestCaller, object?&gt;</c>; for <see cref="RequestEffect.Creates"/>,
    /// <c>Func&lt;TRequest, RequestCaller, TNew&gt;</c>, or with the subject first when there is one.
    /// </summary>
    public Delegate? Rule { get; private set; }

    /// <summary>
    /// Gets what the row a <see cref="RequestEffect.Leaves"/> request leaves must hold:
    /// <c>Func&lt;TEntity, TRequest, bool&gt;</c>, with <see cref="Rule"/> picking the row out.
    /// </summary>
    public Delegate? Holds { get; private set; }

    /// <summary>Gets the words a <see cref="RequestEffect.Leaves"/> request's line uses for the row, such as <c>"of the feature for it, set as sent"</c>.</summary>
    public string? LeavesDescription { get; private set; }

    /// <summary>States the entity the request's route names, and who can see it.</summary>
    /// <typeparam name="TEntity">The entity, such as <c>Todo</c>.</typeparam>
    /// <typeparam name="TNotFound">The error a caller who can't see it gets, such as <c>TodoErrors.NotFound</c>.</typeparam>
    /// <param name="seenBy">Who can see it, such as <see cref="Audience.ItsMembers"/>.</param>
    /// <returns>The statements about the entity, to go on with <see cref="SubjectPromises{TRequest, TEntity}.Allows"/>.</returns>
    public SubjectPromises<TRequest, TEntity> About<TEntity, TNotFound>(Audience seenBy)
        where TEntity : class
        where TNotFound : Error
    {
        Subject = typeof(TEntity);
        NotFound = typeof(TNotFound);
        SeenBy = seenBy;

        return new SubjectPromises<TRequest, TEntity>(this);
    }

    /// <summary>States who may send the request.</summary>
    /// <param name="audience">Who may send it, such as <see cref="Audience.SignedIn"/>.</param>
    public RequestPromises<TRequest> Allows(Audience audience)
    {
        AllowedFor = audience;
        return this;
    }

    /// <summary>States that the request answers with a list that holds an entity exactly when the caller can see it.</summary>
    /// <typeparam name="TEntity">The entity listed, such as <c>Todo</c>.</typeparam>
    /// <param name="seenBy">Who can see each one, such as <see cref="Audience.ItsMembers"/>.</param>
    public void Lists<TEntity>(Audience seenBy) where TEntity : class
    {
        SeenBy = seenBy;
        Set(RequestEffect.Lists, typeof(TEntity), rule: null);
    }

    /// <summary>States that the request creates an entity, as a factory makes it.</summary>
    /// <typeparam name="TEntity">The entity created.</typeparam>
    /// <param name="create">
    /// Makes the entity the request should save, such as
    /// <c>(request, caller) => Todo.Create(caller.OrganizationId, request.Todo.Title, request.Todo.Notes)</c>.
    /// </param>
    public void Creates<TEntity>(Func<TRequest, RequestCaller, TEntity> create) where TEntity : class =>
        Set(RequestEffect.Creates, typeof(TEntity), create);

    /// <summary>States that the request succeeds for any input it's sent.</summary>
    /// <remarks>For a request whose answer depends on no stored entity, such as one that sends an email whether or not the address is known.</remarks>
    public void Answers() => Set(RequestEffect.Answers, result: null, rule: null);

    /// <summary>States that the request leaves exactly one row a condition picks out, and what that row holds.</summary>
    /// <typeparam name="TEntity">The entity the row is, such as <c>FeatureOverride</c>.</typeparam>
    /// <param name="description">The row in words, as <c>promises.txt</c> shows it, such as <c>"of the feature for the organization, set as sent"</c>.</param>
    /// <param name="which">Returns <see langword="true"/> for the rows the request is about, such as the overrides of one feature for one organization.</param>
    /// <param name="holds">Returns <see langword="true"/> when the row holds what the request sent.</param>
    /// <remarks>For a request that adds a row or updates the one there is, such as setting a feature's state for an organization.</remarks>
    public void Leaves<TEntity>(string description, Func<TEntity, TRequest, bool> which, Func<TEntity, TRequest, bool> holds)
        where TEntity : class
    {
        Set(RequestEffect.Leaves, typeof(TEntity), which);
        Holds = holds;
        LeavesDescription = description;
    }

    /// <summary>States that the request refuses, with an error, any input that matches nothing it knows, and changes nothing.</summary>
    /// <typeparam name="TError">The error, such as <c>AuthErrors.InvalidCredentials</c>.</typeparam>
    /// <remarks>For a request that takes a secret, such as a password or a token: a guess never gets more than this error.</remarks>
    public void Refuses<TError>() where TError : Error => Refuse(typeof(TError));

    /// <summary>States that the request refuses, with one of two errors, any input that matches nothing it knows, and changes nothing.</summary>
    /// <typeparam name="TError1">The first error.</typeparam>
    /// <typeparam name="TError2">The second error.</typeparam>
    /// <remarks>For a request whose refusal depends on how it's set up, such as whether a sign-in provider is configured.</remarks>
    public void Refuses<TError1, TError2>() where TError1 : Error where TError2 : Error =>
        Refuse(typeof(TError1), typeof(TError2));

    /// <summary>States that the request refuses, with one of three errors, any input that matches nothing it knows, and changes nothing.</summary>
    /// <typeparam name="TError1">The first error.</typeparam>
    /// <typeparam name="TError2">The second error.</typeparam>
    /// <typeparam name="TError3">The third error.</typeparam>
    /// <remarks>For a request whose refusal depends on how it's set up, such as whether a sign-in provider is configured.</remarks>
    public void Refuses<TError1, TError2, TError3>() where TError1 : Error where TError2 : Error where TError3 : Error =>
        Refuse(typeof(TError1), typeof(TError2), typeof(TError3));

    /// <summary>Returns the statements as they read in <c>promises.txt</c>, one a line, without the request's name.</summary>
    public IEnumerable<string> Describe()
    {
        if (Subject is not null)
            yield return $"about {WithArticle(Subject)}, seen by {Describe(SeenBy, "and")}; anyone else gets {OutcomeHttpExtensions.CodeOf(NotFound!)}";

        yield return $"sent by {Describe(AllowedFor, "or")}";

        yield return Effect switch
        {
            RequestEffect.Reads => $"reads the {Noun(Subject!)} and changes nothing",
            RequestEffect.ReadsIf => $"reads the {Noun(Subject!)} if the {Noun(Subject!)} allows it, and changes nothing",
            RequestEffect.Lists => $"lists each {Noun(Result!)} seen by {Describe(SeenBy, "and")}",
            RequestEffect.Decides => $"answers as the {Noun(Subject!)} decides, and saves what it decided",
            RequestEffect.Creates => $"creates {WithArticle(Result!)}",
            RequestEffect.Deletes => Gone is null
                ? $"deletes the {Noun(Subject!)}"
                : $"deletes the {Noun(Subject!)}; once deleted, gets {OutcomeHttpExtensions.CodeOf(Gone)}",
            RequestEffect.Leaves => $"leaves exactly one {Noun(Result!)} {LeavesDescription}",
            RequestEffect.Answers => "succeeds for any input",
            RequestEffect.Refuses => $"refuses an unknown input with {string.Join(" or ", Refusals.Select(OutcomeHttpExtensions.CodeOf))}, changing nothing",
            _ => "does nothing it promises",
        };
    }

    private void Refuse(params Type[] errors)
    {
        Set(RequestEffect.Refuses, result: null, rule: null);
        Refusals = errors;
    }

    internal void Set(RequestEffect effect, Type? result, Delegate? rule)
    {
        Effect = effect;
        Result = result;
        Rule = rule;
    }

    internal void SetGone(Type gone) => Gone = gone;

    // From the nearest to the furthest: "that user, members of its organization and system admins".
    private static readonly (Audience Value, string Words)[] AudienceWords =
    [
        (Audience.Anyone, "anyone"),
        (Audience.SignedIn, "anyone signed in"),
        (Audience.Itself, "that user"),
        (Audience.ItsMembers, "members of its organization"),
        (Audience.ItsAdmins, "admins of its organization"),
        (Audience.SystemAdmins, "system admins"),
    ];

    private static string Describe(Audience audience, string conjunction)
    {
        string[] words = [.. AudienceWords.Where(known => audience.HasFlag(known.Value)).Select(known => known.Words)];

        return words.Length switch
        {
            0 => "nobody",
            1 => words[0],
            _ => $"{string.Join(", ", words[..^1])} {conjunction} {words[^1]}",
        };
    }

    // "ApplicationUser" reads as "user", "FeatureOverride" as "feature override".
    private static string Noun(Type entity)
    {
        string name = entity.Name.StartsWith("Application", StringComparison.Ordinal) ? entity.Name["Application".Length..] : entity.Name;

        return string.Concat(name.Select((letter, index) => char.IsUpper(letter) && index > 0 ? $" {char.ToLowerInvariant(letter)}" : $"{char.ToLowerInvariant(letter)}"));
    }

    private static string WithArticle(Type entity)
    {
        string noun = Noun(entity);
        // "an organization", but "a user": no entity name starts with a "u" that sounds like one.
        return $"{("aeio".Contains(noun[0]) ? "an" : "a")} {noun}";
    }
}

/// <summary>Collects what a request promises about the entity its route names.</summary>
/// <typeparam name="TRequest">The request.</typeparam>
/// <typeparam name="TEntity">The entity.</typeparam>
/// <param name="promises">The request's statements, which these add to.</param>
public sealed class SubjectPromises<TRequest, TEntity>(RequestPromises<TRequest> promises)
    where TEntity : class
{
    /// <summary>States who, of those who can see the entity, may send the request.</summary>
    /// <param name="audience">Who may send it, such as <see cref="Audience.ItsAdmins"/>.</param>
    public SubjectPromises<TRequest, TEntity> Allows(Audience audience)
    {
        promises.Allows(audience);
        return this;
    }

    /// <summary>States that the request answers with the entity and changes nothing.</summary>
    public void Reads() => promises.Set(RequestEffect.Reads, result: null, rule: null);

    /// <summary>States the entity method that decides whether the request answers with the entity, which changes nothing.</summary>
    /// <param name="allow">
    /// Calls the method, such as <c>(user, request, caller) => user.IsActive ? null : new UserErrors.NotFound(user.Id)</c>,
    /// and returns <see langword="null"/> when the entity may be read; otherwise, the error the request answers with.
    /// </param>
    public void ReadsIf(Func<TEntity, TRequest, RequestCaller, object?> allow) =>
        promises.Set(RequestEffect.ReadsIf, result: null, allow);

    /// <summary>States the entity method that decides the request's answer, and that what it decided is saved.</summary>
    /// <param name="decide">
    /// Calls the method, such as <c>(todo, request, caller) => todo.Complete(caller.Now)</c>,
    /// and returns <see langword="null"/> or the entity when it succeeds; otherwise, its error or <c>Errors&lt;...&gt;</c> union.
    /// </param>
    public void Decides(Func<TEntity, TRequest, RequestCaller, object?> decide) =>
        promises.Set(RequestEffect.Decides, result: null, decide);

    /// <summary>States the entity method that decides the request's answer, for a method that returns nothing.</summary>
    /// <param name="decide">Calls the method, such as <c>(todo, request, caller) => todo.Reopen()</c>.</param>
    public void Decides(Action<TEntity, TRequest, RequestCaller> decide) =>
        Decides((entity, request, caller) =>
        {
            decide(entity, request, caller);
            return null;
        });

    /// <summary>States that the request deletes the entity.</summary>
    public void Deletes() => promises.Set(RequestEffect.Deletes, result: null, rule: null);

    /// <summary>States that the request deletes the entity, and the error it answers once the entity is deleted.</summary>
    /// <typeparam name="TGone">The error, such as <c>OrganizationErrors.MemberNotFound</c>.</typeparam>
    /// <remarks>
    /// For a route that names the entity inside another one, such as a membership inside an organization: a caller who
    /// can't see the outer one gets the subject's not-found error, but a second delete of the inner one gets this.
    /// </remarks>
    public void Deletes<TGone>() where TGone : Error
    {
        Deletes();
        promises.SetGone(typeof(TGone));
    }

    /// <summary>States that the request creates an entity that belongs to this one, as a factory makes it.</summary>
    /// <typeparam name="TNew">The entity created.</typeparam>
    /// <param name="create">Makes the entity the request should save, given the entity the route names.</param>
    public void Creates<TNew>(Func<TEntity, TRequest, RequestCaller, TNew> create) where TNew : class =>
        promises.Set(RequestEffect.Creates, typeof(TNew), create);

    /// <summary>States that the request succeeds for any input it's sent, once its caller may send it.</summary>
    public void Answers() => promises.Set(RequestEffect.Answers, result: null, rule: null);

    /// <summary>States that the request leaves exactly one row a condition picks out, and what that row holds.</summary>
    /// <typeparam name="TRow">The entity the row is, such as <c>FeatureOverride</c>.</typeparam>
    /// <param name="description">The row in words, as <c>promises.txt</c> shows it, such as <c>"of the feature for the organization, set as sent"</c>.</param>
    /// <param name="which">Returns <see langword="true"/> for the rows the request is about.</param>
    /// <param name="holds">Returns <see langword="true"/> when the row holds what the request sent.</param>
    public void Leaves<TRow>(string description, Func<TRow, TRequest, bool> which, Func<TRow, TRequest, bool> holds)
        where TRow : class =>
        promises.Leaves(description, which, holds);
}

/// <summary>Who sent a request and when, as a request promise's rule sees them.</summary>
/// <param name="Id">The signed-in user, or <see langword="default"/> for someone not signed in.</param>
/// <param name="OrganizationId">The organization their access token is for, or <see langword="default"/> for none.</param>
/// <param name="Now">The time the request is handled, in UTC.</param>
public sealed record RequestCaller(ApplicationUserId Id, OrganizationId OrganizationId, DateTime Now)
{
    /// <summary>Gets how <see cref="Find{TEntity}"/> loads a saved entity; the request promise tests set it.</summary>
    public Func<Type, object, object>? Lookup { get; init; }

    /// <summary>Returns a saved entity, for a factory that takes an entity rather than its ID.</summary>
    /// <typeparam name="TEntity">The entity, such as <c>Organization</c>.</typeparam>
    /// <param name="id">Its ID, such as an <see cref="OrganizationId"/>.</param>
    /// <example>
    /// <code>
    /// .Creates((request, caller) => Role.Create(name, description, caller.Find&lt;Organization&gt;(caller.OrganizationId)))
    /// </code>
    /// </example>
    public TEntity Find<TEntity>(object id) where TEntity : class =>
        (TEntity)(Lookup ?? throw new InvalidOperationException("Only the request promise tests look entities up."))(typeof(TEntity), id);
}
