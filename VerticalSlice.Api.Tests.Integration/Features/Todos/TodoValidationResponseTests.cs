using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.Todos;

/// <summary>What a client receives when a request breaks its rules: ProblemDetails, keyed by JSON path.</summary>
public class TodoValidationResponseTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Validation: a 400 is ProblemDetails with errors keyed as the client sent them")]
    public async Task InvalidBody_ReturnsValidationProblem()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(credentials.Email, credentials.Password));

        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement root = body.RootElement;

        root.GetProperty("status").GetInt32().Should().Be(400);
        root.TryGetProperty("success", out _).Should().BeFalse(because: "problem details carry no envelope fields");
        root.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace();
        root.GetProperty("errors").GetProperty("title")[0].GetString().Should().Be("Title must not be empty.");
    }
}
