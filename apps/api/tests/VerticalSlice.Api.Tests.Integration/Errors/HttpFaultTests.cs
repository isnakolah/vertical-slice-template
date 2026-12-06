using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Tests.Integration.Errors;

/// <summary>
/// What ASP.NET throws outside any handler becomes an error value too, in the same problem shape and without
/// anything from the request or the server echoed back (HttpExceptionAdapter).
/// </summary>
public class HttpFaultTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "An ID that isn't in the ID format is a 400 request.malformed naming the parameter, with nothing echoed")]
    public async Task MalformedId_IsRequestMalformed()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(credentials.Email, credentials.Password);
        Client.SetBearerToken(token);

        HttpResponseMessage response = await Client.GetAsync("/api/v1/todos/999999");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

        string text = await response.Content.ReadAsStringAsync();
        JsonElement body = JsonDocument.Parse(text).RootElement;
        body.GetProperty("code").GetString().Should().Be("request.malformed");
        body.TryGetProperty("success", out _).Should().BeFalse(because: "problem details carry no envelope fields");
        body.GetProperty("errors").TryGetProperty("id", out _).Should().BeTrue();

        // The developer exception page used to send the stack trace, the headers (bearer token included) and the value.
        text.Should().NotContain("999999").And.NotContain(token).And.NotContain("   at ").And.NotContain("exception");
    }
}

public class OutcomeFailureTests
{
    [Fact(DisplayName = "OutcomeFailure: builds the failed outcome when the outcome lists the error")]
    public void ListedError_BuildsTheOutcome()
    {
        TodoErrors.NotFound notFound = new TodoErrors.NotFound(default(TodoId));

        bool built = OutcomeFailure.TryCreate(notFound, out Outcome<string, TodoErrors.NotFound, RequestErrors.Invalid> outcome);

        built.Should().BeTrue();
        (string _, Errors<TodoErrors.NotFound, RequestErrors.Invalid>? error) = outcome;
        error!.Value.Value.Should().BeSameAs(notFound);
    }

    // A type that isn't an outcome no longer gets this far: TryCreate's constraint rejects it at compile time.
    [Fact(DisplayName = "OutcomeFailure: refuses an error the outcome doesn't list")]
    public void UnlistedError_IsRefused()
    {
        RequestErrors.Invalid invalid = new RequestErrors.Invalid(new Rules().Errors);

        OutcomeFailure.TryCreate(invalid, out Outcome<string, TodoErrors.NotFound> _).Should().BeFalse();
    }
}
