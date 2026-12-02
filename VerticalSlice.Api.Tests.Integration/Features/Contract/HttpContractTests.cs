using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Features.Contract;

/// <summary>
/// The protocol every endpoint follows, shown on the todo endpoints: bare resources, 201 with Location, 204 for
/// nothing to return, ETags with conditional requests, JSON Merge Patch, cursor paging, unknown query parameters
/// refused, Idempotency-Key replays, and the headers on every response. See README "API contract".
/// </summary>
public class HttpContractTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    // Headers and bodies

    [Fact(DisplayName = "Contract: every response carries Request-Id, Cache-Control: no-store and nosniff; a problem's traceId is the Request-Id")]
    public async Task EveryResponse_CarriesTheStandardHeaders()
    {
        await SignIn(Client);

        HttpResponseMessage ok = await Client.GetAsync(Routes.Todos.Collection);
        HttpResponseMessage problem = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", FakeData.UnknownId));

        foreach (HttpResponseMessage response in new[] { ok, problem })
        {
            response.Headers.GetValues("Request-Id").Single().Should().NotBeNullOrWhiteSpace();
            response.Headers.CacheControl!.NoStore.Should().BeTrue();
            response.Headers.GetValues("X-Content-Type-Options").Single().Should().Be("nosniff");
        }

        JsonElement body = await problem.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("traceId").GetString().Should().Be(problem.Headers.GetValues("Request-Id").Single());
    }

    [Fact(DisplayName = "Contract: no token is a 401 problem, request.unauthenticated, with WWW-Authenticate: Bearer")]
    public async Task NoToken_IsUnauthenticatedProblem()
    {
        HttpResponseMessage response = await Client.GetAsync(Routes.Todos.Collection);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle(header => header.Scheme == "Bearer");
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().Should().Be("request.unauthenticated");
        problem.GetProperty("type").GetString().Should().EndWith("/problems/request.unauthenticated");
    }

    [Fact(DisplayName = "Contract: a body that isn't JSON is a 415 problem, request.unsupported_media_type")]
    public async Task NonJsonBody_IsUnsupportedMediaType()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.PostAsync(Routes.Todos.Collection, new StringContent("title=x", Encoding.UTF8, "application/x-www-form-urlencoded"));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("request.unsupported_media_type");
    }

    [Fact(DisplayName = "Contract: a path no endpoint has is a 404 problem, request.route_not_found")]
    public async Task UnknownPath_IsRouteNotFoundProblem()
    {
        HttpResponseMessage response = await Client.GetAsync("/api/v1/nothing-here");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("request.route_not_found");
    }

    [Fact(DisplayName = "Contract: a method the path doesn't take is a 405 problem with Allow")]
    public async Task WrongMethod_IsMethodNotAllowedProblem()
    {
        HttpResponseMessage response = await Client.PutAsJsonAsync(Routes.Todos.Collection, new { });

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        response.Content.Headers.Allow.Should().Contain(["GET", "POST"]);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("request.method_not_allowed");
    }

    [Theory(DisplayName = "Contract: an Accept that rules out JSON is a 406 problem, request.not_acceptable, and changes nothing")]
    [InlineData("application/xml")]
    [InlineData("text/html, application/xml;q=0.9")]
    [InlineData("application/json;q=0, */*")]
    public async Task AcceptWithoutJson_IsNotAcceptableProblem(string accept)
    {
        await SignIn(Client);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, Routes.Todos.Collection) { Content = JsonContent.Create(new { title = "Never created" }) };
        request.Headers.TryAddWithoutValidation("Accept", accept);

        HttpResponseMessage response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotAcceptable);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("request.not_acceptable");
        (await Client.GetFromJsonAsync<JsonElement>(Routes.Todos.Collection)).GetProperty("data").GetArrayLength().Should().Be(0);
    }

    [Theory(DisplayName = "Contract: an Accept that allows JSON, or can't be read, gets JSON")]
    [InlineData("*/*")]
    [InlineData("application/*")]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("text/html, application/xhtml+xml, */*;q=0.8")]
    [InlineData("not a media type")]
    public async Task AcceptWithJson_IsServed(string accept)
    {
        await SignIn(Client);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, Routes.Todos.Collection);
        request.Headers.TryAddWithoutValidation("Accept", accept);

        HttpResponseMessage response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
    }

    [Theory(DisplayName = "Contract: a problem is written whatever form of Accept allows JSON")]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("application/json")]
    [InlineData("application/*;q=0.5")]
    public async Task ProblemWithAccept_KeepsItsStatus(string accept)
    {
        await SignIn(Client);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/nothing-here");
        request.Headers.TryAddWithoutValidation("Accept", accept);

        HttpResponseMessage response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().Should().Be("request.route_not_found");
        problem.GetProperty("traceId").GetString().Should().Be(response.Headers.GetValues("Request-Id").Single());
    }

    // Create, read, conditional requests

    [Fact(DisplayName = "Contract: create is 201 with Location and ETag, and Location reads the same resource back")]
    public async Task Create_Returns201WithLocation()
    {
        await SignIn(Client);

        HttpResponseMessage created = await Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "Located" });

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        TodoViewModel todo = (await created.Content.ReadResourceAsync<TodoViewModel>())!;
        created.Headers.Location!.OriginalString.Should().Be($"/api/v1/todos/{todo.Id}");
        created.ETag.Should().Be("\"1\"", because: "a new resource is version 1");
        todo.UpdatedAt.Should().Be(todo.CreatedAt, because: "it hasn't changed since it was created");

        HttpResponseMessage read = await Client.GetAsync(created.Headers.Location);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        (await read.Content.ReadResourceAsync<TodoViewModel>())!.Id.Should().Be(todo.Id);
        read.ETag.Should().Be(created.ETag);
    }

    [Fact(DisplayName = "Contract: a null member is left out of the body rather than sent as null")]
    public async Task NullMembers_AreOmitted()
    {
        await SignIn(Client);

        HttpResponseMessage created = await Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "No notes" });
        JsonElement body = await created.Content.ReadFromJsonAsync<JsonElement>();

        body.TryGetProperty("notes", out _).Should().BeFalse();
        body.TryGetProperty("completedAt", out _).Should().BeFalse();
        body.TryGetProperty("version", out _).Should().BeFalse(because: "the version is sent as the ETag, not in the body");
    }

    [Fact(DisplayName = "Contract: GET with If-None-Match set to the current ETag is 304 with no body")]
    public async Task IfNoneMatch_CurrentETag_Is304()
    {
        await SignIn(Client);
        HttpResponseMessage created = await CreateTodo(Client, "Cached");

        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, created.Headers.Location);
        request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(created.ETag));
        HttpResponseMessage response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotModified);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
        response.ETag.Should().Be(created.ETag);
    }

    [Fact(DisplayName = "Contract: PUT with a stale If-Match is a 412 problem and changes nothing; with the current ETag it succeeds with a new one")]
    public async Task IfMatch_GuardsAgainstLostUpdates()
    {
        await SignIn(Client);
        HttpResponseMessage created = await CreateTodo(Client, "Version 1");
        string location = created.Headers.Location!.OriginalString;

        HttpResponseMessage first = await Put(location, created.ETag, new TodoCreateDTO { Title = "Version 2" });
        HttpResponseMessage stale = await Put(location, created.ETag, new TodoCreateDTO { Title = "Lost update" });

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        first.ETag.Should().NotBe(created.ETag);

        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("request.precondition_failed");

        TodoViewModel stored = (await (await Client.GetAsync(location)).Content.ReadResourceAsync<TodoViewModel>())!;
        stored.Title.Should().Be("Version 2");
    }

    [Fact(DisplayName = "Contract: If-Match is optional: a PUT without it updates the current version")]
    public async Task IfMatch_IsOptional()
    {
        await SignIn(Client);
        HttpResponseMessage created = await CreateTodo(Client, "Unconditional");

        HttpResponseMessage response = await Client.PutAsJsonAsync(created.Headers.Location, new TodoCreateDTO { Title = "Replaced" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // PATCH

    [Fact(DisplayName = "Contract: PATCH with application/merge-patch+json changes only the members sent, and null clears one")]
    public async Task MergePatch_ChangesOnlyTheMembersSent()
    {
        await SignIn(Client);
        HttpResponseMessage created = await Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "Keep me", Notes = "Clear me" });
        TodoViewModel todo = (await created.Content.ReadResourceAsync<TodoViewModel>())!;

        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Patch, created.Headers.Location)
        {
            Content = new StringContent("""{ "notes": null }""", Encoding.UTF8, "application/merge-patch+json"),
        };
        HttpResponseMessage response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel patched = (await response.Content.ReadResourceAsync<TodoViewModel>())!;
        patched.Title.Should().Be(todo.Title, because: "a member left out of the patch keeps its value");
        patched.Notes.Should().BeNull(because: "a member sent as null is cleared");
    }

    [Fact(DisplayName = "Contract: PATCH with application/json is a 415 that says to send application/merge-patch+json")]
    public async Task Patch_WithPlainJson_IsUnsupportedMediaType()
    {
        await SignIn(Client);
        HttpResponseMessage created = await CreateTodo(Client, "Unchanged");

        HttpResponseMessage response = await Client.PatchAsJsonAsync(created.Headers.Location, new { title = "Changed" });

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        response.Headers.GetValues("Accept-Patch").Should().Equal("application/merge-patch+json");
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().Should().Be("request.unsupported_media_type");
        problem.GetProperty("detail").GetString().Should().Contain("application/merge-patch+json");
        (await (await Client.GetAsync(created.Headers.Location)).Content.ReadResourceAsync<TodoViewModel>())!.Title.Should().Be("Unchanged");
    }

    // Collections

    [Fact(DisplayName = "Contract: a list is { data, nextCursor }; nextCursor is left out on the last page")]
    public async Task List_IsDataAndNextCursor()
    {
        await SignIn(Client);
        await CreateTodo(Client, "Only one");

        HttpResponseMessage response = await Client.GetAsync(Routes.Todos.Collection);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();

        body.GetProperty("data").GetArrayLength().Should().Be(1);
        body.TryGetProperty("nextCursor", out _).Should().BeFalse();
    }

    [Fact(DisplayName = "Contract: an unknown query parameter is a 400 problem naming it, rather than being ignored")]
    public async Task UnknownQueryParameter_IsRefused()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.GetAsync($"{Routes.Todos.Collection}?pageSize=2");

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Extensions["code"]!.ToString().Should().Be("request.invalid");
        problem.Errors.Should().ContainKey("pageSize");
    }

    [Fact(DisplayName = "Contract: a cursor the server didn't hand out is a 400 problem, paging.invalid_cursor, naming cursor")]
    public async Task ForgedCursor_IsInvalidCursor()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.GetAsync($"{Routes.Todos.Collection}?cursor=AAAAAAAAAAA");

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Extensions["code"]!.ToString().Should().Be("paging.invalid_cursor");
        problem.Errors.Should().ContainKey("cursor");
    }

    [Theory(DisplayName = "Contract: limit below 1, or a sort field the list doesn't have, is a 400 naming it")]
    [InlineData("limit=0", "limit")]
    [InlineData("limit=-1", "limit")]
    [InlineData("sort=notes", "sort")]
    public async Task BadPagingParameters_AreInvalid(string query, string field)
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.GetAsync($"{Routes.Todos.Collection}?{query}");

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Errors.Should().ContainKey(field);
    }

    [Fact(DisplayName = "Contract: a limit over 100 is lowered to 100, and nextCursor leads to the rest")]
    public async Task LimitOverTheMaximum_IsLowered()
    {
        await SignIn(Client);

        for (int i = 0; i < 101; i++)
            (await CreateTodo(Client, $"Todo {i}")).StatusCode.Should().Be(HttpStatusCode.Created);

        Page<TodoViewModel> first = await (await Client.GetAsync($"{Routes.Todos.Collection}?limit=500")).Content.ReadPageAsync<TodoViewModel>();
        Page<TodoViewModel> rest = await (await Client.GetAsync($"{Routes.Todos.Collection}?limit=500&cursor={first.NextCursor}")).Content.ReadPageAsync<TodoViewModel>();

        first.Data.Should().HaveCount(100);
        rest.Data.Should().ContainSingle();
        rest.NextCursor.Should().BeNull();
    }

    [Fact(DisplayName = "Contract: sort takes a field with a leading '-' for descending")]
    public async Task Sort_OrdersTheList()
    {
        await SignIn(Client);
        await CreateTodo(Client, "b");
        await CreateTodo(Client, "a");

        Page<TodoViewModel> ascending = await (await Client.GetAsync($"{Routes.Todos.Collection}?sort=title")).Content.ReadPageAsync<TodoViewModel>();
        Page<TodoViewModel> descending = await (await Client.GetAsync($"{Routes.Todos.Collection}?sort=-title")).Content.ReadPageAsync<TodoViewModel>();

        ascending.Data.Select(todo => todo.Title).Should().Equal("a", "b");
        descending.Data.Select(todo => todo.Title).Should().Equal("b", "a");
    }

    // Delete

    [Fact(DisplayName = "Contract: delete is 204 with no body; deleting again is 404")]
    public async Task Delete_Is204ThenNotFound()
    {
        await SignIn(Client);
        HttpResponseMessage created = await CreateTodo(Client, "Delete me");

        HttpResponseMessage deleted = await Client.DeleteAsync(created.Headers.Location);
        HttpResponseMessage again = await Client.DeleteAsync(created.Headers.Location);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await deleted.Content.ReadAsStringAsync()).Should().BeEmpty();
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // Idempotency-Key

    [Fact(DisplayName = "Contract: a POST retried with the same Idempotency-Key replays the first response, and creates nothing new")]
    public async Task IdempotencyKey_ReplaysTheFirstResponse()
    {
        await SignIn(Client);
        string key = Guid.NewGuid().ToString();

        HttpResponseMessage first = await PostWithKey(key, new TodoCreateDTO { Title = "Exactly once" });
        HttpResponseMessage retry = await PostWithKey(key, new TodoCreateDTO { Title = "Exactly once" });

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        retry.StatusCode.Should().Be(HttpStatusCode.Created);
        retry.Headers.GetValues(IdempotencyFilterHeaders.Replayed).Single().Should().Be("true");
        first.Headers.Contains(IdempotencyFilterHeaders.Replayed).Should().BeFalse();
        retry.Headers.Location.Should().Be(first.Headers.Location);
        (await retry.Content.ReadAsStringAsync()).Should().Be(await first.Content.ReadAsStringAsync());

        Page<TodoViewModel> todos = await (await Client.GetAsync(Routes.Todos.Collection)).Content.ReadPageAsync<TodoViewModel>();
        todos.Data.Should().ContainSingle(todo => todo.Title == "Exactly once");
    }

    [Fact(DisplayName = "Contract: an Idempotency-Key reused for a different request is a 422 problem, idempotency.key_reused")]
    public async Task IdempotencyKey_ReusedForAnotherRequest_Is422()
    {
        await SignIn(Client);
        string key = Guid.NewGuid().ToString();

        await PostWithKey(key, new TodoCreateDTO { Title = "First" });
        HttpResponseMessage reused = await PostWithKey(key, new TodoCreateDTO { Title = "Second" });

        reused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await reused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("idempotency.key_reused");
    }

    [Fact(DisplayName = "Contract: an Idempotency-Key is scoped to the caller: another user's same key doesn't replay")]
    public async Task IdempotencyKey_IsScopedToTheCaller()
    {
        HttpClient other = _factory.CreateClient();
        await SignIn(Client);
        await SignIn(other);
        string key = Guid.NewGuid().ToString();

        await PostWithKey(key, new TodoCreateDTO { Title = "Mine" });

        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, Routes.Todos.Collection) { Content = JsonContent.Create(new TodoCreateDTO { Title = "Mine" }) };
        request.Headers.Add("Idempotency-Key", key);
        HttpResponseMessage theirs = await other.SendAsync(request);

        theirs.StatusCode.Should().Be(HttpStatusCode.Created);
        theirs.Headers.Contains(IdempotencyFilterHeaders.Replayed).Should().BeFalse();
    }

    [Fact(DisplayName = "Contract: an Idempotency-Key over 255 characters is a 400 problem, idempotency.key_invalid")]
    public async Task IdempotencyKey_TooLong_Is400()
    {
        await SignIn(Client);

        HttpResponseMessage response = await PostWithKey(new string('k', 256), new TodoCreateDTO { Title = "Never" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("idempotency.key_invalid");
    }

    private static class IdempotencyFilterHeaders
    {
        public const string Replayed = "Idempotent-Replayed";
    }

    private async Task<HttpResponseMessage> PostWithKey(string key, TodoCreateDTO body)
    {
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, Routes.Todos.Collection) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);

        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> Put(string location, string ifMatch, TodoCreateDTO body)
    {
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Put, location) { Content = JsonContent.Create(body) };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue(ifMatch));

        return await Client.SendAsync(request);
    }

    // Each test signs up a fresh user, who gets their own organization: tests share one in-memory database.
    private static async Task SignIn(HttpClient client)
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        client.SetBearerToken(await client.CreateSoloUser(credentials.Email, credentials.Password));
    }

    private static async Task<HttpResponseMessage> CreateTodo(HttpClient client, string title)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = title });
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        return response;
    }
}
