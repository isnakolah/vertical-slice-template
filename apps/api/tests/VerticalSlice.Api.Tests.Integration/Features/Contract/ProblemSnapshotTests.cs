using System.Text;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.Contract;

/// <summary>
/// The exact problem a client receives for each kind of failure: status, media type, the headers a client acts on,
/// and the whole body. One snapshot per kind (Snapshots/ProblemSnapshotTests.*.verified.txt), so a change to any
/// field of the wire format is a diff to review. <see cref="HttpContractTests"/> states the rules behind each one.
/// The traceId differs on every request and is scrubbed (see <see cref="SnapshotSettings"/>).
/// </summary>
public class ProblemSnapshotTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Theory(DisplayName = "Contract: each kind of problem has the wire format in its snapshot")]
    [InlineData("unauthenticated")]
    [InlineData("route_not_found")]
    [InlineData("method_not_allowed")]
    [InlineData("unsupported_media_type")]
    [InlineData("not_acceptable")]
    [InlineData("invalid")]
    [InlineData("not_found")]
    public async Task Problem_MatchesItsSnapshot(string kind)
    {
        if (kind is not ("unauthenticated" or "route_not_found" or "method_not_allowed"))
            await SignIn(Client);

        // Random, and encoded with the run's ID salt, so the snapshot shows a placeholder where a problem repeats it.
        string unknownId = FakeData.UnknownId;

        using HttpRequestMessage request = kind switch
        {
            "unauthenticated" => new HttpRequestMessage(HttpMethod.Get, Routes.Todos.Collection),
            "route_not_found" => new HttpRequestMessage(HttpMethod.Get, "/api/v1/nothing-here"),
            "method_not_allowed" => new HttpRequestMessage(HttpMethod.Put, Routes.Todos.Collection) { Content = JsonContent.Create(new { }) },
            "unsupported_media_type" => new HttpRequestMessage(HttpMethod.Post, Routes.Todos.Collection) { Content = new StringContent("title=x", Encoding.UTF8, "application/x-www-form-urlencoded") },
            "not_acceptable" => WithAccept(new HttpRequestMessage(HttpMethod.Post, Routes.Todos.Collection) { Content = JsonContent.Create(new TodoCreateDTO { Title = "Never created" }) }, "application/xml"),
            "invalid" => new HttpRequestMessage(HttpMethod.Post, Routes.Todos.Collection) { Content = JsonContent.Create(new TodoCreateDTO { Title = "" }) },
            "not_found" => new HttpRequestMessage(HttpMethod.Get, Routes.Todos.Item.Replace("{id}", unknownId)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No request for this kind of problem"),
        };

        HttpResponseMessage response = await Client.SendAsync(request);

        await Verify(new
            {
                Status = (int)response.StatusCode,
                ContentType = response.Content.Headers.ContentType?.MediaType,
                Allow = response.Content.Headers.Allow.Count > 0 ? string.Join(", ", response.Content.Headers.Allow) : null,
                WwwAuthenticate = response.Headers.WwwAuthenticate.Count > 0 ? response.Headers.WwwAuthenticate.ToString() : null,
                Body = Argon.JToken.Parse(await response.Content.ReadAsStringAsync()),
            })
            .UseParameters(kind)
            .AddScrubber(text => text.Replace(unknownId, "{UnknownId}"));
    }

    private static HttpRequestMessage WithAccept(HttpRequestMessage request, string accept)
    {
        request.Headers.TryAddWithoutValidation("Accept", accept);

        return request;
    }

    private async Task SignIn(HttpClient client)
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        client.SetBearerToken(await client.CreateSoloUser(credentials.Email, credentials.Password));
    }
}
