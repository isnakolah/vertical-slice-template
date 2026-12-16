// Written from apps/api/http/flows/finish-a-todo-and-reopen-it.http. Edit it and it stops following the flow. (53ccd0c7)
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.ViewModels;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class FinishTodoAndReopenItJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Finish a todo and reopen it: Write the todo → Find it among the open ones → Complete it → Complete it once more → Read it back as completed → Reopen it → Read it back as open")]
    public async Task FinishTodoAndReopenIt_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: Write the todo
        HttpResponseMessage writeTheTodoResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Todos.Collection,
            value: new TodoCreateDTO
            {
                Notes = "The fern needs the most.",
                Title = $"Water the plants {Guid.NewGuid()}",
            }
        );
        writeTheTodoResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        TodoViewModel? writeTheTodoBody = await writeTheTodoResponse.Content.ReadResourceAsync<TodoViewModel>();
        writeTheTodoBody!.Title.Should().Contain("Water the plants");
        writeTheTodoBody.Notes.Should().Be("The fern needs the most.");
        writeTheTodoBody.Completed.Should().BeFalse();
        writeTheTodoBody.CompletedAt.Should().BeNull();
        string todoId = writeTheTodoBody.Id;
        string todoTitle = writeTheTodoBody.Title;

        // Step 2: Find it among the open ones
        HttpResponseMessage findItAmongTheOpenOnesResponse = await Client.GetAsync(Routes.Todos.Collection + "?completed=false&sort=-createdAt");
        findItAmongTheOpenOnesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement findItAmongTheOpenOnesBody = await findItAmongTheOpenOnesResponse.Content.ReadFromJsonAsync<JsonElement>();
        (findItAmongTheOpenOnesBody.GetProperty("data").EnumerateArray().Any(x => x.GetProperty("id").ToString() == todoId)).Should().BeTrue();

        // Step 3: Complete it
        HttpResponseMessage completeItResponse = await Client.PostAsync(Routes.Todos.Complete.Replace("{id}", todoId), null);
        completeItResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement completeItBody = await completeItResponse.Content.ReadFromJsonAsync<JsonElement>();
        completeItBody.GetProperty("id").ToString().Should().Be(todoId);
        completeItBody.GetProperty("completed").GetBoolean().Should().Be(true);
        (completeItBody.GetProperty("completedAt").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();
        string completedAt = completeItBody.GetProperty("completedAt").ToString();

        // Step 4: Complete it once more
        HttpResponseMessage completeItOnceMoreResponse = await Client.PostAsync(Routes.Todos.Complete.Replace("{id}", todoId), null);
        completeItOnceMoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement completeItOnceMoreBody = await completeItOnceMoreResponse.Content.ReadFromJsonAsync<JsonElement>();
        completeItOnceMoreBody.GetProperty("id").ToString().Should().Be(todoId);
        completeItOnceMoreBody.GetProperty("completed").GetBoolean().Should().Be(true);
        completeItOnceMoreBody.GetProperty("completedAt").ToString().Should().Be(completedAt);

        // Step 5: Read it back as completed
        HttpResponseMessage readItBackAsCompletedResponse = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", todoId));
        readItBackAsCompletedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement readItBackAsCompletedBody = await readItBackAsCompletedResponse.Content.ReadFromJsonAsync<JsonElement>();
        readItBackAsCompletedBody.GetProperty("id").ToString().Should().Be(todoId);
        readItBackAsCompletedBody.GetProperty("title").ToString().Should().Be(todoTitle);
        readItBackAsCompletedBody.GetProperty("completed").GetBoolean().Should().Be(true);
        readItBackAsCompletedBody.GetProperty("completedAt").ToString().Should().Be(completedAt);

        // Step 6: Reopen it
        HttpResponseMessage reopenItResponse = await Client.PostAsync(Routes.Todos.Reopen.Replace("{id}", todoId), null);
        reopenItResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? reopenItBody = await reopenItResponse.Content.ReadResourceAsync<TodoViewModel>();
        reopenItBody!.Id.Should().Be(todoId);
        reopenItBody.Completed.Should().BeFalse();
        reopenItBody.CompletedAt.Should().BeNull();

        // Step 7: Read it back as open
        HttpResponseMessage readItBackAsOpenResponse = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", todoId));
        readItBackAsOpenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? readItBackAsOpenBody = await readItBackAsOpenResponse.Content.ReadResourceAsync<TodoViewModel>();
        readItBackAsOpenBody!.Id.Should().Be(todoId);
        readItBackAsOpenBody.Notes.Should().Be("The fern needs the most.");
        readItBackAsOpenBody.Completed.Should().BeFalse();
        readItBackAsOpenBody.CompletedAt.Should().BeNull();
    }
}
