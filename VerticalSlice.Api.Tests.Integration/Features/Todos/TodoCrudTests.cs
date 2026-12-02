using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;

using VerticalSlice.Api.Features.Todos.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.Todos;

/// <summary>
/// Placeholder slice tests: they show the shape of an end-to-end feature test.
/// Replace them along with the Todos slice when you add your first real feature.
/// </summary>
public class TodoCrudTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "Todos: Create returns 201 with the created todo")]
    public async Task Create_ValidRequest_ReturnsCreated()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "  Write the first slice  ", Notes = "Notes" });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        TodoViewModel? todo = await response.Content.ReadResourceAsync<TodoViewModel>();
        todo!.Id.Should().NotBeNullOrWhiteSpace();
        todo.Title.Should().Be("Write the first slice");
        todo.IsCompleted.Should().BeFalse();
    }

    [Theory(DisplayName = "Todos: Create with an invalid title returns 400")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_InvalidTitle_ReturnsBadRequest(string title)
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = title });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact(DisplayName = "Todos: Create with a title over 200 characters returns 400")]
    public async Task Create_TitleTooLong_ReturnsBadRequest()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = new string('a', 201) });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact(DisplayName = "Todos: Unauthenticated requests return 401")]
    public async Task Unauthenticated_ReturnsUnauthorized()
    {
        HttpResponseMessage response = await Client.GetAsync(Routes.Todos.Collection);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "Todos: Get by ID returns the todo")]
    public async Task GetById_ExistingTodo_ReturnsIt()
    {
        await SignIn(Client);
        TodoViewModel created = await CreateTodo(Client, "Read me");

        HttpResponseMessage response = await Client.GetAsync(ById(Routes.Todos.Item, created.Id));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadResourceAsync<TodoViewModel>())!.Title.Should().Be("Read me");
    }

    [Fact(DisplayName = "Todos: Get by unknown ID returns 404")]
    public async Task GetById_UnknownId_ReturnsNotFound()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.GetAsync(ById(Routes.Todos.Item, FakeData.UnknownId));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "Todos: List pages through the user's todos, newest first")]
    public async Task List_PagesThroughTodos()
    {
        await SignIn(Client);
        for (int i = 0; i < 3; i++)
            await CreateTodo(Client, $"Todo {i}");

        Page<TodoViewModel> first = await ReadPage(Client, $"{Routes.Todos.Collection}?limit=2");
        first.Data.Select(t => t.Title).Should().Equal("Todo 2", "Todo 1");
        first.NextCursor.Should().NotBeNullOrEmpty(because: "a third todo follows");

        Page<TodoViewModel> second = await ReadPage(Client, $"{Routes.Todos.Collection}?limit=2&cursor={Uri.EscapeDataString(first.NextCursor!)}");
        second.Data.Select(t => t.Title).Should().Equal("Todo 0");
        second.NextCursor.Should().BeNull(because: "it's the last page");
    }

    [Fact(DisplayName = "Todos: List filters by completion")]
    public async Task List_FiltersByCompletion()
    {
        await SignIn(Client);
        TodoViewModel done = await CreateTodo(Client, "Done");
        await CreateTodo(Client, "Open");
        (await Client.PostAsync(ById(Routes.Todos.Complete, done.Id), null)).StatusCode.Should().Be(HttpStatusCode.OK);

        TodoViewModel[] completed = await ReadList(Client, $"{Routes.Todos.Collection}?isCompleted=true");

        completed.Select(t => t.Title).Should().Equal("Done");
    }

    [Fact(DisplayName = "Todos: Update replaces the title and notes")]
    public async Task Update_ReplacesFields()
    {
        await SignIn(Client);
        TodoViewModel created = await CreateTodo(Client, "Before");

        HttpResponseMessage response = await Client.PutAsJsonAsync(ById(Routes.Todos.Item, created.Id), new TodoCreateDTO { Title = "After", Notes = "More" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? updated = await response.Content.ReadResourceAsync<TodoViewModel>();
        updated!.Title.Should().Be("After");
        updated.Notes.Should().Be("More");
    }

    [Fact(DisplayName = "Todos: Completing an open todo marks it completed")]
    public async Task Complete_OpenTodo_MarksCompleted()
    {
        await SignIn(Client);
        TodoViewModel created = await CreateTodo(Client, "Finish me");

        HttpResponseMessage response = await Client.PostAsync(ById(Routes.Todos.Complete, created.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? completed = await response.Content.ReadResourceAsync<TodoViewModel>();
        completed!.IsCompleted.Should().BeTrue();
        completed.CompletedAt.Should().NotBeNull();
    }

    [Fact(DisplayName = "Todos: Delete hides the todo")]
    public async Task Delete_HidesTodo()
    {
        await SignIn(Client);
        TodoViewModel created = await CreateTodo(Client, "Delete me");

        (await Client.DeleteAsync(ById(Routes.Todos.Item, created.Id))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await Client.GetAsync(ById(Routes.Todos.Item, created.Id))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "Todos: Another organization's todo is not found")]
    public async Task OtherOrganization_CannotSeeOrChangeTodo()
    {
        await SignIn(Client);
        TodoViewModel mine = await CreateTodo(Client, "Private");

        HttpClient outsider = _factory.CreateClient();
        await SignIn(outsider);

        (await outsider.GetAsync(ById(Routes.Todos.Item, mine.Id))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await outsider.PutAsJsonAsync(ById(Routes.Todos.Item, mine.Id), new TodoCreateDTO { Title = "Hijacked" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await outsider.PostAsync(ById(Routes.Todos.Complete, mine.Id), null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await outsider.DeleteAsync(ById(Routes.Todos.Item, mine.Id))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadList(outsider, Routes.Todos.Collection)).Should().NotContain(t => t.Id == mine.Id);
    }

    // Each test signs up a fresh user, who gets their own organization: tests share one in-memory database.
    private static async Task SignIn(HttpClient client)
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        client.SetBearerToken(await client.CreateSoloUser(credentials.Email, credentials.Password));
    }

    private static async Task<TodoViewModel> CreateTodo(HttpClient client, string title)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = title });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadResourceAsync<TodoViewModel>())!;
    }

    private static async Task<TodoViewModel[]> ReadList(HttpClient client, string uri) =>
        (await ReadPage(client, uri)).Data.ToArray();

    private static async Task<Page<TodoViewModel>> ReadPage(HttpClient client, string uri)
    {
        HttpResponseMessage response = await client.GetAsync(uri);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadPageAsync<TodoViewModel>();
    }

    private static string ById(string route, string id) => route.Replace("{id}", id);
}
