using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Features.Todos;

/// <summary>POST /api/v1/todos/{id}/snooze. The rule's own cases are in <see cref="TodoTests"/>.</summary>
public class TodoSnoozeCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "TodoSnoozeCommand: an open todo is due tomorrow, and it's saved")]
    public async Task OpenTodo_IsDueTomorrow()
    {
        // Stopped at the time it's made, so a run over midnight still has one "today", and tokens stay valid.
        DateTime now = DateTime.UtcNow;
        await using WebApplicationFactory<Program> host = _factory.WithOwnDatabase(
            $"snooze-{Guid.NewGuid():N}",
            configure: builder => builder.ConfigureTestServices(services => services.AddSingleton<IDateTimeService>(new FixedClock(now))));
        HttpClient client = host.CreateClient();
        await SignIn(client);
        TodoViewModel todo = await CreateTodo(client);

        HttpResponseMessage response = await client.PostAsync(Snooze(todo.Id), null);

        DateOnly tomorrow = DateOnly.FromDateTime(now).AddDays(1);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadResourceAsync<TodoViewModel>())!.DueDate.Should().Be(tomorrow);
        (await DueDateOf(client, todo.Id)).Should().Be(tomorrow);
    }

    [Fact(DisplayName = "TodoSnoozeCommand: an unknown todo is a 404")]
    public async Task UnknownTodo_IsNotFound()
    {
        await SignIn(Client);

        await ShouldFail(await Client.PostAsync(Snooze(FakeData.UnknownId), null), HttpStatusCode.NotFound, "todo.not_found");
    }

    [Fact(DisplayName = "TodoSnoozeCommand: another organization's todo is a 404 and doesn't change")]
    public async Task OtherOrganizationsTodo_IsNotFound()
    {
        await SignIn(Client);
        TodoViewModel mine = await CreateTodo(Client);
        HttpClient outsider = _factory.CreateClient();
        await SignIn(outsider);

        await ShouldFail(await outsider.PostAsync(Snooze(mine.Id), null), HttpStatusCode.NotFound, "todo.not_found");

        (await DueDateOf(Client, mine.Id)).Should().BeNull();
    }

    [Fact(DisplayName = "TodoSnoozeCommand: an unauthenticated request is a 401")]
    public async Task Unauthenticated_Returns401() =>
        await ShouldFail(
            await _factory.CreateClient().PostAsync(Snooze(FakeData.UnknownId), null), HttpStatusCode.Unauthorized, "request.unauthenticated");

    // Each test signs up a fresh user, who gets their own organization: tests share one in-memory database.
    private static async Task SignIn(HttpClient client)
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        client.SetBearerToken(await client.CreateSoloUser(credentials.Email, credentials.Password));
    }

    private static async Task<TodoViewModel> CreateTodo(HttpClient client)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "Wash the dishes" });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadResourceAsync<TodoViewModel>())!;
    }

    private static async Task<DateOnly?> DueDateOf(HttpClient client, string id)
    {
        HttpResponseMessage response = await client.GetAsync(Routes.Todos.Item.Replace("{id}", id));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadResourceAsync<TodoViewModel>())!.DueDate;
    }

    private static async Task ShouldFail(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be(code);
    }

    private static string Snooze(string id) => Routes.Todos.Snooze.Replace("{id}", id);

    private sealed class FixedClock(DateTime now) : IDateTimeService
    {
        public DateTime UtcNow { get; } = now;
    }
}
