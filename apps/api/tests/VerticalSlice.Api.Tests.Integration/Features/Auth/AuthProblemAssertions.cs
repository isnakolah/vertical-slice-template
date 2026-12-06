using System.Net;
using System.Text.Json;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary>Reads an Auth endpoint's failure: an <c>application/problem+json</c> body in the app's error shape.</summary>
internal static class AuthProblemAssertions
{
    extension(HttpResponseMessage response)
    {
        /// <summary>
        /// Checks the status, the media type, and the fields every error sends (<c>code</c>, <c>success</c>,
        /// <c>message</c>, <c>timestamp</c>, <c>traceId</c>), and returns the body for more checks.
        /// </summary>
        public async Task<JsonElement> ShouldBeAuthProblemAsync(HttpStatusCode status, string code)
        {
            string body = await response.Content.ReadAsStringAsync();

            response.StatusCode.Should().Be(status, because: body);
            response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

            JsonElement problem = JsonDocument.Parse(body).RootElement;
            problem.GetProperty("status").GetInt32().Should().Be((int)status);
            problem.GetProperty("code").GetString().Should().Be(code);
            problem.TryGetProperty("success", out _).Should().BeFalse(because: "problem details carry no envelope fields");
            problem.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace();
            problem.TryGetProperty("timestamp", out _).Should().BeFalse(because: "problem details carry no envelope fields");
            problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();

            return problem;
        }
    }
}
