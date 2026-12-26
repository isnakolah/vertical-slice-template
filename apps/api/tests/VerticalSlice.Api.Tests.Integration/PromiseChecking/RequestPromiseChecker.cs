using System.Collections;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CsCheck;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>What a request promise run reached: each kind of answer it predicted and saw, such as <c>"403"</c>.</summary>
/// <param name="Request">The request's name.</param>
/// <param name="Cases">How many requests were sent.</param>
/// <param name="Answers">Each kind of answer seen: <c>"401"</c>, <c>"404"</c>, <c>"403"</c>, <c>"refused"</c>, <c>"succeeded"</c> and so on.</param>
/// <param name="Unreached">Each statement no generated case reached, as its line reads, so it proved nothing.</param>
public sealed record RequestPromiseReport(string Request, int Cases, IReadOnlySet<string> Answers, IReadOnlyList<string> Unreached);

/// <summary>Runs <see cref="RequestPromiseChecker{TRequest}"/> for a request type known only at run time.</summary>
internal static class RequestPromiseChecker
{
    /// <summary>Checks a request's promises and returns what the run reached.</summary>
    /// <param name="request">The request type, which implements <see cref="IHasRequestPromises{TRequest}"/>.</param>
    /// <param name="host">The API under test.</param>
    /// <param name="iterations">How many generated subjects and bodies; each is sent by every caller.</param>
    /// <param name="races"><see langword="true"/> to also send each successful case twice at once; otherwise, <see langword="false"/>.</param>
    public static Task<RequestPromiseReport> RunAsync(Type request, PromiseHost host, long iterations, bool races = false)
    {
        object checker = Activator.CreateInstance(typeof(RequestPromiseChecker<>).MakeGenericType(request), host, races)!;

        return (Task<RequestPromiseReport>)checker.GetType().GetMethod(nameof(RequestPromiseChecker<>.RunAsync))!.Invoke(checker, [iterations])!;
    }

    /// <summary>Returns the request's statements, as its <c>Promises</c> method fills them in.</summary>
    /// <param name="request">The request type.</param>
    public static IEnumerable<string> Describe(Type request)
    {
        object promises = Declared(request);
        return (IEnumerable<string>)promises.GetType().GetMethod(nameof(RequestPromises<>.Describe))!.Invoke(promises, null)!;
    }

    /// <summary>
    /// Returns the errors a request's statements account for: those they name, and those its <c>Does</c> method
    /// returns, read from that method's return type.
    /// </summary>
    /// <param name="request">The request type.</param>
    public static IReadOnlySet<Type> StatedErrors(Type request)
    {
        object promises = Declared(request);
        T Get<T>(string name) => (T)promises.GetType().GetProperty(name)!.GetValue(promises)!;

        HashSet<Type> stated = [.. new[] { Get<Type?>("NotFound"), Get<Type?>("Gone"), Get<Type?>("Otherwise") }.OfType<Type>()];
        stated.UnionWith(Get<IReadOnlyList<Type>>("Refusals"));
        stated.UnionWith(Get<IReadOnlyList<PromisedRefusal>>("RuleRefusals").Select(refusal => refusal.Error));

        if (Get<RequestEffect>("Effect") == RequestEffect.Does
            && Get<Type?>("Subject") is { } subject
            && Regex.Match(Get<string?>("RuleText") ?? "", @"^\w+\.(\w+)\(") is { Success: true } call)
        {
            stated.UnionWith(subject.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(method => method.Name == call.Groups[1].Value)
                .SelectMany(method => ErrorsIn(method.ReturnType)));
        }

        return stated;
    }

    // The error types a return type names: an error itself, or the type arguments of a union such as Errors<A, B>.
    private static IEnumerable<Type> ErrorsIn(Type type) =>
        typeof(Error).IsAssignableFrom(type) ? [type]
        : type.IsGenericType ? type.GetGenericArguments().SelectMany(ErrorsIn)
        : [];

    /// <summary>Returns the request's statements as their builder, a <see cref="RequestPromises{TRequest}"/>, holds them.</summary>
    /// <param name="request">The request type.</param>
    public static object Declared(Type request)
    {
        object promises = Activator.CreateInstance(typeof(RequestPromises<>).MakeGenericType(request))!;
        request.GetMethod("Promises", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [promises]);
        return promises;
    }
}

/// <summary>
/// Checks what a request promises (<see cref="IHasRequestPromises{TRequest}"/>) through the real API. Each case saves a
/// fresh <see cref="PromiseWorld"/> and a generated entity for the request to be about, then each of the world's callers
/// sends the request, with a generated body, in a world of their own. Every answer is checked against the prediction:
/// <list type="number">
/// <item>401 for someone not signed in, unless anyone may send it;</item>
/// <item>the request's 404 for a caller who can't see the entity, the same as for an ID that doesn't exist;</item>
/// <item>403 for one who can see it but may not send it;</item>
/// <item>a rule's error, when one of its <c>Refuses(when:)</c> rules holds;</item>
/// <item>otherwise what the promise says: the entity's own decision run on a copy, the entity it creates, and so on.</item>
/// </list>
/// A refused request must save nothing, and one that succeeds may save only what its statements name. The entity must
/// still keep its own promises (<see cref="IHasPromises{T}"/>), and so must any other row a statement names.
/// A refused request must email nobody, and one that succeeds exactly whom its statements name. What a statement says
/// about sending it again, or about a query sent afterwards, is checked by sending that too.
/// With races on, each case that succeeds is also sent twice at once, in a fresh world: each answer must be the success
/// or a 409, at least one must succeed, and what's saved must still be what the promise says, once.
/// The route, the method and the success status come from the request's attributes and handler: nothing about the
/// endpoint is written twice.
/// </summary>
/// <typeparam name="TRequest">The request.</typeparam>
internal sealed class RequestPromiseChecker<TRequest>(PromiseHost host, bool races)
    where TRequest : IHasRequestPromises<TRequest>
{
    private static readonly RequestPromises<TRequest> Declared = Declare();
    private static readonly ConstructorInfo Constructor = typeof(TRequest).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
    private static readonly ParameterInfo[] Parameters = Constructor.GetParameters();
    private static readonly (string Route, HttpMethod Method, int Success) Endpoint = EndpointOf();
    private static readonly Type? SubjectType = Declared.Subject ?? (Declared.Effect == RequestEffect.Lists ? Declared.Result : null);

    // What a race can break: a change saved from a stale read, or a row added twice.
    private static readonly RequestEffect[] Raced = [RequestEffect.Does, RequestEffect.Sets, RequestEffect.Deletes];

    // A statement that proves nothing until a generated case reaches it, and the key its case records.
    private static readonly (string Key, string Line)[] Required = RequiredOf();

    // The API's own options, except that a null is sent rather than left out: a required member may be null, not missing.
    private readonly JsonSerializerOptions _json = new(host.Services.GetRequiredService<IOptions<HttpJsonOptions>>().Value.SerializerOptions)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never,
    };
    private readonly ConcurrentDictionary<string, byte> _answers = new();
    private int _cases;

    /// <summary>
    /// Runs generated cases, each sent by every caller, and returns what the run reached. While a statement is still
    /// unreached it runs more, up to five times as many, so a rare case isn't missed by chance.
    /// </summary>
    /// <param name="iterations">How many generated subjects and bodies a round.</param>
    /// <exception cref="CsCheckException">A promise was broken; the message shows the smallest case found.</exception>
    public async Task<RequestPromiseReport> RunAsync(long iterations)
    {
        Validate();

        Gen<SubjectSpec?> subjects = SubjectType is null ? Gen.Const<SubjectSpec?>(() => null) : Subjects.For(SubjectType).Select(subject => (SubjectSpec?)subject);
        Gen<Case> cases = Gen.Select(subjects, Arguments(), (subject, arguments) => new Case(subject, arguments));

        for (int round = 0; round < 5 && (round == 0 || Unreached().Count > 0); round++)
        {
            // One at a time: each case's requests are real, and a failure is easier to read without others in flight.
            await cases.SampleAsync(CheckAsync, iter: iterations, threads: 1, print: @case => @case.ToString());
        }

        return new RequestPromiseReport(typeof(TRequest).Name, _cases, _answers.Keys.ToHashSet(), Unreached());
    }

    private IReadOnlyList<string> Unreached() =>
        [.. Required.Where(required => !_answers.ContainsKey(required.Key)).Select(required => required.Line)];

    private static void Validate()
    {
        string name = typeof(TRequest).Name;

        if (Declared.Effect == RequestEffect.None || Declared.AllowedFor == 0)
            throw new InvalidOperationException($"{name}.Promises must say who sends it (IsSentBy) and what it does.");

        if (Declared.Subject is not null && Declared.NotFound is null)
            throw new InvalidOperationException($"{name}.Promises must say what others get: add .OthersGet<TheNotFoundError>() after SeenBy.");

        if (Declared.Effect == RequestEffect.ReadsIf && Declared.Otherwise is null)
            throw new InvalidOperationException($"{name}.Promises must say what it answers otherwise: add .OtherwiseGets<TheError>() after ReadsOnlyIf.");
    }

    private async Task CheckAsync(Case @case)
    {
        for (int caller = 0; caller < 5; caller++)
            await CheckAsync(@case, caller);
    }

    private async Task CheckAsync(Case @case, int callerIndex)
    {
        PromiseWorld world = await PromiseWorld.CreateAsync(host);
        WorldPerson caller = world.Callers[callerIndex];
        object? subjectId = @case.Subject is null ? null : await ArrangeAsync(world, @case.Subject);
        object? before = subjectId is null ? null : await LoadAsync(SubjectType!, subjectId);
        TRequest request = Build(world, subjectId, before, @case.Arguments);
        RequestCaller asCaller = CallerFor(world, caller);

        Expected expected = await PredictAsync(world, caller, asCaller, before, request);
        bool succeeds = expected.Kind == "succeeded";
        IReadOnlyList<RowsBefore> rowsBefore = succeeds ? await RowsBeforeAsync(before, request, asCaller) : [];
        object? keptFrom = succeeds && expected.SetRow is { } toSet ? await RowWithKeyOfAsync(toSet) : null;
        IReadOnlyList<object> replacedBefore = succeeds && Declared.Replacement is not null ? await ReplacedRowsAsync(before!, request, asCaller) : [];
        PromisedEmail[] emailsDue = succeeds ? [.. Declared.Emailed.Where(email => IsDue(email, Declared.Subject is null ? request : before))] : [];

        string caseId = Guid.NewGuid().ToString("N");
        (HttpResponseMessage sent, string path, string? json) = await SendAsync(request, caller, caseId);
        using HttpResponseMessage response = sent;
        string? code = await ProblemCodeAsync(response);
        IReadOnlyList<string> writes = host.Writes.Take(caseId);
        IReadOnlyList<string> emailed = await host.Emails.TakeAsync(caseId);
        Interlocked.Increment(ref _cases);

        string trace =
            $"   world: a fresh one; it is {@case.Subject?.Description ?? "about nothing"}{Environment.NewLine}" +
            $" 1. {caller} sends {Endpoint.Method} {path}{(@case.Body is { } body ? $" with {body}" : "")}" +
            $"  ->  {(int)response.StatusCode} {code}";

        if (!expected.Answers.Any(answer => answer.Status == (int)response.StatusCode && (answer.Code is null || answer.Code == code)))
        {
            string wanted = string.Join(" or ", expected.Answers.Select(answer => $"{answer.Status} {answer.Code}".TrimEnd()));
            string detail = (json is null ? "" : $"{Environment.NewLine}    sent {json}")
                            + (response.IsSuccessStatusCode ? "" : $"{Environment.NewLine}    got {await response.Content.ReadAsStringAsync()}");
            throw new PromiseBrokenException(expected.Because, $"{trace}{Environment.NewLine}    expected {wanted}{detail}");
        }

        foreach (string reached in expected.Reached.Prepend(expected.Kind))
            _answers.TryAdd(reached, 0);

        if (expected.ChangesNothing && writes.Count > 0)
            throw new PromiseBrokenException($"{expected.Because}, and changes nothing", $"{trace}{Environment.NewLine}    but it saved: {string.Join(", ", writes)}");

        if (!succeeds && emailed.Count > 0)
            throw new PromiseBrokenException($"{expected.Because}, and emails nobody", $"{trace}{Environment.NewLine}    but it emailed: {string.Join(", ", emailed)}");

        if (succeeds)
            CheckSavesOnlyWhatItNames(writes, trace);

        object? after = subjectId is null ? null : await LoadAsync(SubjectType!, subjectId);

        if (expected.ChangesNothing && before is not null && Difference(before, after!, Comparison.Exact) is { } changed)
            throw new PromiseBrokenException($"{expected.Because}, and changes nothing", $"{trace}{Environment.NewLine}    its {changed} changed");

        if (expected.State is { } decided && Difference(decided, after!, Comparison.Saved) is { } differs)
        {
            throw new PromiseBrokenException(
                $"{typeof(TRequest).Name} {EffectLine()}",
                $"{trace}{Environment.NewLine}    its {differs} isn't what the {SubjectType!.Name} decided");
        }

        if (expected.Deleted && after?.GetType().GetProperty("IsDeleted")?.GetValue(after) is not true)
            throw new PromiseBrokenException($"{typeof(TRequest).Name} {EffectLine()}", $"{trace}{Environment.NewLine}    it isn't deleted");

        if (expected.Listed is { } listed && await ListsAsync(response, subjectId!, caller, path) != listed)
        {
            throw new PromiseBrokenException(
                $"{typeof(TRequest).Name} {EffectLine()}",
                $"{trace}{Environment.NewLine}    it {(listed ? "isn't" : "is")} in the list{Environment.NewLine}    got {await response.Content.ReadAsStringAsync()}");
        }

        if (expected.SetRow is { } promisedRow)
        {
            (string? wrong, object? set) = await SetDifferenceAsync(promisedRow, keptFrom);

            if (wrong is not null)
                throw new PromiseBrokenException($"{typeof(TRequest).Name} {EffectLine()}", $"{trace}{Environment.NewLine}    {wrong}");

            if (keptFrom is not null)
                _answers.TryAdd("kept", 0);

            if (EntityPromiseCheck.Broken(set!.GetType(), keptFrom, set) is { } brokenRow)
                throw new PromiseBrokenException(brokenRow, trace);
        }

        // What the other statements are about: what it created, or else the entity the route names, or else the request.
        object? it = Declared.Subject is null ? request : after;

        if (expected.Created is { } created)
        {
            object saved = await CreatedAsync(response, created.GetType(), trace);

            if (Difference(created, saved, Comparison.Created) is { } wrong)
                throw new PromiseBrokenException($"{typeof(TRequest).Name} {EffectLine()}", $"{trace}{Environment.NewLine}    its {wrong} isn't what the promise made");

            if (EntityPromiseCheck.Broken(saved.GetType(), before: null, saved) is { } brokenByCreation)
                throw new PromiseBrokenException(brokenByCreation, trace);

            it = saved;
        }

        if (succeeds)
        {
            await CheckOtherRowsAsync(rowsBefore, it, request, asCaller, trace);
            CheckEmails(emailsDue, it, emailed, trace);

            if (Declared.Replacement is not null)
                await CheckReplacedAsync(replacedBefore, before!, request, asCaller, trace);

            if (Declared.Alike is { } alike && callerIndex == 0)
                await CheckAlikeAsync(world, alike, request, caller, trace);

            foreach (PromisedMember ignored in Declared.Ignored)
                await CheckIgnoredAsync(@case, callerIndex, ignored, response, code, trace);

            for (int index = 0; index < Declared.AfterIt.Count; index++)
                await CheckAfterwardsAsync(index, it!, caller, trace);
        }

        if (after is not null && EntityPromiseCheck.Broken(SubjectType!, before, after) is { } broken)
            throw new PromiseBrokenException(broken, trace);

        if (succeeds && (Declared.ChangesNothingAgain || Declared.Gone is not null))
            await CheckSentAgainAsync(request, caller, subjectId, trace);

        if (races && succeeds && Raced.Contains(Declared.Effect))
            await RaceAsync(@case, callerIndex);
    }

    // A request that succeeds may save only what a statement names: its subject, what it creates or leaves, the other
    // rows it states, and what it says it also saves.
    private void CheckSavesOnlyWhatItNames(IReadOnlyList<string> writes, string trace)
    {
        HashSet<string> named = [.. NamedTypes().Select(type => type.Name)];
        string[] unnamed = [.. writes.Where(write => !named.Contains(write[(write.IndexOf(' ') + 1)..])).Distinct()];

        foreach (PromisedChange change in Declared.AlsoChanged)
        {
            if (writes.Any(write => write.EndsWith($" {change.Entity.Name}", StringComparison.Ordinal)))
                _answers.TryAdd($"changed {change.Entity.Name}", 0);
        }

        if (unnamed.Length == 0)
            return;

        string types = string.Join(", ", unnamed.Select(write => write[(write.IndexOf(' ') + 1)..]).Distinct());
        string suggestion = string.Join(Environment.NewLine, unnamed.Select(write => write[(write.IndexOf(' ') + 1)..]).Distinct().Select(type =>
            $"      .AndLeaves<{type}>(which: ..., holds: ...), .AndDeletesEvery<{type}>(which: ...) or .AlsoChanges<{type}>(because: \"...\")"));

        throw new PromiseBrokenException(
            $"{typeof(TRequest).Name} saves only what its statements name",
            $"{trace}{Environment.NewLine}    it also saved: {string.Join(", ", unnamed)}{Environment.NewLine}" +
            $"    state what it does with each {types}, after its effect, with one of:{Environment.NewLine}{suggestion}");
    }

    private static IEnumerable<Type> NamedTypes()
    {
        if (Declared.Subject is { } subject && Declared.Effect is RequestEffect.Does or RequestEffect.Deletes)
            yield return subject;

        if (Declared.Result is { } result)
            yield return result;

        foreach (PromisedRows rows in Declared.OtherRows.Where(rows => rows.Kind != PromisedRowsKind.Keeps))
            yield return rows.Row;

        foreach (PromisedChange change in Declared.AlsoChanged)
            yield return change.Entity;
    }

    private sealed record RowsBefore(int Index, PromisedRows Rows, IReadOnlyList<object> Matching);

    // Whether an email's condition holds, for the entity as it is before the request.
    private bool IsDue(PromisedEmail email, object? it) => email.When is null || Invoke(email.When, it, new SavedData(Any)) is true;

    // It emailed everyone it says it does, and nobody else.
    private void CheckEmails(PromisedEmail[] due, object? it, IReadOnlyList<string> emailed, string trace)
    {
        HashSet<string> promised = new(StringComparer.OrdinalIgnoreCase);

        foreach (PromisedEmail email in due)
        {
            string address = (string)Invoke(email.To, it)!;
            promised.Add(address);

            if (!emailed.Contains(address, StringComparer.OrdinalIgnoreCase))
            {
                throw new PromiseBrokenException(
                    $"{typeof(TRequest).Name} {email.Describe()}",
                    $"{trace}{Environment.NewLine}    it didn't email {address}, only: {(emailed.Count == 0 ? "nobody" : string.Join(", ", emailed))}");
            }

            _answers.TryAdd($"emails {email.Describe()}", 0);
        }

        string[] unnamed = [.. emailed.Where(address => !promised.Contains(address))];

        if (unnamed.Length > 0)
        {
            throw new PromiseBrokenException(
                $"{typeof(TRequest).Name} emails only whom its statements name",
                $"{trace}{Environment.NewLine}    it also emailed: {string.Join(", ", unnamed)}{Environment.NewLine}" +
                "    state who gets it, after its effect, with .Emails(it => ...), or .Emails(it => ..., when: it => ...) if it isn't always sent");
        }
    }

    // The rows a Replaces statement picks out, as they are now.
    private async Task<IReadOnlyList<object>> ReplacedRowsAsync(object subject, TRequest request, RequestCaller caller) =>
        [.. (await LoadAllAsync(Declared.Replacement!.Row)).Where(row => Invoke(Declared.Replacement.Which, row, subject, request, caller) is true)];

    // One row for each value named, and no other; a row whose value was named again is the row it was.
    private async Task CheckReplacedAsync(IReadOnlyList<object> before, object subject, TRequest request, RequestCaller caller, string trace)
    {
        PromisedReplacement replacement = Declared.Replacement!;
        object KeyOf(object row) => replacement.Key.GetValue(row)!;
        string Listed(IEnumerable<object> keys) => string.Join(", ", keys) is { Length: > 0 } listed ? listed : "none";

        HashSet<object> named = [.. ((IEnumerable)Invoke(replacement.With, request)!).Cast<object>()];
        IReadOnlyList<object> after = await ReplacedRowsAsync(subject, request, caller);

        if (after.Count != named.Count || !named.SetEquals(after.Select(KeyOf)))
        {
            throw new PromiseBrokenException(
                $"{typeof(TRequest).Name} {EffectLine()}",
                $"{trace}{Environment.NewLine}    before:   {Listed(before.Select(KeyOf))}{Environment.NewLine}" +
                $"    named:    {Listed(named)}{Environment.NewLine}    after:    {Listed(after.Select(KeyOf))}");
        }

        object[] staying = [.. before.Where(row => named.Contains(KeyOf(row)))];

        foreach (object row in staying)
        {
            object? now = after.SingleOrDefault(candidate => IdOf(candidate).Equals(IdOf(row)));

            if (now is null || Difference(row, now, Comparison.Exact) is not null)
            {
                throw new PromiseBrokenException(
                    $"{typeof(TRequest).Name} {EffectLine()}",
                    $"{trace}{Environment.NewLine}    the one for {KeyOf(row)} was named again, but {(now is null ? "was deleted and made anew" : "changed")}");
            }
        }

        if (staying.Length > 0)
            _answers.TryAdd("stayed", 0);

        if (staying.Length < before.Count)
            _answers.TryAdd("taken away", 0);

        if (after.Count > staying.Length)
            _answers.TryAdd("added", 0);
    }

    // The same caller, sending a query about the same entity, or the one it created.
    private async Task CheckAfterwardsAsync(int index, object it, WorldPerson caller, string trace)
    {
        PromisedAfterwards afterwards = Declared.AfterIt[index];
        ParameterInfo[] parameters = afterwards.Query.GetConstructors().OrderByDescending(constructor => constructor.GetParameters().Length).First().GetParameters();

        string path = Regex.Replace(afterwards.Query.GetCustomAttribute<QueryAttribute>()!.Route, @"\{(\w+)(:[^}]*)?\}", match =>
        {
            string name = match.Groups[1].Value;
            Type type = parameters.Single(parameter => string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase)).ParameterType;
            object? value = type == IdOf(it).GetType()
                ? IdOf(it)
                : it.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase)?.GetValue(it);

            return Uri.EscapeDataString((value ?? throw new NotSupportedException($"{afterwards.Query.Name}'s route value {name} isn't the entity {typeof(TRequest).Name} is about, nor one of its members.")).ToString()!);
        });

        using HttpRequestMessage message = new(HttpMethod.Get, path);

        if (caller.Token is not null)
            message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", caller.Token);

        using HttpResponseMessage response = await host.Client.SendAsync(message);
        string? code = await ProblemCodeAsync(response);

        bool asPromised = afterwards.Error is { } error
            ? (int)response.StatusCode == OutcomeHttpExtensions.StatusCodeOf(error) && code == Code(error)
            : response.IsSuccessStatusCode;

        if (!asPromised)
        {
            throw new PromiseBrokenException(
                $"{typeof(TRequest).Name}: {afterwards.Describe()}",
                $"{trace}{Environment.NewLine} 2. {caller} sends GET {path}  ->  {(int)response.StatusCode} {code}");
        }

        _answers.TryAdd($"afterwards {index}", 0);
    }

    // The very same request, from the same caller, after it succeeded.
    private async Task CheckSentAgainAsync(TRequest request, WorldPerson caller, object? subjectId, string trace)
    {
        object? before = subjectId is null ? null : await LoadAsync(SubjectType!, subjectId);
        string caseId = Guid.NewGuid().ToString("N");
        (HttpResponseMessage sent, _, _) = await SendAsync(request, caller, caseId);
        using HttpResponseMessage response = sent;
        string? code = await ProblemCodeAsync(response);
        IReadOnlyList<string> writes = host.Writes.Take(caseId);
        IReadOnlyList<string> emailed = await host.Emails.TakeAsync(caseId);
        object? after = subjectId is null ? null : await LoadAsync(SubjectType!, subjectId);

        string because = $"{typeof(TRequest).Name}, {(Declared.Gone is { } gone ? $"sent again, gets {Code(gone)}" : "sent again, changes nothing")}";
        string detail = $"{trace}{Environment.NewLine} 2. {caller} sends it again  ->  {(int)response.StatusCode} {code}";

        // Deleting something can cost its caller their view of what it was in: removing their own membership, say.
        bool asPromised = Declared.Gone is { } goneError
            ? code == Code(goneError) || code == Code(Declared.NotFound!)
            : (int)response.StatusCode == Endpoint.Success;

        if (!asPromised)
            throw new PromiseBrokenException(because, detail);

        if (writes.Count > 0)
            throw new PromiseBrokenException(because, $"{detail}{Environment.NewLine}    but it saved: {string.Join(", ", writes)}");

        if (emailed.Count > 0)
            throw new PromiseBrokenException(because, $"{detail}{Environment.NewLine}    but it emailed: {string.Join(", ", emailed)}");

        if (before is not null && Difference(before, after!, Comparison.Exact) is { } changed)
            throw new PromiseBrokenException(because, $"{detail}{Environment.NewLine}    its {changed} changed");

        if (Declared.Gone is null || code == Code(Declared.Gone))
            _answers.TryAdd("sent again", 0);
    }

    // The rows an Every, DeletesEvery or Keeps statement picks out, as they are before the request.
    private async Task<IReadOnlyList<RowsBefore>> RowsBeforeAsync(object? subject, TRequest request, RequestCaller caller)
    {
        List<RowsBefore> found = [];

        for (int index = 0; index < Declared.OtherRows.Count; index++)
        {
            PromisedRows rows = Declared.OtherRows[index];

            if (rows.Kind == PromisedRowsKind.One)
                continue;

            object it = Declared.Subject is null ? request! : subject!;
            IReadOnlyList<object> all = await LoadAllAsync(rows.Row);
            found.Add(new RowsBefore(index, rows, [.. all.Where(row => Invoke(rows.Which, row, it, request, caller) is true)]));
        }

        return found;
    }

    private async Task CheckOtherRowsAsync(IReadOnlyList<RowsBefore> rowsBefore, object? it, TRequest request, RequestCaller caller, string trace)
    {
        foreach (PromisedRows rows in Declared.OtherRows.Where(rows => rows.Kind == PromisedRowsKind.One))
        {
            IReadOnlyList<object> all = await LoadAllAsync(rows.Row);
            object[] matching = [.. all.Where(row => Invoke(rows.Which, row, it, request, caller) is true)];

            if (matching.Length != 1 || Invoke(rows.Holds!, matching[0]) is not true)
            {
                string shown = matching.Length == 0 ? "none" : string.Join("; ", matching.Select(Shown));
                throw new PromiseBrokenException(
                    $"{typeof(TRequest).Name} {rows.Describe()}",
                    $"{trace}{Environment.NewLine}    it left {matching.Length}: {shown}");
            }

            if (EntityPromiseCheck.Broken(rows.Row, before: null, matching[0]) is { } broken)
                throw new PromiseBrokenException(broken, trace);
        }

        foreach (RowsBefore before in rowsBefore)
        {
            if (before.Matching.Count == 0)
                continue;

            _answers.TryAdd($"rows {before.Index}", 0);

            foreach (object row in before.Matching)
            {
                object? now = await FindAsync(before.Rows.Row, IdOf(row));
                bool deleted = now is null || now.GetType().GetProperty("IsDeleted")?.GetValue(now) is true;

                bool kept = before.Rows.Kind switch
                {
                    PromisedRowsKind.DeletesEvery => deleted,
                    PromisedRowsKind.Keeps => !deleted && Difference(row, now!, Comparison.Exact) is null,
                    _ => !deleted && Invoke(before.Rows.Holds!, now!) is true,
                };

                if (!kept)
                {
                    throw new PromiseBrokenException(
                        $"{typeof(TRequest).Name} {before.Rows.Describe()}",
                        $"{trace}{Environment.NewLine}    before: {Shown(row)}{Environment.NewLine}    after:  {(now is null ? "gone" : Shown(now))}");
                }

                if (!deleted && EntityPromiseCheck.Broken(before.Rows.Row, row, now!) is { } broken)
                    throw new PromiseBrokenException(broken, trace);
            }
        }
    }

    // The same request, with the member set to an address someone in the world has, and then to one nobody has.
    private async Task CheckAlikeAsync(PromiseWorld world, PromisedMember alike, TRequest request, WorldPerson caller, string trace)
    {
        string[] addresses = [world.People[0].Email, $"{world.Unique()}@nobody.example"];
        List<(int Status, string? Type, string Body)> answers = [];

        foreach (string address in addresses)
        {
            SetMember(request!, alike.Member, ConvertTo(MemberType(alike.Member), address));
            string caseId = Guid.NewGuid().ToString("N");
            (HttpResponseMessage sent, _, _) = await SendAsync(request, caller, caseId);
            using HttpResponseMessage response = sent;
            answers.Add(((int)response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsStringAsync()));
            host.Writes.Take(caseId);
        }

        if (answers[0] != answers[1])
        {
            throw new PromiseBrokenException(
                $"{typeof(TRequest).Name} answers alike whatever {alike.Text} is, known or not",
                $"{trace}{Environment.NewLine}    known ({addresses[0]}):   {Show(answers[0])}{Environment.NewLine}    unknown ({addresses[1]}): {Show(answers[1])}");
        }

        _answers.TryAdd("alike", 0);

        static string Show((int Status, string? Type, string Body) answer) => $"{answer.Status} {answer.Type} {answer.Body}";
    }

    // The same case in a fresh world, with the member set to something else: the same answer, and the same decision saved.
    private async Task CheckIgnoredAsync(Case @case, int callerIndex, PromisedMember ignored, HttpResponseMessage first, string? firstCode, string trace)
    {
        PromiseWorld world = await PromiseWorld.CreateAsync(host);
        WorldPerson caller = world.Callers[callerIndex];
        object? subjectId = @case.Subject is null ? null : await ArrangeAsync(world, @case.Subject);
        object? before = subjectId is null ? null : await LoadAsync(SubjectType!, subjectId);
        TRequest changed = Build(world, subjectId, before, @case.Arguments);

        object? value = Compile(ignored.Member).DynamicInvoke(changed);
        object? other = value is null ? NonNull(MemberType(ignored.Member)) : null;
        SetMember(changed!, ignored.Member, other);

        // The decision doesn't read the member, so it's what the request would have saved with any value of it.
        object predicted = await LoadAsync(SubjectType!, subjectId!);
        Invoke(Declared.Rule!, predicted, changed, CallerFor(world, caller));

        string caseId = Guid.NewGuid().ToString("N");
        (HttpResponseMessage sent, _, string? json) = await SendAsync(changed, caller, caseId);
        using HttpResponseMessage response = sent;
        string? code = await ProblemCodeAsync(response);
        host.Writes.Take(caseId);

        string because = $"{typeof(TRequest).Name} ignores {ignored.Text}";
        string detail = $"{trace}{Environment.NewLine} 2. the same, with {ignored.Text} {(other is null ? "null" : "set")}: sent {json}  ->  {(int)response.StatusCode} {code}";

        if (response.StatusCode != first.StatusCode || code != firstCode)
            throw new PromiseBrokenException(because, $"{detail}{Environment.NewLine}    expected {(int)first.StatusCode} {firstCode}".TrimEnd());

        object after = await LoadAsync(SubjectType!, subjectId!);

        if (Difference(predicted, after, Comparison.Saved) is { } differs)
            throw new PromiseBrokenException(because, $"{detail}{Environment.NewLine}    its {differs} isn't what it would have been");

        _answers.TryAdd("ignored", 0);
    }

    // The same request, sent twice at once by the same caller about the same entity, in a fresh world.
    private async Task RaceAsync(Case @case, int callerIndex)
    {
        PromiseWorld world = await PromiseWorld.CreateAsync(host);
        WorldPerson caller = world.Callers[callerIndex];
        object? subjectId = @case.Subject is null ? null : await ArrangeAsync(world, @case.Subject);
        object? before = subjectId is null ? null : await LoadAsync(SubjectType!, subjectId);
        TRequest request = Build(world, subjectId, before, @case.Arguments);
        Expected expected = await PredictAsync(world, caller, CallerFor(world, caller), before, request);
        object? keptFrom = expected.SetRow is { } toSet ? await RowWithKeyOfAsync(toSet) : null;

        string[] caseIds = [Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N")];
        (HttpResponseMessage Response, string Path, string? Json)[] sent =
            await Task.WhenAll(caseIds.Select(caseId => SendAsync(request, caller, caseId)));

        try
        {
            (int Status, string? Code)[] answers = [.. await Task.WhenAll(sent.Select(async one => ((int)one.Response.StatusCode, await ProblemCodeAsync(one.Response))))];
            string because = $"{typeof(TRequest).Name} keeps its promise when it's sent twice at once";
            string trace =
                $"   world: a fresh one; it is {@case.Subject?.Description ?? "about nothing"}{Environment.NewLine}" +
                $" 1. {caller} sends {Endpoint.Method} {sent[0].Path}{(@case.Body is { } body ? $" with {body}" : "")} twice at once" +
                $"  ->  {string.Join(" and ", answers.Select(answer => $"{answer.Status} {answer.Code}".TrimEnd()))}";

            bool Acceptable((int Status, string? Code) answer) =>
                answer.Status == Endpoint.Success
                || (answer.Status == 409 && (answer.Code == Code(typeof(PersistenceErrors.Changed)) || answer.Code == Code(typeof(PersistenceErrors.Duplicate))))
                || (expected.Deleted && answer.Code == Code(Declared.NotFound!))
                || (expected.Deleted && Declared.Gone is { } gone && answer.Code == Code(gone));

            if (!answers.All(Acceptable) || !answers.Any(answer => answer.Status == Endpoint.Success))
            {
                string got = string.Join(Environment.NewLine, await Task.WhenAll(sent.Select(async one => $"    got {await one.Response.Content.ReadAsStringAsync()}")));
                throw new PromiseBrokenException(because, $"{trace}{Environment.NewLine}    expected each to succeed or get a 409, and one to succeed{Environment.NewLine}{got}");
            }

            _answers.TryAdd("raced", 0);

            object? after = subjectId is null ? null : await LoadAsync(SubjectType!, subjectId);

            if (expected.State is { } decided && Difference(decided, after!, Comparison.Saved) is { } differs)
                throw new PromiseBrokenException(because, $"{trace}{Environment.NewLine}    its {differs} isn't what the {SubjectType!.Name} decided");

            if (expected.Deleted && after?.GetType().GetProperty("IsDeleted")?.GetValue(after) is not true)
                throw new PromiseBrokenException(because, $"{trace}{Environment.NewLine}    it isn't deleted");

            if (expected.SetRow is { } promisedRow && (await SetDifferenceAsync(promisedRow, keptFrom)).Wrong is { } wrong)
                throw new PromiseBrokenException(because, $"{trace}{Environment.NewLine}    {wrong}");
        }
        finally
        {
            foreach ((HttpResponseMessage response, _, _) in sent)
                response.Dispose();

            foreach (string caseId in caseIds)
                host.Writes.Take(caseId);
        }
    }

    // In the order the pipeline and handlers check: signed in, can see it, may send it, its rules, then what it does.
    private async Task<Expected> PredictAsync(PromiseWorld world, WorldPerson caller, RequestCaller asCaller, object? subject, TRequest request)
    {
        OrganizationId[] organizations = subject is null ? [] : Subjects.OrganizationsOf(world, subject);
        ApplicationUserId? user = subject is ApplicationUser person ? person.Id : (ApplicationUserId?)null;

        if (!Declared.AllowedFor.HasFlag(Audience.Anyone) && caller.Token is null)
            return Expected.Refused("401", typeof(RequestErrors.Unauthenticated), "only someone signed in may send it");

        if (Declared.Subject is not null && !world.Includes(Declared.SeenBy, caller, organizations, user))
            return Expected.Refused("404", Declared.NotFound!, $"a caller who can't see the {Declared.Subject.Name} gets {Code(Declared.NotFound!)}, as if it didn't exist");

        if (!world.Includes(Declared.AllowedFor, caller, organizations, user))
        {
            Expected forbidden = Expected.Refused("403", typeof(RequestErrors.Forbidden), $"only {LineStartingWith("sent by")["sent by ".Length..]} may send it");

            return Declared.NotEnoughFor != 0 && world.Includes(Declared.NotEnoughFor, caller, organizations, user)
                ? forbidden with { Because = $"{typeof(TRequest).Name} {LineStartingWith("being ")}", Reached = ["not enough"] }
                : forbidden;
        }

        for (int index = 0; index < Declared.RuleRefusals.Count; index++)
        {
            PromisedRefusal refusal = Declared.RuleRefusals[index];

            if (Invoke(refusal.When, subject, request, asCaller, new SavedData(Any)) is true)
                return Expected.Refused($"rule {index}", refusal.Error, $"{typeof(TRequest).Name} refuses with {Code(refusal.Error)} when {refusal.Text}");
        }

        switch (Declared.Effect)
        {
            case RequestEffect.Reads:
                return new Expected([new(Endpoint.Success, null)], "succeeded", "an allowed caller reads it") { ChangesNothing = true };

            case RequestEffect.Answers:
                return new Expected([new(Endpoint.Success, null)], "succeeded", "it succeeds for anyone allowed, whatever they send");

            case RequestEffect.Deletes:
                return new Expected([new(Endpoint.Success, null)], "succeeded", "an allowed caller deletes it") { Deleted = true };

            case RequestEffect.Replaces:
                return new Expected([new(Endpoint.Success, null)], "succeeded", $"{typeof(TRequest).Name} {EffectLine()}");

            case RequestEffect.Sets:
                return new Expected([new(Endpoint.Success, null)], "succeeded", $"{typeof(TRequest).Name} {EffectLine()}")
                {
                    SetRow = Declared.SetRow!.Make(await LoadAsync(SubjectType!, IdOf(subject!)), request!),
                };

            case RequestEffect.Lists:
                return new Expected([new(Endpoint.Success, null)], "succeeded", "an allowed caller gets the list")
                {
                    ChangesNothing = true,
                    Listed = world.Includes(Declared.SeenBy, caller, organizations, user),
                };

            case RequestEffect.Refuses:
                return new Expected(
                    [.. Declared.Refusals.Select(error => new Answer(OutcomeHttpExtensions.StatusCodeOf(error), Code(error)))],
                    "refused",
                    $"it refuses an input it doesn't know with {string.Join(" or ", Declared.Refusals.Select(Code))}")
                { ChangesNothing = true };

            case RequestEffect.ReadsIf:
            {
                object copy = await LoadAsync(SubjectType!, IdOf(subject!));

                return Invoke(Declared.Rule!, copy) is true
                    ? new Expected([new(Endpoint.Success, null)], "succeeded", $"{typeof(TRequest).Name} {EffectLine()}") { ChangesNothing = true }
                    : Expected.Refused("refused", Declared.Otherwise!, $"{typeof(TRequest).Name} {EffectLine()}");
            }

            case RequestEffect.Does:
            {
                object copy = await LoadAsync(SubjectType!, IdOf(subject!));
                Error? error = ErrorOf(Invoke(Declared.Rule!, copy, request, asCaller));

                return error is null
                    ? new Expected([new(Endpoint.Success, null)], "succeeded", $"{typeof(TRequest).Name} {EffectLine()}") { State = copy }
                    : new Expected([new(error.ToStatusCode(), error.Code)], "refused", $"{typeof(TRequest).Name} {EffectLine()}: {error.Code}") { ChangesNothing = true };
            }

            case RequestEffect.Creates:
            {
                object made = subject is null
                    ? Invoke(Declared.Rule!, request, asCaller)!
                    : Invoke(Declared.Rule!, await LoadAsync(SubjectType!, IdOf(subject)), request, asCaller)!;

                return new Expected([new(Endpoint.Success, null)], "succeeded", $"{typeof(TRequest).Name} {EffectLine()}") { Created = made };
            }

            default:
                throw new NotSupportedException($"RequestEffect.{Declared.Effect} isn't checked yet.");
        }
    }

    // Who the caller is, as a promise's rule sees them: what they can look up, and which organizations they manage.
    private RequestCaller CallerFor(PromiseWorld world, WorldPerson caller) =>
        new(caller.Id, caller.Organization, DateTime.UtcNow)
        {
            Lookup = Find,
            Managed = organization => caller.Token is not null
                                      && (caller.IsSystemAdmin
                                          || world.Memberships.Any(membership => membership.User == caller.Id
                                                                                 && membership.IsActive
                                                                                 && membership.IsAdmin
                                                                                 && membership.Organization == organization)),
        };

    private async Task<object> ArrangeAsync(PromiseWorld world, SubjectSpec subject)
    {
        using IServiceScope scope = host.Services.CreateScope();
        return await subject.ArrangeAsync(world, scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    // The request as the handler gets it: the route's IDs, the generated body, and every other member at its default.
    // A route value that isn't the subject's ID but one of its own members, such as the OrganizationId of a membership
    // the route names inside its organization, is taken from the subject.
    private static TRequest Build(PromiseWorld world, object? subjectId, object? subject, object?[] arguments)
    {
        bool subjectUsed = false;

        object? Argument(ParameterInfo parameter, object? generated)
        {
            if (parameter.GetCustomAttribute<FromBodyAttribute>() is not null)
                return ((BodySpec)generated!).Make(world);

            if (parameter.GetCustomAttribute<FromRouteAttribute>() is null)
                return parameter.HasDefaultValue ? parameter.DefaultValue : null;

            if (subjectId is not null && !subjectUsed && parameter.ParameterType == subjectId.GetType())
            {
                subjectUsed = true;
                return subjectId;
            }

            if (subject?.GetType().GetProperty(parameter.Name!, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase) is { } own
                && own.PropertyType == parameter.ParameterType)
                return own.GetValue(subject);

            if (parameter.ParameterType == typeof(FeatureId))
                return world.Feature;

            return generated ?? throw new NotSupportedException(
                $"{typeof(TRequest).Name}'s route value {parameter.Name} isn't the entity it's about, and nothing makes one: add it to {nameof(Build)}.");
        }

        return (TRequest)Constructor.Invoke([.. Parameters.Select((parameter, index) => Argument(parameter, arguments[index]))]);
    }

    private static Gen<object?[]> Arguments()
    {
        Gen<object?[]> arguments = Gen.Const(Array.Empty<object?>());

        foreach (ParameterInfo parameter in Parameters)
        {
            Gen<object?> argument =
                parameter.GetCustomAttribute<FromBodyAttribute>() is not null ? RequestInputs.Body(parameter.ParameterType).Select(body => (object?)body)
                : parameter.GetCustomAttribute<FromRouteAttribute>() is not null && parameter.ParameterType.IsEnum ? RequestInputs.RouteValue(parameter.ParameterType).Select(value => (object?)value)
                : Gen.Const<object?>(() => null);

            arguments = Gen.Select(arguments, argument, (before, next) => before.Append(next).ToArray());
        }

        return arguments;
    }

    private async Task<(HttpResponseMessage Response, string Path, string? Json)> SendAsync(TRequest request, WorldPerson caller, string caseId)
    {
        string path = Regex.Replace(Endpoint.Route, @"\{(\w+)(:[^}]*)?\}", match =>
        {
            ParameterInfo parameter = Parameters.Single(candidate => string.Equals(candidate.Name, match.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
            return Uri.EscapeDataString(typeof(TRequest).GetProperty(parameter.Name!)!.GetValue(request)!.ToString()!);
        });

        HttpRequestMessage message = new(Endpoint.Method, path);
        message.Headers.Add(PromiseHost.CaseHeader, caseId);

        if (caller.Token is not null)
            message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", caller.Token);

        string? json = null;

        if (Parameters.SingleOrDefault(parameter => parameter.GetCustomAttribute<FromBodyAttribute>() is not null) is { } bodyParameter)
        {
            object body = typeof(TRequest).GetProperty(bodyParameter.Name!)!.GetValue(request)!;
            string mediaType = Endpoint.Method == HttpMethod.Patch ? "application/merge-patch+json" : "application/json";
            json = Serialize(body);
            message.Content = new StringContent(json, Encoding.UTF8, mediaType);
        }

        return (await host.Client.SendAsync(message), path, json);
    }

    // As the client would send it: a member of a merge patch that isn't set is left out, not sent as null.
    private string Serialize(object body)
    {
        JsonObject json = JsonSerializer.SerializeToNode(body, body.GetType(), _json)!.AsObject();

        foreach (PropertyInfo property in body.GetType().GetProperties())
        {
            bool isOptional = property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(Optional<>);

            if (isOptional && property.PropertyType.GetProperty(nameof(Optional<>.IsSet))!.GetValue(property.GetValue(body)) is false)
                json.Remove(_json.PropertyNamingPolicy?.ConvertName(property.Name) ?? property.Name);
        }

        return json.ToJsonString(_json);
    }

    // On any page, following nextCursor: a list sorted by name needn't put the newest row first.
    private async Task<bool> ListsAsync(HttpResponseMessage response, object subjectId, WorldPerson caller, string path)
    {
        string body = await response.Content.ReadAsStringAsync();

        for (int pages = 1; ; pages++)
        {
            using JsonDocument page = JsonDocument.Parse(body);

            if (page.RootElement.GetProperty("data").EnumerateArray().Any(item => item.GetProperty("id").GetString() == subjectId.ToString()))
                return true;

            if (!page.RootElement.TryGetProperty("nextCursor", out JsonElement next) || next.ValueKind != JsonValueKind.String || pages == 100)
                return false;

            using HttpRequestMessage message = new(HttpMethod.Get, $"{path}?cursor={Uri.EscapeDataString(next.GetString()!)}");

            if (caller.Token is not null)
                message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", caller.Token);

            using HttpResponseMessage nextPage = await host.Client.SendAsync(message);
            body = await nextPage.Content.ReadAsStringAsync();
        }
    }

    // The new entity, by the ID at the end of the Location the response gives.
    private async Task<object> CreatedAsync(HttpResponseMessage response, Type entity, string trace)
    {
        string location = response.Headers.Location?.ToString()
            ?? throw new PromiseBrokenException($"{typeof(TRequest).Name} {EffectLine()}", $"{trace}{Environment.NewLine}    with no Location");

        Type idType = entity.GetProperty("Id")!.PropertyType;
        object id = idType.GetMethod("Parse", [typeof(string), typeof(IFormatProvider)])!.Invoke(null, [location.TrimEnd('/').Split('/')[^1], null])!;

        return await LoadAsync(entity, id);
    }

    private async Task<object> LoadAsync(Type entity, object id) =>
        await FindAsync(entity, id) ?? throw new InvalidOperationException($"There's no {entity.Name} {id}.");

    private async Task<object?> FindAsync(Type entity, object id)
    {
        MethodInfo load = GetType().GetMethod(nameof(FindTypedAsync), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(entity);
        return await (Task<object?>)load.Invoke(this, [id])!;
    }

    // For caller.Find in a promise's factory, which runs synchronously.
    private object Find(Type entity, object id) => LoadAsync(entity, id).GetAwaiter().GetResult();

    // For saved.Any in a promise's rule, which runs synchronously: every row, as no query filter hides it.
    private bool Any(Type entity, LambdaExpression condition)
    {
        MethodInfo any = GetType().GetMethod(nameof(AnyTyped), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(entity);
        return (bool)any.Invoke(this, [condition])!;
    }

    private bool AnyTyped<TEntity>(LambdaExpression condition) where TEntity : class
    {
        using IServiceScope scope = host.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        return db.Set<TEntity>().IgnoreQueryFilters().Any((Expression<Func<TEntity, bool>>)condition);
    }

    // The live rows with the key of the row a Sets promise makes: the database's unique index allows one at most.
    private async Task<object[]> RowsWithKeyOfAsync(object promised)
    {
        IReadOnlyList<object> rows = await LoadAllAsync(Declared.Result!);

        return
        [
            .. rows.Where(row => row.GetType().GetProperty("IsDeleted")?.GetValue(row) is not true
                                 && Declared.SetRow!.Key.All(field => Equals(field.Property.GetValue(row), field.Property.GetValue(promised)))),
        ];
    }

    private async Task<object?> RowWithKeyOfAsync(object promised) => (await RowsWithKeyOfAsync(promised)).SingleOrDefault();

    // Exactly one live row with the promised key, whose key and set fields are the promised row's, and whose other
    // fields are what the row already there had, or else what the promised row has.
    private async Task<(string? Wrong, object? Set)> SetDifferenceAsync(object promised, object? keptFrom)
    {
        object[] rows = await RowsWithKeyOfAsync(promised);

        if (rows.Length != 1)
            return ($"it left {rows.Length}: {(rows.Length == 0 ? "none" : string.Join("; ", rows.Select(Shown)))}", null);

        foreach (PromisedField field in Declared.SetRow!.Fields)
        {
            bool kept = field.Kind == PromisedFieldKind.Kept && keptFrom is not null;
            object? expected = field.Property.GetValue(kept ? keptFrom! : promised);
            object? saved = field.Property.GetValue(rows[0]);

            if (!Equals(expected, saved))
            {
                string what = kept ? "what it had before" : "what the promise set";
                return ($"its {field.Property.Name} ({expected ?? "null"}, saved as {saved ?? "null"}) isn't {what}", rows[0]);
            }
        }

        return (null, rows[0]);
    }

    private async Task<IReadOnlyList<object>> LoadAllAsync(Type entity)
    {
        MethodInfo load = GetType().GetMethod(nameof(LoadAllTypedAsync), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(entity);
        return await (Task<IReadOnlyList<object>>)load.Invoke(this, null)!;
    }

    // Every row, deleted or not, with the entities it refers to, so a condition can read them.
    private async Task<IReadOnlyList<object>> LoadAllTypedAsync<TEntity>() where TEntity : class
    {
        using IServiceScope scope = host.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        return [.. await WithReferences(db, db.Set<TEntity>().IgnoreQueryFilters().AsNoTracking()).ToListAsync()];
    }

    private async Task<object?> FindTypedAsync<TEntity>(object id) where TEntity : class
    {
        using IServiceScope scope = host.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        ParameterExpression entity = Expression.Parameter(typeof(TEntity), "entity");
        Expression<Func<TEntity, bool>> hasId = Expression.Lambda<Func<TEntity, bool>>(
            Expression.Equal(Expression.Property(entity, "Id"), Expression.Constant(id, id.GetType())), entity);

        return await WithReferences(db, db.Set<TEntity>().IgnoreQueryFilters().AsNoTracking()).SingleOrDefaultAsync(hasId);
    }

    private static IQueryable<TEntity> WithReferences<TEntity>(ApplicationDbContext db, IQueryable<TEntity> rows) where TEntity : class
    {
        foreach (INavigation navigation in db.Model.FindEntityType(typeof(TEntity))!.GetNavigations().Where(navigation => !navigation.IsCollection))
            rows = rows.Include(navigation.Name);

        return rows;
    }

    // A row's value-type and text members, for a failure.
    private static string Shown(object row) => string.Join(", ", row.GetType().GetProperties()
        .Where(property => property.PropertyType.IsValueType || property.PropertyType == typeof(string))
        .Where(property => property.Name is not ("CreatedOn" or "CreatedById" or "LastUpdatedOn" or "LastUpdatedById" or "DeletedOn" or "DeletedById" or "Version"))
        .Select(property => $"{property.Name} {property.GetValue(row) ?? "null"}"));

    private static object IdOf(object entity) => entity.GetType().GetProperty("Id")!.GetValue(entity)!;

    private static object? Invoke(Delegate rule, params object?[] arguments)
    {
        try
        {
            return rule.DynamicInvoke(arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            throw error.InnerException;
        }
    }

    private static Delegate Compile(LambdaExpression member) => member.Compile();

    private static Type MemberType(LambdaExpression member) => member.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert
        ? convert.Operand.Type
        : member.Body.Type;

    // Sets the member a lambda such as request => request.Body.Email names, on the object the lambda's path leads to.
    private static void SetMember(object request, LambdaExpression member, object? value)
    {
        Expression body = member.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : member.Body;

        if (body is not MemberExpression { Member: PropertyInfo property } access)
            throw new NotSupportedException($"{member} isn't a property of the request: name one, such as request => request.Body.Email.");

        object owner = Expression.Lambda(access.Expression!, member.Parameters).Compile().DynamicInvoke(request)!;
        property.SetValue(owner, value);
    }

    private static object? ConvertTo(Type type, string text)
    {
        if (type == typeof(string))
            return text;

        MethodInfo? fromText = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(method => method.Name == "op_Implicit" && method.ReturnType == type && method.GetParameters() is [{ ParameterType: var from }] && from == typeof(string));

        return fromText?.Invoke(null, [text]) ?? throw new NotSupportedException($"A {type.Name} can't be made from text, so AlikeFor can't set it.");
    }

    // A value that isn't null, for a member the case left null: an empty one of its type.
    private static object NonNull(Type type) =>
        type == typeof(string) ? "ignored" : Activator.CreateInstance(Nullable.GetUnderlyingType(type) ?? type)!;

    // What an entity method returned: nothing or itself when it succeeded, an error, or an Errors<...> union holding one.
    private static Error? ErrorOf(object? decided) => decided switch
    {
        null => null,
        Error error => error,
        _ => decided.GetType().GetProperty("Value")?.GetValue(decided) as Error,
    };

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json")
            return null;

        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return problem.RootElement.TryGetProperty(OutcomeHttpExtensions.CodeExtension, out JsonElement code) ? code.GetString() : null;
    }

    private static string Code(Type error) => OutcomeHttpExtensions.CodeOf(error);

    private static string LineStartingWith(string start) => Declared.Describe().First(line => line.StartsWith(start, StringComparison.Ordinal));

    private static string EffectLine()
    {
        string[] lines = [.. Declared.Describe()];
        int rules = Declared.RuleRefusals.Count + (Declared.Subject is null ? 0 : 1) + 1 + (Declared.NotEnoughFor != 0 ? 1 : 0);
        return lines[rules];
    }

    private static (string Key, string Line)[] RequiredOf()
    {
        List<(string, string)> required =
        [
            Declared.Effect == RequestEffect.Refuses ? ("refused", EffectLine()) : ("succeeded", $"{EffectLine()} (for a caller who may send it)"),
        ];

        if (Declared.NotEnoughFor != 0)
            required.Add(("not enough", LineStartingWith("being ")));

        if (Declared.SetRow?.Fields.Any(field => field.Kind == PromisedFieldKind.Kept) is true)
            required.Add(("kept", $"{Declared.SetRow.Describe().Last()} (for a row already there)"));

        for (int index = 0; index < Declared.RuleRefusals.Count; index++)
            required.Add(($"rule {index}", $"refuses with {Code(Declared.RuleRefusals[index].Error)} when {Declared.RuleRefusals[index].Text}"));

        for (int index = 0; index < Declared.OtherRows.Count; index++)
        {
            if (Declared.OtherRows[index].Kind != PromisedRowsKind.One)
                required.Add(($"rows {index}", Declared.OtherRows[index].Describe()));
        }

        if (Declared.Replacement is not null)
        {
            required.Add(("added", $"{EffectLine()} (one that's added)"));
            required.Add(("taken away", $"{EffectLine()} (one that's taken away)"));
            required.Add(("stayed", $"{EffectLine()} (one that stays)"));
        }

        foreach (PromisedEmail email in Declared.Emailed)
            required.Add(($"emails {email.Describe()}", email.Describe()));

        for (int index = 0; index < Declared.AfterIt.Count; index++)
            required.Add(($"afterwards {index}", Declared.AfterIt[index].Describe()));

        if (Declared.ChangesNothingAgain || Declared.Gone is not null)
            required.Add(("sent again", Declared.Gone is null ? "sent again, changes nothing" : $"sent again, gets {Code(Declared.Gone)}"));

        foreach (PromisedChange change in Declared.AlsoChanged)
            required.Add(($"changed {change.Entity.Name}", $"also saves {change.Entity.Name}, because {change.Because}"));

        if (Declared.Alike is not null)
            required.Add(("alike", LineStartingWith("answers alike")));

        if (Declared.Ignored.Count > 0)
            required.Add(("ignored", LineStartingWith("ignores")));

        return [.. required];
    }

    /// <summary>
    /// Returns the first public property, of a value type or text, whose values differ; collections and other entities
    /// aren't compared. <see cref="Comparison.Saved"/> leaves out what every save changes (the version, who and when)
    /// and compares times only by whether they're set, since the server's clock isn't the prediction's.
    /// <see cref="Comparison.Created"/> also leaves out what the database gives a new row (its ID and audit fields), a
    /// and a salted hash. A foreign key the factory sets through its navigation, such as <c>Role.Organization</c>, is
    /// compared with the navigation's ID.
    /// </summary>
    private static string? Difference(object expected, object actual, Comparison comparison)
    {
        foreach (PropertyInfo property in expected.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            Type type = property.PropertyType;

            if (property.GetIndexParameters().Length > 0 || !(type.IsValueType || type == typeof(string)))
                continue;

            if (comparison != Comparison.Exact && property.Name is nameof(IVersioned.Version) or "LastUpdatedOn" or "LastUpdatedById")
                continue;

            object? left = property.GetValue(expected);
            object? right = property.GetValue(actual);

            if (comparison == Comparison.Created)
            {
                bool generated = property.Name is "Id" or "CreatedOn" or "CreatedById" or "DeletedOn" or "DeletedById"
                                 || property.Name.EndsWith("Hash", StringComparison.Ordinal);

                if (generated)
                    continue;

                // A key the factory sets through its navigation, such as Role.Organization: the database fills it in
                // from the navigation, so compare it with the navigation's ID.
                if (property.Name.EndsWith("Id", StringComparison.Ordinal)
                    && Equals(left, Activator.CreateInstance(type))
                    && expected.GetType().GetProperty(property.Name[..^2]) is { } navigation)
                {
                    if (navigation.GetValue(expected) is not { } related)
                        continue;

                    left = IdOf(related);
                }
            }

            bool isTime = type == typeof(DateTime) || type == typeof(DateTime?);
            bool same = comparison != Comparison.Exact && isTime ? (left is null) == (right is null) : Equals(left, right);

            if (!same)
                return $"{property.Name} ({left ?? "null"}, saved as {right ?? "null"})";
        }

        return null;
    }

    private static RequestPromises<TRequest> Declare()
    {
        RequestPromises<TRequest> promises = new();
        TRequest.Promises(promises);
        return promises;
    }

    private static (string, HttpMethod, int) EndpointOf()
    {
        CommandAttribute? command = typeof(TRequest).GetCustomAttribute<CommandAttribute>();
        QueryAttribute? query = typeof(TRequest).GetCustomAttribute<QueryAttribute>();

        Type handler = typeof(TRequest).Assembly.GetTypes()
            .SelectMany(type => type.GetInterfaces())
            .First(contract => contract.IsGenericType
                               && contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                               && contract.GetGenericArguments()[0] == typeof(TRequest));

        bool done = handler.GetGenericArguments()[1].GetGenericArguments()[0] == typeof(Done);

        if (query is not null)
            return (query.Route, HttpMethod.Get, 200);

        if (command is null)
            throw new InvalidOperationException($"{typeof(TRequest).Name} has no command or query attribute, so it has no route.");

        HttpMethod method = command.Type switch
        {
            CommandType.Post => HttpMethod.Post,
            CommandType.Put => HttpMethod.Put,
            CommandType.Patch => HttpMethod.Patch,
            CommandType.Delete => HttpMethod.Delete,
            _ => throw new NotSupportedException($"CommandType.{command.Type}"),
        };

        int success = done || command is DeleteCommandAttribute ? 204 : command is CreateCommandAttribute ? 201 : 200;

        return (command.Route, method, success);
    }

    private enum Comparison
    {
        Exact,
        Saved,
        Created,
    }

    private sealed record Case(SubjectSpec? Subject, object?[] Arguments)
    {
        public BodySpec? Body => Arguments.OfType<BodySpec>().SingleOrDefault();

        public override string ToString() =>
            $"{typeof(TRequest).Name} about {Subject?.Description ?? "nothing"}" +
            $"{(Body is { } body ? $", with {body}" : "")}" +
            $"{string.Concat(Arguments.Where(argument => argument is Enum).Select(argument => $", {argument}"))}";
    }

    private sealed record Answer(int Status, string? Code);

    private sealed record Expected(Answer[] Answers, string Kind, string Because)
    {
        public bool ChangesNothing { get; init; }
        public object? State { get; init; }
        public bool Deleted { get; init; }
        public bool? Listed { get; init; }
        public object? Created { get; init; }
        public object? SetRow { get; init; }
        public string[] Reached { get; init; } = [];

        public static Expected Refused(string kind, Type error, string because) =>
            new([new Answer(OutcomeHttpExtensions.StatusCodeOf(error), OutcomeHttpExtensions.CodeOf(error))], kind, because) { ChangesNothing = true };
    }
}

/// <summary>Checks an entity's own promises (<see cref="IHasPromises{T}"/>) on a saved value.</summary>
internal static class EntityPromiseCheck
{
    /// <summary>Returns the first promise broken, or <see langword="null"/> when they all hold or the type makes none.</summary>
    /// <param name="type">The entity's type.</param>
    /// <param name="before">The value before the request, for <c>Once</c> promises; <see langword="null"/> for a new one.</param>
    /// <param name="after">The value as saved.</param>
    public static string? Broken(Type type, object? before, object after)
    {
        bool makesPromises = type.GetInterfaces().Any(contract =>
            contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IHasPromises<>) && contract.GetGenericArguments()[0] == type);

        if (!makesPromises)
            return null;

        return (string?)typeof(EntityPromiseCheck)
            .GetMethod(nameof(BrokenOf), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(type)
            .Invoke(null, [before, after]);
    }

    private static string? BrokenOf<T>(T? before, T after) where T : class, IHasPromises<T>
    {
        Promises<T> promises = new();
        T.Promises(promises);

        foreach (AlwaysPromise<T> always in promises.AlwaysPromises)
        {
            if (!always.Condition(after))
                return always.Name;
        }

        foreach (OncePromise<T> once in promises.OncePromises)
        {
            if (before is not null && once.Condition(before) && once.Then is { } then && !then(after, before))
                return $"once {once.Name}, {once.ThenName}";
        }

        return null;
    }
}
