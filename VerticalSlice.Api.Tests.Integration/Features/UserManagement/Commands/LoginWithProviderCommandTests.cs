using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.Enums;
using VerticalSlice.Api.Tests.Integration.Features.Auth;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

/// <summary>
/// POST /api/users/login/provider/{provider}. Google stands in for every provider: its HTTP API is answered by a stub,
/// so each way the provider can answer is tested without a real account. Each provider's own parsing is tested in
/// <see cref="OAuthProviderServiceTests"/>.
/// </summary>
[Collection("Integration Tests")]
public class LoginWithProviderCommandTests(
        CustomWebApplicationFactory factory
    ) : IntegrationTestBase(factory)
{
    private const string GoogleTokenUrl = "https://oauth2.googleapis.com/token";

    private readonly CustomWebApplicationFactory _factory = factory;

    // The route binds the enum by its exact name: "google" doesn't bind, "Google" does.
    private static string Login(OAuthProvider provider) =>
        Routes.Auth.LoginWithProvider.Replace("{provider}", provider.ToString());

    private static LoginWithProviderRequestDTO ValidRequest => new LoginWithProviderRequestDTO
    {
        Code = "auth-code-from-consent-screen",
        RedirectUri = "http://localhost:3000/auth/google/callback",
        State = "state"
    };

    [Fact(DisplayName = "LoginWithProviderCommand: a first sign-in creates the account and returns tokens; a second signs in to the same account")]
    public async Task FirstAndSecondSignIn_ReturnTokensForOneAccount()
    {
        string email = $"provider-{Guid.NewGuid():N}@example.com";
        StubProviderHandler google = GoogleAnswering(GoogleProfile(email, "Ada", "Lovelace"));
        HttpClient client = _factory.WithProvider(OAuthProvider.Google, google).CreateClient();

        HttpResponseMessage first = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);
        HttpResponseMessage second = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        first.StatusCode.Should().Be(HttpStatusCode.OK, because: await first.Content.ReadAsStringAsync());
        second.StatusCode.Should().Be(HttpStatusCode.OK, because: await second.Content.ReadAsStringAsync());

        LoginResponseDTO? firstSession = await first.Content.ReadResourceAsync<LoginResponseDTO>();
        LoginResponseDTO? secondSession = await second.Content.ReadResourceAsync<LoginResponseDTO>();

        firstSession!.AccessToken.Should().NotBeNullOrWhiteSpace();
        firstSession.RefreshToken.Should().NotBeNullOrWhiteSpace();
        firstSession.User.Email.Should().Be(email);
        firstSession.User.FirstName.Should().Be("Ada");
        firstSession.User.Active.Should().BeTrue();
        secondSession!.User.Id.Should().Be(firstSession.User.Id, because: "a returning user signs in to their account, not a new one");

        // However they signed in, the session is this server's, so its refresh token renews it.
        HttpResponseMessage refreshed = await client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = secondSession.RefreshToken });
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK, because: await refreshed.Content.ReadAsStringAsync());
        (await refreshed.Content.ReadResourceAsync<LoginResponseDTO>())!.User.Id.Should().Be(firstSession.User.Id);
    }

    [Fact(DisplayName = "LoginWithProviderCommand: the token request carries the code and the app's credentials, and the profile request the provider's token")]
    public async Task SignIn_SendsCodeAndCredentials()
    {
        StubProviderHandler google = GoogleAnswering(GoogleProfile($"provider-{Guid.NewGuid():N}@example.com", "Ada", "Lovelace"));
        HttpClient client = _factory.WithProvider(OAuthProvider.Google, google).CreateClient();

        (await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest)).StatusCode.Should().Be(HttpStatusCode.OK);

        int tokenRequest = google.Requests.FindIndex(request => request.RequestUri!.ToString() == GoogleTokenUrl);
        google.Bodies[tokenRequest].Should().Contain("code=auth-code-from-consent-screen").And.Contain("client_id=test-client-id");

        HttpRequestMessage profileRequest = google.Requests.First(request => request.RequestUri!.ToString() != GoogleTokenUrl);
        profileRequest.Headers.Authorization!.Parameter.Should().Be("google-access-token");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: the provider refusing the code returns a 401 problem, auth.provider_rejected, without its answer")]
    public async Task ProviderRefusesCode_ReturnsUnauthorizedProblem()
    {
        StubProviderHandler google = new StubProviderHandler(_ => StubProviderHandler.Json(
            HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"Bad Request secret-detail"}"""));
        HttpClient client = _factory.WithProvider(OAuthProvider.Google, google).CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.provider_rejected");
        problem.GetProperty("title").GetString().Should().Be("The sign-in provider refused the sign-in");
        problem.ToString().Should().NotContain("invalid_grant").And.NotContain("secret-detail");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: the provider refusing its own access token for the profile returns auth.provider_rejected")]
    public async Task ProviderRefusesProfile_ReturnsUnauthorizedProblem()
    {
        StubProviderHandler google = new StubProviderHandler(request => request.RequestUri!.ToString() == GoogleTokenUrl
            ? StubProviderHandler.Json(HttpStatusCode.OK, GoogleTokens)
            : StubProviderHandler.Json(HttpStatusCode.Unauthorized, """{"error":"invalid_token"}"""));
        HttpClient client = _factory.WithProvider(OAuthProvider.Google, google).CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.provider_rejected");
    }

    [Theory(DisplayName = "LoginWithProviderCommand: a provider outage or an answer it can't read returns a 503 problem, auth.provider_unavailable")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":"backend down"}""")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":"slow down"}""")]
    [InlineData(HttpStatusCode.OK, "<html>not json</html>")]
    [InlineData(HttpStatusCode.OK, """{"token_type":"Bearer"}""")]
    public async Task ProviderUnavailable_ReturnsServiceUnavailableProblem(HttpStatusCode status, string body)
    {
        StubProviderHandler google = new StubProviderHandler(_ => StubProviderHandler.Json(status, body));
        HttpClient client = _factory.WithProvider(OAuthProvider.Google, google).CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.ServiceUnavailable, "auth.provider_unavailable");
        problem.GetProperty("title").GetString().Should().Be("The sign-in provider isn't available");
        response.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromSeconds(30));
        problem.ToString().Should().NotContain("backend down").And.NotContain("not json");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: the provider unreachable returns a 503 problem, auth.provider_unavailable")]
    public async Task ProviderUnreachable_ReturnsServiceUnavailableProblem()
    {
        StubProviderHandler google = new StubProviderHandler(_ => throw new HttpRequestException("No such host is known."));
        HttpClient client = _factory.WithProvider(OAuthProvider.Google, google).CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.ServiceUnavailable, "auth.provider_unavailable");
        problem.ToString().Should().NotContain("No such host");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: a profile without an email returns a 400 problem, auth.provider_profile_incomplete")]
    public async Task ProfileWithoutEmail_ReturnsBadRequestProblem()
    {
        StubProviderHandler google = GoogleAnswering("""{"id":"google-user-1","given_name":"Ada","family_name":"Lovelace"}""");
        HttpClient client = _factory.WithProvider(OAuthProvider.Google, google).CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.provider_profile_incomplete");
        problem.GetProperty("title").GetString().Should().Be("The provider's profile is incomplete");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: a new account's profile without a last name returns auth.provider_profile_incomplete")]
    public async Task NewAccountWithoutName_ReturnsBadRequestProblem()
    {
        StubProviderHandler google = GoogleAnswering(GoogleProfile($"provider-{Guid.NewGuid():N}@example.com", "Ada", lastName: null));
        HttpClient client = _factory.WithProvider(OAuthProvider.Google, google).CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.provider_profile_incomplete");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: an account that isn't active returns a 401 problem, auth.account_inactive")]
    public async Task InactiveAccount_ReturnsUnauthorizedProblem()
    {
        string email = $"deactivated-{Guid.NewGuid():N}@example.com";
        StubProviderHandler google = GoogleAnswering(GoogleProfile(email, "Ada", "Lovelace"));
        WebApplicationFactory<Program> app = _factory.WithProvider(OAuthProvider.Google, google);
        HttpClient client = app.CreateClient();
        (await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest)).StatusCode.Should().Be(HttpStatusCode.OK);
        await Deactivate(app, email);

        HttpResponseMessage response = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.account_inactive");
        problem.GetProperty("detail").GetString().Should().Be("This account isn't active. Ask an admin of your organization to activate it.");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: a deleted account's email returns auth.account_inactive, not a second account")]
    public async Task DeletedAccount_ReturnsUnauthorizedProblem()
    {
        string email = $"deleted-{Guid.NewGuid():N}@example.com";
        StubProviderHandler google = GoogleAnswering(GoogleProfile(email, "Ada", "Lovelace"));
        WebApplicationFactory<Program> app = _factory.WithProvider(OAuthProvider.Google, google);
        HttpClient client = app.CreateClient();
        (await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest)).StatusCode.Should().Be(HttpStatusCode.OK);
        await SoftDelete(app, email);

        HttpResponseMessage response = await client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest);

        await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.account_inactive");
    }

    [Theory(DisplayName = "LoginWithProviderCommand: a provider without a client ID and secret returns a 400 problem, auth.provider_not_supported, naming provider")]
    [InlineData(OAuthProvider.Google)]
    [InlineData(OAuthProvider.Facebook)]
    [InlineData(OAuthProvider.Twitter)]
    [InlineData(OAuthProvider.Instagram)]
    [InlineData(OAuthProvider.LinkedIn)]
    public async Task UnconfiguredProvider_ReturnsBadRequestProblem(OAuthProvider provider)
    {
        // The test settings configure no provider, so none is called.
        HttpResponseMessage response = await Client.PostAsJsonAsync(Login(provider), ValidRequest);

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.provider_not_supported");
        problem.GetProperty("errors").GetProperty("provider")[0].GetString().Should().StartWith("This server doesn't sign in with ");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: the Unknown provider returns a 400 problem, auth.provider_not_supported")]
    public async Task UnknownProvider_ReturnsBadRequestProblem()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(Login(OAuthProvider.Unknown), ValidRequest);

        await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.provider_not_supported");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: an empty authorization code returns a 400 problem, request.invalid")]
    public async Task EmptyAuthCode_ReturnsBadRequest()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest with { Code = "" });

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Extensions["code"]!.ToString().Should().Be("request.invalid");
        problem.Errors.Should().ContainKey("code");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: a redirect URI that isn't a URL returns a 400 problem, request.invalid")]
    public async Task InvalidRedirectUri_ReturnsBadRequest()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(Login(OAuthProvider.Google), ValidRequest with { RedirectUri = "not-a-valid-uri" });

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Errors.Should().ContainKey("redirectUri");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: a provider name the route can't read returns 400")]
    public async Task UnreadableProvider_ReturnsBadRequest()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync("/api/v1/auth/login/unsupportedprovider", ValidRequest);

        // Rejected while binding the route, before any handler runs.
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private const string GoogleTokens =
        """{"access_token":"google-access-token","token_type":"Bearer","expires_in":3599,"refresh_token":"google-refresh-token","scope":"openid email profile"}""";

    private static string GoogleProfile(string email, string firstName, string? lastName) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = $"google-{Guid.NewGuid():N}",
            ["email"] = email,
            ["verified_email"] = true,
            ["name"] = $"{firstName} {lastName}".Trim(),
            ["given_name"] = firstName,
            ["family_name"] = lastName,
        });

    // Answers the token request with tokens, and any other (the profile) with the profile.
    private static StubProviderHandler GoogleAnswering(string profile) =>
        new StubProviderHandler(request => request.RequestUri!.ToString() == GoogleTokenUrl
            ? StubProviderHandler.Json(HttpStatusCode.OK, GoogleTokens)
            : StubProviderHandler.Json(HttpStatusCode.OK, profile));

    private static async Task Deactivate(WebApplicationFactory<Program> app, string email)
    {
        using IServiceScope scope = app.Services.CreateScope();
        DbContext dbContext = (DbContext)scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ApplicationUser user = await dbContext.Set<ApplicationUser>().SingleAsync(existing => existing.Email == email);
        user.Deactivate();
        await dbContext.SaveChangesAsync();
    }

    private static async Task SoftDelete(WebApplicationFactory<Program> app, string email)
    {
        using IServiceScope scope = app.Services.CreateScope();
        DbContext dbContext = (DbContext)scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ApplicationUser user = await dbContext.Set<ApplicationUser>().SingleAsync(existing => existing.Email == email);
        dbContext.Entry(user).Property(nameof(ApplicationUser.IsDeleted)).CurrentValue = true;
        await dbContext.SaveChangesAsync();
    }
}
