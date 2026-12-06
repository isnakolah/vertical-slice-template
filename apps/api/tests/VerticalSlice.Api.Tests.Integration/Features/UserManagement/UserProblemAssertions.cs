using System.Net;
using System.Text.Json;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement;

/// <summary>The problem+json failures UserManagement endpoints answer with, checked the same way in every test.</summary>
internal static class UserProblemAssertions
{
    extension(HttpResponseMessage response)
    {
        /// <summary>A 404 with <c>user.not_found</c>, in the shape every error is sent in.</summary>
        public async Task ShouldBeUserNotFound()
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

            JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            problem.GetProperty("status").GetInt32().Should().Be(404);
            problem.GetProperty("code").GetString().Should().Be("user.not_found");
            problem.GetProperty("detail").GetString().Should().StartWith("No user with id '");
            problem.GetProperty("title").GetString().Should().Be("User not found");
            problem.TryGetProperty("success", out _).Should().BeFalse(because: "problem details carry no envelope fields");
            problem.TryGetProperty("timestamp", out _).Should().BeFalse(because: "problem details carry no envelope fields");
            problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
        }
    }
}
