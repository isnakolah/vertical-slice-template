// Written from apps/api/http/flows/edit-and-delete-a-todo.http. Edit it and it stops following the flow. (7ddc34bd)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.ViewModels;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class EditAndDeleteTodoJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Edit and delete a todo: Write the todo → Open it → Rewrite it → Change it from the old version → Change only its notes → Read it back → Delete it → Look for it after that")]
    public async Task EditAndDeleteTodo_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: Write the todo
        HttpResponseMessage writeTheTodoResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Todos.Collection,
            value: new TodoCreateDTO { Notes = "Ask Sam for the date.", Title = "Draft the invitation" }
        );
        writeTheTodoResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        TodoViewModel? writeTheTodoBody = await writeTheTodoResponse.Content.ReadResourceAsync<TodoViewModel>();
        writeTheTodoBody!.Title.Should().Be("Draft the invitation");
        writeTheTodoBody.Notes.Should().Be("Ask Sam for the date.");
        string todoId = writeTheTodoBody.Id;

        // Step 2: Open it
        HttpResponseMessage openItResponse = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", todoId));
        openItResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement openItBody = await openItResponse.Content.ReadFromJsonAsync<JsonElement>();
        openItBody.GetProperty("id").ToString().Should().Be(todoId);
        openItBody.GetProperty("title").GetString().Should().Be("Draft the invitation");
        ((openItResponse.Headers.TryGetValues("ETag", out var _) || openItResponse.Content.Headers.TryGetValues("ETag", out var _))).Should().BeTrue();
        string firstVersion = openItResponse.Headers.GetValues("ETag").First();

        // Step 3: Rewrite it
        using HttpRequestMessage rewriteItRequest = new(HttpMethod.Put, Routes.Todos.Item.Replace("{id}", todoId));
        rewriteItRequest.Headers.TryAddWithoutValidation("If-Match", $"{firstVersion}");
        rewriteItRequest.Content = JsonContent.Create(new TodoCreateDTO { Notes = "The date is set.", Title = "Send the invitation" });
        HttpResponseMessage rewriteItResponse = await Client.SendAsync(rewriteItRequest);
        rewriteItResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? rewriteItBody = await rewriteItResponse.Content.ReadResourceAsync<TodoViewModel>();
        rewriteItBody!.Id.Should().Be(todoId);
        rewriteItBody.Title.Should().Be("Send the invitation");
        rewriteItBody.Notes.Should().Be("The date is set.");

        // Step 4: Change it from the old version
        using HttpRequestMessage changeItFromTheOldVersionRequest = new(HttpMethod.Patch, Routes.Todos.Item.Replace("{id}", todoId));
        changeItFromTheOldVersionRequest.Headers.TryAddWithoutValidation("If-Match", $"{firstVersion}");
        changeItFromTheOldVersionRequest.Content = new StringContent("""
        {
          "notes": "Too late."
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage changeItFromTheOldVersionResponse = await Client.SendAsync(changeItFromTheOldVersionRequest);
        changeItFromTheOldVersionResponse.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        JsonElement changeItFromTheOldVersionBody = await changeItFromTheOldVersionResponse.Content.ReadFromJsonAsync<JsonElement>();
        changeItFromTheOldVersionBody.GetProperty("code").GetString().Should().Be("request.precondition_failed");

        // Step 5: Change only its notes
        using HttpRequestMessage changeOnlyItsNotesRequest = new(HttpMethod.Patch, Routes.Todos.Item.Replace("{id}", todoId));
        changeOnlyItsNotesRequest.Content = new StringContent("""
        {
          "notes": "Sent on Monday."
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage changeOnlyItsNotesResponse = await Client.SendAsync(changeOnlyItsNotesRequest);
        changeOnlyItsNotesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? changeOnlyItsNotesBody = await changeOnlyItsNotesResponse.Content.ReadResourceAsync<TodoViewModel>();
        changeOnlyItsNotesBody!.Id.Should().Be(todoId);
        changeOnlyItsNotesBody.Title.Should().Be("Send the invitation");
        changeOnlyItsNotesBody.Notes.Should().Be("Sent on Monday.");

        // Step 6: Read it back
        HttpResponseMessage readItBackResponse = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", todoId));
        readItBackResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? readItBackBody = await readItBackResponse.Content.ReadResourceAsync<TodoViewModel>();
        readItBackBody!.Id.Should().Be(todoId);
        readItBackBody.Title.Should().Be("Send the invitation");
        readItBackBody.Notes.Should().Be("Sent on Monday.");

        // Step 7: Delete it
        HttpResponseMessage deleteItResponse = await Client.DeleteAsync(Routes.Todos.Item.Replace("{id}", todoId));
        deleteItResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Step 8: Look for it after that
        HttpResponseMessage lookForItAfterThatResponse = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", todoId));
        lookForItAfterThatResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement lookForItAfterThatBody = await lookForItAfterThatResponse.Content.ReadFromJsonAsync<JsonElement>();
        lookForItAfterThatBody.GetProperty("code").GetString().Should().Be("todo.not_found");
    }
}
