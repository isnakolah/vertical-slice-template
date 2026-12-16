// Written from apps/api/http/flows/keep-work-private-from-other-organizations.http. Edit it and it stops following the flow. (d0e81e65)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class KeepWorkPrivateFromOtherOrganizationsJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Keep work private from other organizations: Write a todo → Create an organization → Open the todo as a visitor → Complete it as a visitor → Delete it as a visitor → Open the organization as a visitor → List its members as a visitor → See that your todo is untouched")]
    public async Task KeepWorkPrivateFromOtherOrganizations_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        // Create user and login
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        string loginToken = await Client.LoginAsync(userCredentials.Email, userCredentials.Password);
        // The visitor: another user, in an organization of their own.
        LoginWithEmailPasswordRequestDTO visitorCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string visitorToken = await Client.CreateSoloUser(visitorCredentials.Email, visitorCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", loginToken);

        // Step 1: Write a todo
        HttpResponseMessage writeATodoResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Todos.Collection,
            value: new TodoCreateDTO { Notes = "Nobody else may know.", Title = "Plan the secret party" }
        );
        writeATodoResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        TodoViewModel? writeATodoBody = await writeATodoResponse.Content.ReadResourceAsync<TodoViewModel>();
        writeATodoBody!.Title.Should().Be("Plan the secret party");
        writeATodoBody.Notes.Should().Be("Nobody else may know.");
        string todoId = writeATodoBody.Id;

        // Step 2: Create an organization
        using HttpRequestMessage createAnOrganizationRequest = new(HttpMethod.Post, Routes.Organizations.Collection);
        createAnOrganizationRequest.Content = new StringContent($$$$"""
        {
          "addresses": [
            {
              "city": "Springfield",
              "country": "US",
              "postalCode": "62701",
              "primary": true,
              "state": "IL",
              "street": "1 Main Street",
              "type": "Office"
            }
          ],
          "name": "Secret Ltd",
          "slug": "secret-{{{{Guid.NewGuid()}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createAnOrganizationResponse = await Client.SendAsync(createAnOrganizationRequest);
        createAnOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationViewModel? createAnOrganizationBody = await createAnOrganizationResponse.Content.ReadResourceAsync<OrganizationViewModel>();
        createAnOrganizationBody!.Name.Should().Be("Secret Ltd");
        createAnOrganizationBody.Slug.Should().Contain("secret-");
        string organizationId = createAnOrganizationBody.Id;

        // Step 3: Open the todo as a visitor
        Client.SetBearerToken(visitorToken);
        HttpResponseMessage openTheTodoAsAVisitorResponse = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", todoId));
        openTheTodoAsAVisitorResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement openTheTodoAsAVisitorBody = await openTheTodoAsAVisitorResponse.Content.ReadFromJsonAsync<JsonElement>();
        openTheTodoAsAVisitorBody.GetProperty("code").GetString().Should().Be("todo.not_found");

        // Step 4: Complete it as a visitor
        HttpResponseMessage completeItAsAVisitorResponse = await Client.PostAsync(Routes.Todos.Complete.Replace("{id}", todoId), null);
        completeItAsAVisitorResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement completeItAsAVisitorBody = await completeItAsAVisitorResponse.Content.ReadFromJsonAsync<JsonElement>();
        completeItAsAVisitorBody.GetProperty("code").GetString().Should().Be("todo.not_found");

        // Step 5: Delete it as a visitor
        HttpResponseMessage deleteItAsAVisitorResponse = await Client.DeleteAsync(Routes.Todos.Item.Replace("{id}", todoId));
        deleteItAsAVisitorResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement deleteItAsAVisitorBody = await deleteItAsAVisitorResponse.Content.ReadFromJsonAsync<JsonElement>();
        deleteItAsAVisitorBody.GetProperty("code").GetString().Should().Be("todo.not_found");

        // Step 6: Open the organization as a visitor
        HttpResponseMessage openTheOrganizationAsAVisitorResponse = await Client.GetAsync(Routes.Organizations.Item.Replace("{id}", organizationId));
        openTheOrganizationAsAVisitorResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement openTheOrganizationAsAVisitorBody = await openTheOrganizationAsAVisitorResponse.Content.ReadFromJsonAsync<JsonElement>();
        openTheOrganizationAsAVisitorBody.GetProperty("code").GetString().Should().Be("organization.not_found");

        // Step 7: List its members as a visitor
        HttpResponseMessage listItsMembersAsAVisitorResponse = await Client.GetAsync(Routes.Organizations.Members.Replace("{organizationId}", organizationId));
        listItsMembersAsAVisitorResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement listItsMembersAsAVisitorBody = await listItsMembersAsAVisitorResponse.Content.ReadFromJsonAsync<JsonElement>();
        listItsMembersAsAVisitorBody.GetProperty("code").GetString().Should().Be("organization.not_found");

        // Step 8: See that your todo is untouched
        Client.SetBearerToken(loginToken);
        HttpResponseMessage seeThatYourTodoIsUntouchedResponse = await Client.GetAsync(Routes.Todos.Item.Replace("{id}", todoId));
        seeThatYourTodoIsUntouchedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? seeThatYourTodoIsUntouchedBody = await seeThatYourTodoIsUntouchedResponse.Content.ReadResourceAsync<TodoViewModel>();
        seeThatYourTodoIsUntouchedBody!.Id.Should().Be(todoId);
        seeThatYourTodoIsUntouchedBody.Title.Should().Be("Plan the secret party");
        seeThatYourTodoIsUntouchedBody.Completed.Should().BeFalse();
    }
}
