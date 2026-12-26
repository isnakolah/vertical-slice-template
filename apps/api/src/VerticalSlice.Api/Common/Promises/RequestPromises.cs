using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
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
/// statements predict. Each request's snapshot (<c>Features/Contract/Promises/&lt;Request&gt;.txt</c> in the integration
/// tests) lists its statements, so a change to who may send one shows in review. See <c>docs/adr/0010-promises.md</c>.
/// </remarks>
/// <example>
/// <code>
/// public static void Promises(RequestPromises&lt;TodoCompleteCommand&gt; it) => it
///     .IsAbout&lt;Todo&gt;().SeenBy(Audience.ItsMembers).OthersGet&lt;TodoErrors.NotFound&gt;()
///     .IsSentBy(Audience.ItsMembers)
///     .Does((todo, request, caller) => todo.Complete(caller.Now))
///         .SentAgain().ChangesNothing();
/// </code>
/// </example>
public interface IHasRequestPromises<TRequest>
    where TRequest : IHasRequestPromises<TRequest>
{
    /// <summary>States who may send the request and what decides its answer.</summary>
    /// <param name="it">The statements to fill in.</param>
    static abstract void Promises(RequestPromises<TRequest> it);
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

    /// <summary>Answers with the entity when a condition holds, or else with an error, and changes nothing.</summary>
    ReadsIf,

    /// <summary>Answers with a list that holds an entity exactly when the caller can see it.</summary>
    Lists,

    /// <summary>Answers as an entity method decides, and saves what it decided.</summary>
    Does,

    /// <summary>Creates an entity, as a factory the promise names makes it.</summary>
    Creates,

    /// <summary>Deletes the entity.</summary>
    Deletes,

    /// <summary>Leaves exactly one row with the key of the row a factory makes, set as it's made, and keeps what the factory doesn't set.</summary>
    Sets,

    /// <summary>Replaces the rows a condition picks out with one for each value the request names.</summary>
    Replaces,

    /// <summary>Succeeds for any input it's sent.</summary>
    Answers,

    /// <summary>Refuses, with one error, any input that matches nothing it knows, and changes nothing.</summary>
    Refuses,
}

/// <summary>Specifies how a request's other rows are stated: <see cref="ThenPromises{TRequest, TIt}.AndLeaves{TRow}"/> and its kin.</summary>
public enum PromisedRowsKind
{
    /// <summary>Exactly one row matches, and it holds what's stated.</summary>
    One,

    /// <summary>Every row that matched before the request holds what's stated after it.</summary>
    Every,

    /// <summary>Every row that matched before the request is deleted by it.</summary>
    DeletesEvery,

    /// <summary>Every row that matched before the request is the same after it.</summary>
    Keeps,
}

/// <summary>Names an entity as a request promise's lines say it, such as "membership" for <c>OrganizationUser</c>.</summary>
/// <param name="singular">The name of one, in lower case, such as <c>"membership"</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class NounAttribute(string singular) : Attribute
{
    /// <summary>Gets the name of one, in lower case.</summary>
    public string Singular { get; } = singular;
}

/// <summary>A rule a request refuses with, stated by <c>Refuses</c>.</summary>
/// <param name="Error">The error it answers with, such as <c>OrganizationErrors.LastAdmin</c>.</param>
/// <param name="When">Returns <see langword="true"/> when the rule refuses: <c>Func&lt;TEntity, TRequest, RequestCaller, SavedData, bool&gt;</c>.</param>
/// <param name="Text">The condition's code, as its line prints it.</param>
public sealed record PromisedRefusal(Type Error, Delegate When, string Text);

/// <summary>Rows a request leaves or deletes besides its subject, stated by <see cref="ThenPromises{TRequest, TIt}.AndLeaves{TRow}"/> and its kin.</summary>
/// <param name="Kind">Whether one row is left, every matching row holds something, or every matching row is deleted or kept.</param>
/// <param name="Row">The entity the rows are, such as <c>OrganizationUser</c>.</param>
/// <param name="Which">Returns <see langword="true"/> for the rows meant: <c>Func&lt;TRow, TIt, TRequest, RequestCaller, bool&gt;</c>.</param>
/// <param name="Holds">Returns <see langword="true"/> when a row holds what's stated: <c>Func&lt;TRow, bool&gt;</c>; <see langword="null"/> for rows deleted or kept.</param>
/// <param name="WhichText">The rows meant, as the line prints them after their name, such as <c>"where membership.UserId == user.Id"</c>.</param>
/// <param name="HoldsText">The code of <paramref name="Holds"/>, as its line prints it; <see langword="null"/> for rows deleted or kept.</param>
public sealed record PromisedRows(PromisedRowsKind Kind, Type Row, Delegate Which, Delegate? Holds, string WhichText, string? HoldsText)
{
    /// <summary>Returns the statement as its line reads.</summary>
    public string Describe()
    {
        string noun = RequestPromises<object>.Noun(Row);

        return Kind switch
        {
            PromisedRowsKind.One => $"and leaves one {noun} {WhichText}, with {HoldsText}",
            PromisedRowsKind.Every => $"and leaves every {noun} {WhichText}, with {HoldsText}",
            PromisedRowsKind.Keeps => $"keeps every {noun} {WhichText}",
            _ => $"and deletes every {noun} {WhichText}",
        };
    }
}

/// <summary>The rows a request replaces, stated by <see cref="SubjectPromises{TRequest, TEntity}.Replaces{TRow}"/>.</summary>
/// <param name="Row">The entity the rows are, such as <c>UserRole</c>.</param>
/// <param name="Key">The row's member that holds one of the values, such as <c>UserRole.RoleId</c>.</param>
/// <param name="Which">Returns <see langword="true"/> for the rows meant: <c>Func&lt;TRow, TEntity, TRequest, RequestCaller, bool&gt;</c>.</param>
/// <param name="With">Returns the values the request names: <c>Func&lt;TRequest, IEnumerable&gt;</c>.</param>
/// <param name="WhichText">The rows meant, as the line prints them after their name, such as <c>"held by the membership"</c>.</param>
/// <param name="WithText">The code of <paramref name="With"/>, as its line prints it.</param>
public sealed record PromisedReplacement(Type Row, PropertyInfo Key, Delegate Which, Delegate With, string WhichText, string WithText);

/// <summary>An email a request sends, stated by <c>Emails</c>.</summary>
/// <param name="To">Returns the address: <c>Func&lt;TIt, string&gt;</c>.</param>
/// <param name="When">Returns <see langword="true"/> when it's sent: <c>Func&lt;TIt, SavedData, bool&gt;</c>; <see langword="null"/> for always.</param>
/// <param name="ToText">The code of <paramref name="To"/>, as its line prints it.</param>
/// <param name="WhenText">The code of <paramref name="When"/>, as its line prints it; <see langword="null"/> for always.</param>
public sealed record PromisedEmail(Delegate To, Delegate? When, string ToText, string? WhenText)
{
    /// <summary>Returns the statement as its line reads.</summary>
    public string Describe() => $"emails {ToText}{(WhenText is null ? "" : $" when {WhenText}")}";
}

/// <summary>What another request answers after this one, stated by <see cref="ThenPromises{TRequest, TIt}.Afterwards{TQuery}"/>.</summary>
/// <param name="Query">The other request, such as <c>TodoGetByIdQuery</c>.</param>
/// <param name="Error">The error it gets; <see langword="null"/> when it succeeds.</param>
public sealed record PromisedAfterwards(Type Query, Type? Error)
{
    /// <summary>Returns the statement as its line reads.</summary>
    public string Describe() =>
        $"afterwards, {Query.Name} {(Error is null ? "succeeds" : $"gets {OutcomeHttpExtensions.CodeOf(Error)}")}";
}

/// <summary>A member of a request its answer doesn't depend on, stated by <c>AlikeFor</c> or <c>Ignores</c>.</summary>
/// <param name="Member">The member, such as <c>request => request.EmailAddressRequest.Email</c>.</param>
/// <param name="Text">The member's code, as its line prints it.</param>
public sealed record PromisedMember(LambdaExpression Member, string Text);

/// <summary>An entity a request also saves, stated by <see cref="ThenPromises{TRequest, TIt}.AlsoChanges{TEntity}"/>.</summary>
/// <param name="Entity">The entity, such as <c>Organization</c>.</param>
/// <param name="Because">Why it's saved, as its line prints it.</param>
public sealed record PromisedChange(Type Entity, string Because);

/// <summary>Collects what a request promises: who sees what it's about, who may send it, and what it does.</summary>
/// <typeparam name="TRequest">The request.</typeparam>
/// <remarks>
/// Each method is named as the line it prints reads, and a condition prints its own code, so the request's snapshot and
/// its code say the same thing in the same words. The only prose is a <c>because</c> on a statement.
/// </remarks>
public sealed class RequestPromises<TRequest>
{
    private readonly List<PromisedRefusal> _ruleRefusals = [];
    private readonly List<PromisedRows> _rows = [];
    private readonly List<PromisedChange> _changes = [];
    private readonly List<PromisedMember> _ignored = [];
    private readonly List<PromisedEmail> _emails = [];
    private readonly List<PromisedAfterwards> _afterwards = [];

    /// <summary>Gets the entity the request's route names; <see langword="null"/> for none.</summary>
    public Type? Subject { get; private set; }

    /// <summary>Gets the error a caller who can't see <see cref="Subject"/> gets, the same as for an ID that doesn't exist.</summary>
    public Type? NotFound { get; private set; }

    /// <summary>Gets who can see <see cref="Subject"/>, or each entity a <see cref="RequestEffect.Lists"/> request lists.</summary>
    public Audience SeenBy { get; private set; }

    /// <summary>Gets the request whose audience <see cref="SeenBy"/> was copied from; <see langword="null"/> for none.</summary>
    public Type? SeenAs { get; private set; }

    /// <summary>Gets who may send the request; anyone else who can see its subject gets <see cref="RequestErrors.Forbidden"/>.</summary>
    public Audience AllowedFor { get; private set; }

    /// <summary>Gets why <see cref="AllowedFor"/> is who it is; <see langword="null"/> when no reason is given.</summary>
    public string? AllowedBecause { get; private set; }

    /// <summary>Gets the audience that on its own isn't enough to send the request; <c>0</c> for none.</summary>
    public Audience NotEnoughFor { get; private set; }

    /// <summary>Gets why <see cref="NotEnoughFor"/> isn't enough.</summary>
    public string? NotEnoughBecause { get; private set; }

    /// <summary>Gets what the request does once its caller may send it.</summary>
    public RequestEffect Effect { get; private set; }

    /// <summary>
    /// Gets the entity type a <see cref="RequestEffect.Lists"/>, <see cref="RequestEffect.Creates"/> or
    /// <see cref="RequestEffect.Sets"/> request lists, creates or sets, or a <see cref="RequestEffect.Replaces"/> request replaces.
    /// </summary>
    public Type? Result { get; private set; }

    /// <summary>Gets the errors a <see cref="RequestEffect.Refuses"/> request refuses with, any one of them each time.</summary>
    public IReadOnlyList<Type> Refusals { get; private set; } = [];

    /// <summary>
    /// Gets the error a <see cref="RequestEffect.Deletes"/> request gets when it's sent again for an entity it deleted,
    /// when it isn't <see cref="NotFound"/>; <see langword="null"/> when it is.
    /// </summary>
    public Type? Gone { get; private set; }

    /// <summary>Gets whether the request, sent again after it succeeded, succeeds and changes nothing.</summary>
    public bool ChangesNothingAgain { get; private set; }

    /// <summary>
    /// Gets the decision, condition or factory: for <see cref="RequestEffect.Does"/>,
    /// <c>Func&lt;TEntity, TRequest, RequestCaller, object?&gt;</c>; for <see cref="RequestEffect.ReadsIf"/>,
    /// <c>Func&lt;TEntity, bool&gt;</c>; for <see cref="RequestEffect.Creates"/>, <c>Func&lt;TRequest, RequestCaller, TNew&gt;</c>,
    /// or with the subject first when there is one; for <see cref="RequestEffect.Sets"/>, <c>Func&lt;TEntity, TRequest, TRow&gt;</c>.
    /// </summary>
    public Delegate? Rule { get; private set; }

    /// <summary>Gets the code of a <see cref="RequestEffect.Does"/> or <see cref="RequestEffect.ReadsIf"/> rule, as its line prints it.</summary>
    public string? RuleText { get; private set; }

    /// <summary>Gets the error a <see cref="RequestEffect.ReadsIf"/> request answers with when its condition doesn't hold.</summary>
    public Type? Otherwise { get; private set; }

    /// <summary>Gets the row a <see cref="RequestEffect.Sets"/> request sets, and what its factory says about each field.</summary>
    public PromisedRow? SetRow { get; private set; }

    /// <summary>Gets the rows a <see cref="RequestEffect.Replaces"/> request replaces, and with what.</summary>
    public PromisedReplacement? Replacement { get; private set; }

    /// <summary>Gets the rules the request refuses with, checked once its caller may send it and before it does anything.</summary>
    public IReadOnlyList<PromisedRefusal> RuleRefusals => _ruleRefusals;

    /// <summary>Gets the rows the request leaves, deletes or keeps besides its subject.</summary>
    public IReadOnlyList<PromisedRows> OtherRows => _rows;

    /// <summary>Gets the entities the request also saves, for reasons its other statements don't cover.</summary>
    public IReadOnlyList<PromisedChange> AlsoChanged => _changes;

    /// <summary>Gets the member whose value, known or not, doesn't change the answer; <see langword="null"/> for none.</summary>
    public PromisedMember? Alike { get; private set; }

    /// <summary>Gets the members the request ignores: neither its answer nor what it saves depends on them.</summary>
    public IReadOnlyList<PromisedMember> Ignored => _ignored;

    /// <summary>Gets the emails the request sends when it succeeds.</summary>
    public IReadOnlyList<PromisedEmail> Emailed => _emails;

    /// <summary>Gets what other requests answer after this one succeeded.</summary>
    public IReadOnlyList<PromisedAfterwards> AfterIt => _afterwards;

    /// <summary>States the entity the request's route names; go on to say who can see it.</summary>
    /// <typeparam name="TEntity">The entity, such as <c>Todo</c>.</typeparam>
    /// <returns>The statements about the entity, to go on with <see cref="SubjectPromises{TRequest, TEntity}.SeenBy"/>.</returns>
    public SubjectPromises<TRequest, TEntity> IsAbout<TEntity>()
        where TEntity : class
    {
        Subject = typeof(TEntity);
        return new SubjectPromises<TRequest, TEntity>(this);
    }

    /// <summary>States who may send the request.</summary>
    /// <param name="audience">Who may send it, such as <see cref="Audience.SignedIn"/>.</param>
    /// <param name="because">Why, when it isn't plain, such as <c>"the token says whose address it is"</c>; otherwise, <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException"><paramref name="audience"/> includes an audience stated as not enough.</exception>
    public RequestPromises<TRequest> IsSentBy(Audience audience, string? because = null)
    {
        AllowedFor = audience;
        AllowedBecause = because;
        EnsureNoContradiction();
        return this;
    }

    /// <summary>States that being in an audience, on its own, isn't enough to send the request.</summary>
    /// <param name="audience">The audience, such as <see cref="Audience.Itself"/>.</param>
    /// <param name="because">Why, such as <c>"an account is its owner's to close"</c>.</param>
    /// <remarks>
    /// Someone in it may still send the request as part of an audience <see cref="IsSentBy"/> names. The tests check that a
    /// caller in this audience alone gets a 403, and stating <see cref="IsSentBy"/> with it fails at once.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><paramref name="audience"/> overlaps who <see cref="IsSentBy"/> says may send it.</exception>
    public RequestPromises<TRequest> NotEnough(Audience audience, string because)
    {
        NotEnoughFor = audience;
        NotEnoughBecause = because;
        EnsureNoContradiction();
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
    /// <returns>The statements that follow, such as what else it leaves.</returns>
    public ThenPromises<TRequest, TEntity> Creates<TEntity>(Func<TRequest, RequestCaller, TEntity> create) where TEntity : class
    {
        Set(RequestEffect.Creates, typeof(TEntity), create);
        return new ThenPromises<TRequest, TEntity>(this);
    }

    /// <summary>States that the request succeeds for any input it's sent.</summary>
    /// <returns>The statements that follow, such as what its answer doesn't depend on.</returns>
    /// <remarks>For a request whose answer depends on no stored entity, such as one that sends an email whether or not the address is known.</remarks>
    public ThenPromises<TRequest, TRequest> Answers()
    {
        Set(RequestEffect.Answers, result: null, rule: null);
        return new ThenPromises<TRequest, TRequest>(this);
    }

    /// <summary>States that the request refuses, with an error, any input that matches nothing it knows, and changes nothing.</summary>
    /// <typeparam name="TError">The error, such as <c>AuthErrors.InvalidCredentials</c>.</typeparam>
    /// <remarks>For a request that takes a secret, such as a password or a token: a guess never gets more than this error.</remarks>
    public void RefusesUnknownInput<TError>() where TError : Error => Refuse(typeof(TError));

    /// <summary>States that the request refuses, with one of two errors, any input that matches nothing it knows, and changes nothing.</summary>
    /// <typeparam name="TError1">The first error.</typeparam>
    /// <typeparam name="TError2">The second error.</typeparam>
    /// <remarks>For a request whose refusal depends on how it's set up, such as whether a sign-in provider is configured.</remarks>
    public void RefusesUnknownInput<TError1, TError2>() where TError1 : Error where TError2 : Error =>
        Refuse(typeof(TError1), typeof(TError2));

    /// <summary>States that the request refuses, with one of three errors, any input that matches nothing it knows, and changes nothing.</summary>
    /// <typeparam name="TError1">The first error.</typeparam>
    /// <typeparam name="TError2">The second error.</typeparam>
    /// <typeparam name="TError3">The third error.</typeparam>
    /// <remarks>For a request whose refusal depends on how it's set up, such as whether a sign-in provider is configured.</remarks>
    public void RefusesUnknownInput<TError1, TError2, TError3>() where TError1 : Error where TError2 : Error where TError3 : Error =>
        Refuse(typeof(TError1), typeof(TError2), typeof(TError3));

    /// <summary>Returns the statements as they read in the request's promise snapshot, one a line.</summary>
    public IEnumerable<string> Describe()
    {
        if (Subject is not null)
        {
            string seen = SeenAs is null
                ? $"seen by {Words(SeenBy, "and")}"
                : $"seen as {SeenAs.Name} sees it: by {Words(SeenBy, "and")}";

            yield return $"about {WithArticle(Subject)}, {seen}; anyone else gets {CodeOf(NotFound)}";
        }

        yield return $"sent by {Words(AllowedFor, "or")}{(AllowedBecause is null ? "" : $", because {AllowedBecause}")}";

        if (NotEnoughFor != 0)
            yield return $"being {OneOf(NotEnoughFor)} isn't enough, because {NotEnoughBecause}";

        foreach (PromisedRefusal refusal in _ruleRefusals)
            yield return $"refuses with {CodeOf(refusal.Error)} when {refusal.Text}";

        string? effect = Effect switch
        {
            RequestEffect.Reads => $"reads the {Noun(Subject!)} and changes nothing",
            RequestEffect.ReadsIf => $"reads the {Noun(Subject!)} only if {RuleText}, and changes nothing; otherwise gets {CodeOf(Otherwise)}",
            RequestEffect.Lists => $"lists each {Noun(Result!)} seen by {Words(SeenBy, "and")}",
            RequestEffect.Does => $"answers as {RuleText} decides, and saves what it decided",
            RequestEffect.Creates => $"creates {WithArticle(Result!)}",
            RequestEffect.Deletes => Gone is null
                ? $"deletes the {Noun(Subject!)}"
                : $"deletes the {Noun(Subject!)}; sent again, gets {CodeOf(Gone)}",
            RequestEffect.Answers => "succeeds for any input",
            RequestEffect.Replaces => $"replaces every {Noun(Result!)} {Replacement!.WhichText} with {Replacement.WithText}, keeping those that stay",
            RequestEffect.Refuses => $"refuses an unknown input with {string.Join(" or ", Refusals.Select(CodeOf))}, changing nothing",
            RequestEffect.Sets => null,
            _ => "does nothing it promises",
        };

        foreach (string line in effect is null ? SetRow!.Describe() : [effect])
            yield return line;

        foreach (PromisedRows rows in _rows)
            yield return rows.Describe();

        foreach (PromisedChange change in _changes)
            yield return $"also saves {WithArticle(change.Entity)}, because {change.Because}";

        if (Alike is not null)
            yield return $"answers alike whatever {Alike.Text} is, known or not";

        foreach (PromisedMember ignored in _ignored)
            yield return $"ignores {ignored.Text}";

        foreach (PromisedEmail email in _emails)
            yield return email.Describe();

        foreach (PromisedAfterwards afterwards in _afterwards)
            yield return afterwards.Describe();

        if (ChangesNothingAgain)
            yield return "sent again, changes nothing";
    }

    /// <summary>Returns an entity's name as a promise's lines say it, such as <c>"membership"</c> or <c>"feature override"</c>.</summary>
    /// <param name="entity">The entity type.</param>
    /// <remarks>
    /// An entity's <see cref="NounAttribute"/> if it has one; otherwise its name in words, without an <c>Application</c>
    /// prefix, so <c>ApplicationUser</c> reads as "user".
    /// </remarks>
    public static string Noun(Type entity)
    {
        if (entity.GetCustomAttribute<NounAttribute>() is { } noun)
            return noun.Singular;

        string name = entity.Name.StartsWith("Application", StringComparison.Ordinal) ? entity.Name["Application".Length..] : entity.Name;

        return string.Concat(name.Select((letter, index) => char.IsUpper(letter) && index > 0 ? $" {char.ToLowerInvariant(letter)}" : $"{char.ToLowerInvariant(letter)}"));
    }

    internal void Set(RequestEffect effect, Type? result, Delegate? rule, string? ruleText = null)
    {
        Effect = effect;
        Result = result;
        Rule = rule;
        RuleText = ruleText;
    }

    internal void SetSets(PromisedRow row, Delegate factory)
    {
        Set(RequestEffect.Sets, row.Row, factory);
        SetRow = row;
    }

    internal void SetReplacement(PromisedReplacement replacement)
    {
        Set(RequestEffect.Replaces, replacement.Row, rule: null);
        Replacement = replacement;
    }

    internal void SetNotFound(Type notFound) => NotFound = notFound;

    internal void SetSeenBy(Audience seenBy, Type? seenAs)
    {
        SeenBy = seenBy;
        SeenAs = seenAs;
    }

    internal void SetGone(Type gone)
    {
        if (Effect != RequestEffect.Deletes)
            throw new InvalidOperationException($"{typeof(TRequest).Name}: SentAgain().Gets follows Deletes. For anything else, say SentAgain().ChangesNothing().");

        Gone = gone;
    }

    internal void SetChangesNothingAgain()
    {
        if (Effect is RequestEffect.Deletes or RequestEffect.Creates)
            throw new InvalidOperationException($"{typeof(TRequest).Name}: a request that {(Effect == RequestEffect.Deletes ? "deletes" : "creates")} can't succeed again and change nothing.");

        ChangesNothingAgain = true;
    }

    internal void SetOtherwise(Type error) => Otherwise = error;

    internal void AddRefusal(PromisedRefusal refusal) => _ruleRefusals.Add(refusal);

    internal void AddRows(PromisedRows rows) => _rows.Add(rows);

    internal void AddChange(PromisedChange change) => _changes.Add(change);

    internal void AddEmail(PromisedEmail email)
    {
        if (Effect == RequestEffect.Creates && email.When is not null)
            throw new InvalidOperationException($"{typeof(TRequest).Name}: Emails(when:) looks at the entity before the request, and there's none before it's created.");

        _emails.Add(email);
    }

    internal void AddAfterwards(PromisedAfterwards afterwards)
    {
        if (Effect == RequestEffect.Answers)
            throw new InvalidOperationException($"{typeof(TRequest).Name}: Afterwards asks about the entity the request names or creates, and Answers has none.");

        if (afterwards.Query.GetCustomAttribute<QueryAttribute>() is null)
            throw new InvalidOperationException($"{typeof(TRequest).Name}: Afterwards takes a query, and {afterwards.Query.Name} isn't one.");

        _afterwards.Add(afterwards);
    }

    internal void SetAlike(PromisedMember member)
    {
        if (Effect != RequestEffect.Answers)
            throw new InvalidOperationException($"{typeof(TRequest).Name}: AlikeFor follows Answers.");

        Alike = member;
    }

    internal void AddIgnored(PromisedMember member)
    {
        if (Effect != RequestEffect.Does)
            throw new InvalidOperationException($"{typeof(TRequest).Name}: Ignores follows Does, whose saved state it compares.");

        _ignored.Add(member);
    }

    // The code the compiler captured for a condition, as a line prints it: without the lambda's parameters, and with its
    // whitespace collapsed, so reformatting the code never changes a snapshot.
    internal static string Printed(string code)
    {
        string body = Regex.Replace(code.Trim(), @"^(\([^()]*\)|\w+)\s*=>\s*", "");
        body = Regex.Replace(body, @"\s+", " ");
        body = Regex.Replace(body, @"\(\s+", "(");
        return Regex.Replace(body, @"\s+\)", ")");
    }

    // A condition made from the entity, as one over a row and the entity. Compiling it takes far longer than running it,
    // and it's asked about every saved row, so it's compiled once for each entity.
    internal static Func<TRow, TIt, TRequest, RequestCaller, bool> Picks<TRow, TIt>(Func<TIt, Expression<Func<TRow, bool>>> which)
    {
        TIt? about = default;
        Func<TRow, bool>? picks = null;

        return (row, it, _, _) =>
        {
            if (picks is null || !ReferenceEquals(about, it))
                (about, picks) = (it, which(it).Compile());

            return picks(row);
        };
    }

    // The rows a condition picks out, as a line says them after their name. A named condition reads as its name:
    // UserRole.HeldElsewhereBy, about a membership, is "held elsewhere by the membership". Any other prints its code.
    internal static string PrintedRows(string code, Type about)
    {
        Match named = Regex.Match(code.Trim(), @"^(?:\w+\.)*(\w+)$");

        if (!named.Success)
            return $"where {Printed(Printed(code))}";

        string words = Regex.Replace(named.Groups[1].Value, "(?<!^)([A-Z])", " $1").ToLowerInvariant();
        return $"{words} the {Noun(about)}";
    }

    private void EnsureNoContradiction()
    {
        if ((AllowedFor & NotEnoughFor) != 0)
        {
            throw new InvalidOperationException(
                $"{typeof(TRequest).Name}: \"sent by {Words(AllowedFor, "or")}\" contradicts \"being {OneOf(NotEnoughFor)} isn't enough\". " +
                "Remove one of the two statements; a person approves the change to its snapshot.");
        }
    }

    private void Refuse(params Type[] errors)
    {
        Set(RequestEffect.Refuses, result: null, rule: null);
        Refusals = errors;
    }

    private static string CodeOf(Type? error) =>
        error is null ? "(no error stated)" : OutcomeHttpExtensions.CodeOf(error);

    // From the nearest to the furthest: "that user, members of its organization and system admins".
    private static readonly (Audience Value, string Words, string One)[] AudienceWords =
    [
        (Audience.Anyone, "anyone", "anyone"),
        (Audience.SignedIn, "anyone signed in", "signed in"),
        (Audience.Itself, "that user", "that user"),
        (Audience.ItsMembers, "members of its organization", "a member of its organization"),
        (Audience.ItsAdmins, "admins of its organization", "an admin of its organization"),
        (Audience.SystemAdmins, "system admins", "a system admin"),
    ];

    private static string Words(Audience audience, string conjunction) =>
        Joined([.. AudienceWords.Where(known => audience.HasFlag(known.Value)).Select(known => known.Words)], conjunction, "nobody");

    private static string OneOf(Audience audience) =>
        Joined([.. AudienceWords.Where(known => audience.HasFlag(known.Value)).Select(known => known.One)], "or", "no one");

    private static string Joined(string[] words, string conjunction, string none) => words.Length switch
    {
        0 => none,
        1 => words[0],
        _ => $"{string.Join(", ", words[..^1])} {conjunction} {words[^1]}",
    };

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
    /// <summary>States who can see the entity.</summary>
    /// <param name="audience">Who can see it, such as <see cref="Audience.ItsMembers"/>.</param>
    public SubjectPromises<TRequest, TEntity> SeenBy(Audience audience)
    {
        promises.SetSeenBy(audience, seenAs: null);
        return this;
    }

    /// <summary>States the error a caller who can't see the entity gets, the same as for an ID that doesn't exist.</summary>
    /// <typeparam name="TNotFound">The error, such as <c>TodoErrors.NotFound</c>.</typeparam>
    public SubjectPromises<TRequest, TEntity> OthersGet<TNotFound>() where TNotFound : Error
    {
        promises.SetNotFound(typeof(TNotFound));
        return this;
    }

    /// <summary>States that the entity is seen as another request sees what it's about: by the same audience, with the same error for others.</summary>
    /// <typeparam name="TOther">The other request, such as <c>OrganizationMemberGetListQuery</c>.</typeparam>
    /// <remarks>Its line names the other request and the audience it resolves to, so narrowing that one changes this line too.</remarks>
    public SubjectPromises<TRequest, TEntity> SeenAs<TOther>() where TOther : IHasRequestPromises<TOther>
    {
        RequestPromises<TOther> other = new();
        TOther.Promises(other);

        if (other.NotFound is null)
            throw new InvalidOperationException($"{typeof(TRequest).Name}: {typeof(TOther).Name} isn't about an entity, so there's nothing to be seen as.");

        promises.SetSeenBy(other.SeenBy, typeof(TOther));
        promises.SetNotFound(other.NotFound);
        return this;
    }

    /// <summary>States who, of those who can see the entity, may send the request.</summary>
    /// <param name="audience">Who may send it, such as <see cref="Audience.ItsAdmins"/>.</param>
    /// <param name="because">Why, when it isn't plain; otherwise, <see langword="null"/>.</param>
    public SubjectPromises<TRequest, TEntity> IsSentBy(Audience audience, string? because = null)
    {
        promises.IsSentBy(audience, because);
        return this;
    }

    /// <inheritdoc cref="RequestPromises{TRequest}.NotEnough"/>
    public SubjectPromises<TRequest, TEntity> NotEnough(Audience audience, string because)
    {
        promises.NotEnough(audience, because);
        return this;
    }

    /// <summary>States that the request answers with the entity and changes nothing.</summary>
    public void Reads() => promises.Set(RequestEffect.Reads, result: null, rule: null);

    /// <summary>States a rule that refuses the request, given the entity and what's saved.</summary>
    /// <typeparam name="TError">The error it answers with, such as <c>OrganizationErrors.LastAdmin</c>.</typeparam>
    /// <param name="when">
    /// Returns <see langword="true"/> when the rule refuses, such as
    /// <c>(membership, saved) => membership.IsAdmin &amp;&amp; saved.None(OrganizationUser.OtherActiveAdminsOf(membership))</c>.
    /// </param>
    /// <param name="whenText">The code of <paramref name="when"/>, filled in by the compiler.</param>
    /// <remarks>
    /// It's checked for a caller who may send the request, before it does anything, and in the order the rules are stated.
    /// The tests generate a case where it refuses, and fail when none of them does.
    /// </remarks>
    public SubjectPromises<TRequest, TEntity> Refuses<TError>(Func<TEntity, SavedData, bool> when, [CallerArgumentExpression(nameof(when))] string whenText = "")
        where TError : Error =>
        Refuses<TError>((entity, _, _, saved) => when(entity, saved), whenText);

    /// <summary>States a rule that refuses the request, given the entity, the request and its caller.</summary>
    /// <typeparam name="TError">The error it answers with, such as <c>OrganizationErrors.LastAdmin</c>.</typeparam>
    /// <param name="when">
    /// Returns <see langword="true"/> when the rule refuses, such as
    /// <c>(member, request, caller) => member.UserId == caller.Id</c>.
    /// </param>
    /// <param name="whenText">The code of <paramref name="when"/>, filled in by the compiler.</param>
    /// <remarks><inheritdoc cref="Refuses{TError}(Func{TEntity, SavedData, bool}, string)" path="/remarks/node()"/></remarks>
    public SubjectPromises<TRequest, TEntity> Refuses<TError>(Func<TEntity, TRequest, RequestCaller, bool> when, [CallerArgumentExpression(nameof(when))] string whenText = "")
        where TError : Error =>
        Refuses<TError>((entity, request, caller, _) => when(entity, request, caller), whenText);

    /// <summary>States a rule that refuses the request, given the entity, the request, its caller and what's saved.</summary>
    /// <typeparam name="TError">The error it answers with, such as <c>UserErrors.DetailsTaken</c>.</typeparam>
    /// <param name="when">
    /// Returns <see langword="true"/> when the rule refuses, such as
    /// <c>(user, request, caller, saved) => saved.Any(ApplicationUser.WithEmail(request.UserUpdateRequest.Email))</c>.
    /// </param>
    /// <param name="whenText">The code of <paramref name="when"/>, filled in by the compiler.</param>
    /// <remarks><inheritdoc cref="Refuses{TError}(Func{TEntity, SavedData, bool}, string)" path="/remarks/node()"/></remarks>
    public SubjectPromises<TRequest, TEntity> Refuses<TError>(Func<TEntity, TRequest, RequestCaller, SavedData, bool> when, [CallerArgumentExpression(nameof(when))] string whenText = "")
        where TError : Error
    {
        promises.AddRefusal(new PromisedRefusal(typeof(TError), when, RequestPromises<TRequest>.Printed(whenText)));
        return this;
    }

    /// <summary>States the condition under which the request answers with the entity; it changes nothing either way.</summary>
    /// <param name="condition">Returns <see langword="true"/> when the entity may be read, such as <c>user => user.IsActive</c>.</param>
    /// <param name="conditionText">The code of <paramref name="condition"/>, filled in by the compiler.</param>
    /// <returns>The statement to finish with the error the request answers otherwise.</returns>
    public OtherwisePromises<TRequest> ReadsOnlyIf(Func<TEntity, bool> condition, [CallerArgumentExpression(nameof(condition))] string conditionText = "")
    {
        promises.Set(RequestEffect.ReadsIf, result: null, condition, RequestPromises<TRequest>.Printed(conditionText));
        return new OtherwisePromises<TRequest>(promises);
    }

    /// <summary>States what the request does: calls an entity method, answers as it decides and saves what it decided.</summary>
    /// <param name="action">
    /// Calls the method, such as <c>(todo, request, caller) => todo.Complete(caller.Now)</c>,
    /// and returns <see langword="null"/> or the entity when it succeeds; otherwise, its error or <c>Errors&lt;...&gt;</c> union.
    /// </param>
    /// <param name="actionText">The code of <paramref name="action"/>, filled in by the compiler.</param>
    /// <returns>The statements that follow, such as what else it leaves.</returns>
    public ThenPromises<TRequest, TEntity> Does(
        Func<TEntity, TRequest, RequestCaller, object?> action, [CallerArgumentExpression(nameof(action))] string actionText = "")
    {
        promises.Set(RequestEffect.Does, result: null, action, RequestPromises<TRequest>.Printed(actionText));
        return new ThenPromises<TRequest, TEntity>(promises);
    }

    /// <summary>States what the request does: calls an entity method that returns nothing, and saves what it did.</summary>
    /// <param name="action">Calls the method, such as <c>(todo, request, caller) => todo.Reopen()</c>.</param>
    /// <param name="actionText">The code of <paramref name="action"/>, filled in by the compiler.</param>
    /// <returns>The statements that follow, such as what else it leaves.</returns>
    public ThenPromises<TRequest, TEntity> Does(
        Action<TEntity, TRequest, RequestCaller> action, [CallerArgumentExpression(nameof(action))] string actionText = "") =>
        Does((entity, request, caller) =>
        {
            action(entity, request, caller);
            return null;
        }, actionText);

    /// <summary>States that the request deletes the entity.</summary>
    /// <returns>The statements that follow, such as what it gets when sent again.</returns>
    public ThenPromises<TRequest, TEntity> Deletes()
    {
        promises.Set(RequestEffect.Deletes, result: null, rule: null);
        return new ThenPromises<TRequest, TEntity>(promises);
    }

    /// <summary>States that the request creates an entity that belongs to this one, as a factory makes it.</summary>
    /// <typeparam name="TNew">The entity created.</typeparam>
    /// <param name="create">Makes the entity the request should save, given the entity the route names.</param>
    /// <returns>The statements that follow, such as what else it leaves.</returns>
    public ThenPromises<TRequest, TNew> Creates<TNew>(Func<TEntity, TRequest, RequestCaller, TNew> create) where TNew : class
    {
        promises.Set(RequestEffect.Creates, typeof(TNew), create);
        return new ThenPromises<TRequest, TNew>(promises);
    }

    /// <summary>States that the request succeeds for any input it's sent, once its caller may send it.</summary>
    /// <returns>The statements that follow.</returns>
    public ThenPromises<TRequest, TRequest> Answers() => promises.Answers();

    /// <summary>States that the request leaves exactly one row with the key of the row a factory makes, set as the factory sets it.</summary>
    /// <typeparam name="TRow">The entity the row is, such as <c>FeatureOverride</c>.</typeparam>
    /// <param name="set">
    /// Makes the row, given the entity and the request, such as
    /// <c>(user, request) => FeatureOverride.ForUser(user.Id, request.FeatureId, enabled: request.State.Enabled)</c>.
    /// </param>
    /// <param name="setText">The code of <paramref name="set"/>, filled in by the compiler.</param>
    /// <returns>The statements that follow, such as what else it saves.</returns>
    /// <remarks>
    /// For a request that adds a row or changes the one there is. Its lines show the row field by field: the key that
    /// picks it out, what it's set to, and what a row already there keeps because the factory doesn't set it.
    /// </remarks>
    public ThenPromises<TRequest, TEntity> Sets<TRow>(Func<TEntity, TRequest, TRow> set, [CallerArgumentExpression(nameof(set))] string setText = "")
        where TRow : class
    {
        promises.SetSets(PromisedRow.Trace(typeof(TEntity), typeof(TRequest), typeof(TRow), set, setText), set);
        return new ThenPromises<TRequest, TEntity>(promises);
    }

    /// <summary>States that the request replaces the rows a condition picks out with one for each value it names.</summary>
    /// <typeparam name="TRow">The entity the rows are, such as <c>UserRole</c>.</typeparam>
    /// <param name="which">Returns the condition that picks the rows out, given the entity, such as <c>UserRole.HeldBy</c>.</param>
    /// <param name="with">Returns the values, such as <c>request => request.Roles.RoleIds</c>. One sent twice counts once.</param>
    /// <param name="whichText">The code of <paramref name="which"/>, filled in by the compiler.</param>
    /// <param name="withText">The code of <paramref name="with"/>, filled in by the compiler.</param>
    /// <returns>The statements that follow, such as what it keeps.</returns>
    /// <remarks>
    /// Each row holds one value, in its only member of the value's type: a <c>UserRole</c> holds a <c>RoleId</c>. A row
    /// whose value is named again stays the same row. The tests fail unless some case adds a row, some case takes one away
    /// and some case keeps one.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><typeparamref name="TRow"/> has no member of the value's type, or several.</exception>
    public ThenPromises<TRequest, TEntity> Replaces<TRow>(
        Func<TEntity, Expression<Func<TRow, bool>>> which,
        Expression<Func<TRequest, IEnumerable>> with,
        [CallerArgumentExpression(nameof(which))] string whichText = "",
        [CallerArgumentExpression(nameof(with))] string withText = "")
        where TRow : class
    {
        Type values = with.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand.Type : with.Body.Type;
        Type? value = new[] { values }.Concat(values.GetInterfaces())
            .FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
        PropertyInfo[] keys = [.. typeof(TRow).GetProperties().Where(property => property.PropertyType == value)];

        if (keys is not [{ } key])
            throw new InvalidOperationException($"{typeof(TRequest).Name}: {typeof(TRow).Name} needs exactly one member of type {value?.Name ?? values.Name} for Replaces to compare, and has {keys.Length}.");

        promises.SetReplacement(new PromisedReplacement(typeof(TRow), key, RequestPromises<TRequest>.Picks(which), with.Compile(),
            RequestPromises<TRequest>.PrintedRows(whichText, typeof(TEntity)), RequestPromises<TRequest>.Printed(withText)));
        return new ThenPromises<TRequest, TEntity>(promises);
    }
}

/// <summary>Finishes a <see cref="SubjectPromises{TRequest, TEntity}.ReadsOnlyIf"/> statement.</summary>
/// <typeparam name="TRequest">The request.</typeparam>
/// <param name="promises">The request's statements, which this adds to.</param>
public sealed class OtherwisePromises<TRequest>(RequestPromises<TRequest> promises)
{
    /// <summary>States the error the request answers with when the condition doesn't hold.</summary>
    /// <typeparam name="TError">The error, such as <c>UserErrors.NotFound</c>.</typeparam>
    public void OtherwiseGets<TError>() where TError : Error => promises.SetOtherwise(typeof(TError));
}

/// <summary>Finishes a <see cref="ThenPromises{TRequest, TIt}.SentAgain"/> statement.</summary>
/// <typeparam name="TRequest">The request.</typeparam>
/// <typeparam name="TIt">What the statements are about, as in <see cref="ThenPromises{TRequest, TIt}"/>.</typeparam>
/// <param name="promises">The request's statements, which this adds to.</param>
public sealed class SentAgainPromises<TRequest, TIt>(RequestPromises<TRequest> promises)
{
    /// <summary>States that the second one succeeds too, saves nothing and emails nobody.</summary>
    /// <remarks>So a client that lost the first answer can retry.</remarks>
    public ThenPromises<TRequest, TIt> ChangesNothing()
    {
        promises.SetChangesNothingAgain();
        return new ThenPromises<TRequest, TIt>(promises);
    }

    /// <summary>States the error a delete gets when it's sent again for the entity it deleted.</summary>
    /// <typeparam name="TGone">The error, such as <c>OrganizationErrors.MemberNotFound</c>.</typeparam>
    /// <remarks>
    /// Only needed when it isn't the error others get: for a route that names the entity inside another, such as a
    /// membership inside an organization, a caller who can't see the outer one gets its not-found error.
    /// </remarks>
    public ThenPromises<TRequest, TIt> Gets<TGone>() where TGone : Error
    {
        promises.SetGone(typeof(TGone));
        return new ThenPromises<TRequest, TIt>(promises);
    }
}

/// <summary>Finishes an <see cref="ThenPromises{TRequest, TIt}.Afterwards{TQuery}"/> statement.</summary>
/// <typeparam name="TRequest">The request.</typeparam>
/// <typeparam name="TIt">What the statements are about, as in <see cref="ThenPromises{TRequest, TIt}"/>.</typeparam>
/// <typeparam name="TQuery">The query sent afterwards.</typeparam>
/// <param name="promises">The request's statements, which this adds to.</param>
public sealed class AfterwardsPromises<TRequest, TIt, TQuery>(RequestPromises<TRequest> promises)
{
    /// <summary>States that the query succeeds.</summary>
    public ThenPromises<TRequest, TIt> Succeeds() => Add(error: null);

    /// <summary>States the error the query gets.</summary>
    /// <typeparam name="TError">The error, such as <c>TodoErrors.NotFound</c>.</typeparam>
    public ThenPromises<TRequest, TIt> Gets<TError>() where TError : Error => Add(typeof(TError));

    private ThenPromises<TRequest, TIt> Add(Type? error)
    {
        promises.AddAfterwards(new PromisedAfterwards(typeof(TQuery), error));
        return new ThenPromises<TRequest, TIt>(promises);
    }
}

/// <summary>Collects what a request promises after its main effect: what else it leaves, deletes, keeps, saves or sends.</summary>
/// <typeparam name="TRequest">The request.</typeparam>
/// <typeparam name="TIt">
/// What the statements are about: the entity the route names, the entity created, or, after
/// <see cref="RequestPromises{TRequest}.Answers"/>, the request itself.
/// </typeparam>
/// <param name="promises">The request's statements, which these add to.</param>
public sealed class ThenPromises<TRequest, TIt>(RequestPromises<TRequest> promises)
{
    /// <summary>States what the same request gets when its caller sends it again after it succeeded, such as after a timeout.</summary>
    /// <returns>The statement to finish with what happens then.</returns>
    public SentAgainPromises<TRequest, TIt> SentAgain() => new(promises);

    /// <summary>States what a query about the same entity answers, sent by the same caller after the request succeeded.</summary>
    /// <typeparam name="TQuery">The query, such as <c>TodoGetByIdQuery</c>.</typeparam>
    /// <returns>The statement to finish with what the query answers.</returns>
    /// <remarks>For what a client sees next: a deleted todo can't be read, and a suspended organization still can.</remarks>
    public AfterwardsPromises<TRequest, TIt, TQuery> Afterwards<TQuery>() where TQuery : IHasRequestPromises<TQuery> => new(promises);

    /// <summary>States that the request emails someone each time it succeeds.</summary>
    /// <param name="to">Returns the address, such as <c>user => user.Email</c>.</param>
    /// <param name="toText">The code of <paramref name="to"/>, filled in by the compiler.</param>
    /// <remarks>
    /// A request that succeeds may email only whom its statements name, and one that's refused emails nobody. The tests
    /// wait for the request's event handlers, so an email sent in the background counts too.
    /// </remarks>
    public ThenPromises<TRequest, TIt> Emails(Func<TIt, string> to, [CallerArgumentExpression(nameof(to))] string toText = "")
    {
        promises.AddEmail(new PromisedEmail(to, When: null, RequestPromises<TRequest>.Printed(toText), WhenText: null));
        return this;
    }

    /// <summary>States that the request emails someone when a condition holds, and otherwise doesn't.</summary>
    /// <param name="to">Returns the address, such as <c>user => user.Email</c>.</param>
    /// <param name="when">Returns <see langword="true"/> when it's sent, given the entity as it was before the request, such as <c>user => !user.IsActive</c>.</param>
    /// <param name="toText">The code of <paramref name="to"/>, filled in by the compiler.</param>
    /// <param name="whenText">The code of <paramref name="when"/>, filled in by the compiler.</param>
    /// <remarks><inheritdoc cref="Emails(Func{TIt, string}, string)" path="/remarks/node()"/></remarks>
    public ThenPromises<TRequest, TIt> Emails(
        Func<TIt, string> to,
        Func<TIt, bool> when,
        [CallerArgumentExpression(nameof(to))] string toText = "",
        [CallerArgumentExpression(nameof(when))] string whenText = "") =>
        Emails(to, (it, _) => when(it), toText, whenText);

    /// <summary>States that the request emails someone when a condition on what's saved holds, and otherwise doesn't.</summary>
    /// <param name="to">Returns the address, such as <c>request => request.EmailAddressRequest.Email.Value</c>.</param>
    /// <param name="when">Returns <see langword="true"/> when it's sent, given the entity and what's saved before the request.</param>
    /// <param name="toText">The code of <paramref name="to"/>, filled in by the compiler.</param>
    /// <param name="whenText">The code of <paramref name="when"/>, filled in by the compiler.</param>
    /// <remarks><inheritdoc cref="Emails(Func{TIt, string}, string)" path="/remarks/node()"/></remarks>
    public ThenPromises<TRequest, TIt> Emails(
        Func<TIt, string> to,
        Func<TIt, SavedData, bool> when,
        [CallerArgumentExpression(nameof(to))] string toText = "",
        [CallerArgumentExpression(nameof(when))] string whenText = "")
    {
        promises.AddEmail(new PromisedEmail(to, when, RequestPromises<TRequest>.Printed(toText), RequestPromises<TRequest>.Printed(whenText)));
        return this;
    }

    /// <summary>States that every row of another entity a condition picks out is the same after the request as before it.</summary>
    /// <typeparam name="TRow">The entity the rows are, such as <c>UserRole</c>.</typeparam>
    /// <param name="which">Returns the condition that picks the rows out, given the entity, such as <c>UserRole.HeldElsewhereBy</c>.</param>
    /// <param name="whichText">The code of <paramref name="which"/>, filled in by the compiler.</param>
    /// <remarks>
    /// For rows close to those the request changes, which a mistake in it could reach. The tests fail when no generated
    /// case had any such rows.
    /// </remarks>
    public ThenPromises<TRequest, TIt> Keeps<TRow>(
        Func<TIt, Expression<Func<TRow, bool>>> which,
        [CallerArgumentExpression(nameof(which))] string whichText = "")
        where TRow : class
    {
        promises.AddRows(new PromisedRows(PromisedRowsKind.Keeps, typeof(TRow), RequestPromises<TRequest>.Picks(which), null,
            RequestPromises<TRequest>.PrintedRows(whichText, typeof(TIt)), null));
        return this;
    }

    /// <summary>States that the request also leaves exactly one row of another entity, and what it holds.</summary>
    /// <typeparam name="TRow">The entity the row is, such as <c>OrganizationUser</c>.</typeparam>
    /// <param name="which">
    /// Returns <see langword="true"/> for the row meant, given it, the request and its caller, such as
    /// <c>(membership, organization, request, caller) => membership.OrganizationId == organization.Id</c>.
    /// </param>
    /// <param name="holds">Returns <see langword="true"/> when the row holds what's promised, such as <c>membership => membership.IsAdmin</c>.</param>
    /// <param name="whichText">The code of <paramref name="which"/>, filled in by the compiler.</param>
    /// <param name="holdsText">The code of <paramref name="holds"/>, filled in by the compiler.</param>
    public ThenPromises<TRequest, TIt> AndLeaves<TRow>(
        Func<TRow, TIt, TRequest, RequestCaller, bool> which,
        Func<TRow, bool> holds,
        [CallerArgumentExpression(nameof(which))] string whichText = "",
        [CallerArgumentExpression(nameof(holds))] string holdsText = "")
        where TRow : class
    {
        promises.AddRows(new PromisedRows(PromisedRowsKind.One, typeof(TRow), which, holds,
            $"where {RequestPromises<TRequest>.Printed(whichText)}", RequestPromises<TRequest>.Printed(holdsText)));
        return this;
    }

    /// <summary>States that every row of another entity a condition picks out before the request holds something after it.</summary>
    /// <typeparam name="TRow">The entity the rows are, such as <c>OrganizationUser</c>.</typeparam>
    /// <param name="which">Returns <see langword="true"/> for the rows meant, as they were before the request.</param>
    /// <param name="holds">Returns <see langword="true"/> when a row holds what's promised, as it is after the request.</param>
    /// <param name="whichText">The code of <paramref name="which"/>, filled in by the compiler.</param>
    /// <param name="holdsText">The code of <paramref name="holds"/>, filled in by the compiler.</param>
    /// <remarks>The tests fail when no generated case had any such rows, so the statement can't pass by checking nothing.</remarks>
    public ThenPromises<TRequest, TIt> AndLeavesEvery<TRow>(
        Func<TRow, TIt, TRequest, RequestCaller, bool> which,
        Func<TRow, bool> holds,
        [CallerArgumentExpression(nameof(which))] string whichText = "",
        [CallerArgumentExpression(nameof(holds))] string holdsText = "")
        where TRow : class
    {
        promises.AddRows(new PromisedRows(PromisedRowsKind.Every, typeof(TRow), which, holds,
            $"where {RequestPromises<TRequest>.Printed(whichText)}", RequestPromises<TRequest>.Printed(holdsText)));
        return this;
    }

    /// <summary>States that the request deletes every row of another entity a condition picks out.</summary>
    /// <typeparam name="TRow">The entity the rows are, such as <c>UserRole</c>.</typeparam>
    /// <param name="which">Returns <see langword="true"/> for the rows meant, as they were before the request.</param>
    /// <param name="whichText">The code of <paramref name="which"/>, filled in by the compiler.</param>
    /// <remarks>The tests fail when no generated case had any such rows, so the statement can't pass by checking nothing.</remarks>
    public ThenPromises<TRequest, TIt> AndDeletesEvery<TRow>(
        Func<TRow, TIt, TRequest, RequestCaller, bool> which,
        [CallerArgumentExpression(nameof(which))] string whichText = "")
        where TRow : class
    {
        promises.AddRows(new PromisedRows(PromisedRowsKind.DeletesEvery, typeof(TRow), which, null,
            $"where {RequestPromises<TRequest>.Printed(whichText)}", null));
        return this;
    }

    /// <summary>States that the request also saves an entity no other statement names, and why.</summary>
    /// <typeparam name="TEntity">The entity, such as <c>Organization</c>.</typeparam>
    /// <param name="because">Why it's saved, such as <c>"its version moves on, so two admins can't remove each other at once"</c>.</param>
    /// <remarks>
    /// A request that succeeds may save only what its statements name. The tests fail when no generated case saved this
    /// entity, so a stale statement doesn't linger.
    /// </remarks>
    public ThenPromises<TRequest, TIt> AlsoChanges<TEntity>(string because) where TEntity : class
    {
        promises.AddChange(new PromisedChange(typeof(TEntity), because));
        return this;
    }

    /// <summary>States that the answer is the same whatever a member of the request holds, whether anyone has that value or not.</summary>
    /// <typeparam name="TValue">The member's type.</typeparam>
    /// <param name="member">The member, such as <c>request => request.EmailAddressRequest.Email</c>.</param>
    /// <param name="memberText">The code of <paramref name="member"/>, filled in by the compiler.</param>
    /// <remarks>
    /// The tests send the request with an email address someone in the world has, and with one nobody has, and compare
    /// the status, the content type and the body. So the request can't be used to find out who has an account.
    /// </remarks>
    public ThenPromises<TRequest, TIt> AlikeFor<TValue>(Expression<Func<TRequest, TValue>> member, [CallerArgumentExpression(nameof(member))] string memberText = "")
    {
        promises.SetAlike(new PromisedMember(member, RequestPromises<TRequest>.Printed(memberText)));
        return this;
    }

    /// <summary>States that neither the answer nor what's saved depends on a member of the request.</summary>
    /// <typeparam name="TValue">The member's type.</typeparam>
    /// <param name="member">The member, such as <c>request => request.PermissionUpdateRequestDTO.PermissionTypeToggles</c>.</param>
    /// <param name="memberText">The code of <paramref name="member"/>, filled in by the compiler.</param>
    /// <remarks>For a member the API accepts but doesn't use yet. Once it's used, the tests fail and the statement goes.</remarks>
    public ThenPromises<TRequest, TIt> Ignores<TValue>(Expression<Func<TRequest, TValue>> member, [CallerArgumentExpression(nameof(member))] string memberText = "")
    {
        promises.AddIgnored(new PromisedMember(member, RequestPromises<TRequest>.Printed(memberText)));
        return this;
    }
}

/// <summary>A read-only view of what's saved, for a request promise's rule; the request promise tests provide it.</summary>
/// <param name="any">Returns whether any saved row of a type matches a condition.</param>
public sealed class SavedData(Func<Type, LambdaExpression, bool> any)
{
    /// <summary>Returns whether any saved row matches a condition.</summary>
    /// <typeparam name="TEntity">The entity, such as <c>OrganizationUser</c>.</typeparam>
    /// <param name="condition">The condition, such as <c>OrganizationUser.OtherActiveAdminsOf(membership)</c>.</param>
    public bool Any<TEntity>(Expression<Func<TEntity, bool>> condition) where TEntity : class => any(typeof(TEntity), condition);

    /// <summary>Returns whether no saved row matches a condition.</summary>
    /// <typeparam name="TEntity">The entity, such as <c>OrganizationUser</c>.</typeparam>
    /// <param name="condition">The condition, such as <c>OrganizationUser.OtherActiveAdminsOf(membership)</c>.</param>
    public bool None<TEntity>(Expression<Func<TEntity, bool>> condition) where TEntity : class => !Any(condition);
}

/// <summary>Who sent a request and when, as a request promise's rule sees them.</summary>
/// <param name="Id">The signed-in user, or <see langword="default"/> for someone not signed in.</param>
/// <param name="OrganizationId">The organization their access token is for, or <see langword="default"/> for none.</param>
/// <param name="Now">The time the request is handled, in UTC.</param>
public sealed record RequestCaller(ApplicationUserId Id, OrganizationId OrganizationId, DateTime Now)
{
    /// <summary>Gets how <see cref="Find{TEntity}"/> loads a saved entity; the request promise tests set it.</summary>
    public Func<Type, object, object>? Lookup { get; init; }

    /// <summary>Gets how <see cref="Manages"/> answers; the request promise tests set it.</summary>
    public Func<OrganizationId, bool>? Managed { get; init; }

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

    /// <summary>Returns whether the caller manages an organization: is an active admin of it, or a system admin.</summary>
    /// <param name="organization">The organization.</param>
    public bool Manages(OrganizationId organization) =>
        (Managed ?? throw new InvalidOperationException("Only the request promise tests ask who manages what."))(organization);
}
