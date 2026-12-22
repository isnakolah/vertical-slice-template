// Written from apps/api/http/flows/give-a-todo-a-due-date.http. Edit it and it stops following the flow. (036a970b)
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

public class GiveTodoDueDateJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Give a todo a due date: Write the todo → Make it due in the past → Find it among the overdue ones → Move it from the old version → Send no date → Read it back with its date → Clear the date → See that it's no longer overdue")]
    public async Task GiveTodoDueDate_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: Write the todo
        HttpResponseMessage writeTheTodoResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Todos.Collection,
            value: new TodoCreateDTO { Title = "Pay the rent" }
        );
        writeTheTodoResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement writeTheTodoBody = await writeTheTodoResponse.Content.ReadFromJsonAsync<JsonElement>();
        writeTheTodoBody.GetProperty("title").GetString().Should().Be("Pay the rent");
        (!writeTheTodoBody.TryGetProperty("dueDate", out JsonElement missingDueDate) || missingDueDate.ValueKind == JsonValueKind.Null).Should().BeTrue();
        string firstEtag = writeTheTodoResponse.Headers.GetValues("ETag").First();
        string todoId = writeTheTodoBody.GetProperty("id").ToString();

        // Step 2: Make it due in the past
        using HttpRequestMessage makeItDueInThePastRequest = new(HttpMethod.Put, Routes.Todos.DueDate.Replace("{id}", todoId));
        makeItDueInThePastRequest.Content = new StringContent("""
        {
          "dueDate": "2020-01-01"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage makeItDueInThePastResponse = await Client.SendAsync(makeItDueInThePastRequest);
        makeItDueInThePastResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement makeItDueInThePastBody = await makeItDueInThePastResponse.Content.ReadFromJsonAsync<JsonElement>();
        makeItDueInThePastBody.GetProperty("dueDate").GetString().Should().Be("2020-01-01");

        // Step 3: Find it among the overdue ones
        HttpResponseMessage findItAmongTheOverdueOnesResponse = await Client.GetAsync(Routes.Todos.Collection + "?overdue=true");
        findItAmongTheOverdueOnesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement findItAmongTheOverdueOnesBody = await findItAmongTheOverdueOnesResponse.Content.ReadFromJsonAsync<JsonElement>();
        (findItAmongTheOverdueOnesBody.GetProperty("data").EnumerateArray().Any(x => x.GetProperty("id").ToString() == todoId)).Should().BeTrue();

        // Step 4: Move it from the old version
        using HttpRequestMessage moveItFromTheOldVersionRequest = new(HttpMethod.Put, Routes.Todos.DueDate.Replace("{id}", todoId));
        moveItFromTheOldVersionRequest.Headers.TryAddWithoutValidation("If-Match", $"{firstEtag}");
        moveItFromTheOldVersionRequest.Content = new StringContent("""
        {
          "dueDate": "2099-12-31"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage moveItFromTheOldVersionResponse = await Client.SendAsync(moveItFromTheOldVersionRequest);
        moveItFromTheOldVersionResponse.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        JsonElement moveItFromTheOldVersionBody = await moveItFromTheOldVersionResponse.Content.ReadFromJsonAsync<JsonElement>();
        moveItFromTheOldVersionBody.GetProperty("code").GetString().Should().Be("request.precondition_failed");

        // Step 5: Send no date
        using HttpRequestMessage sendNoDateRequest = new(HttpMethod.Put, Routes.Todos.DueDate.Replace("{id}", todoId));
        sendNoDateRequest.Content = new StringContent("""
        {}
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage sendNoDateResponse = await Client.SendAsync(sendNoDateRequest);
        sendNoDateResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement sendNoDateBody = await sendNoDateResponse.Content.ReadFromJsonAsync<JsonElement>();
        sendNoDateBody.GetProperty("code").GetString().Should().Be("request.malformed");

        // Step 6: Read it back with its date
        HttpResponseMessage readItBackWithItsDateResponse = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", todoId));
        readItBackWithItsDateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement readItBackWithItsDateBody = await readItBackWithItsDateResponse.Content.ReadFromJsonAsync<JsonElement>();
        readItBackWithItsDateBody.GetProperty("dueDate").GetString().Should().Be("2020-01-01");

        // Step 7: Clear the date
        HttpResponseMessage clearTheDateResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Todos.DueDate.Replace("{id}", todoId),
            value: new TodoDueDateDTO { DueDate = null }
        );
        clearTheDateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? clearTheDateBody = await clearTheDateResponse.Content.ReadResourceAsync<TodoViewModel>();
        clearTheDateBody!.Id.Should().Be(todoId);
        clearTheDateBody.DueDate.Should().BeNull();

        // Step 8: See that it's no longer overdue
        HttpResponseMessage seeThatItSNoLongerOverdueResponse = await Client.GetAsync(Routes.Todos.Collection + "?overdue=true");
        seeThatItSNoLongerOverdueResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeThatItSNoLongerOverdueBody = await seeThatItSNoLongerOverdueResponse.Content.ReadFromJsonAsync<JsonElement>();
        (!seeThatItSNoLongerOverdueBody.GetProperty("data").EnumerateArray().Any(x => x.GetProperty("id").ToString() == todoId)).Should().BeTrue();
    }
}
