using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.Auth.Services;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;
// The app's global alias for what a provider call returns; global aliases don't cross assemblies.
using OAuthProviderErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.Features.Auth.AuthErrors.ProviderRejected,
    VerticalSlice.Api.Features.Auth.AuthErrors.ProviderUnavailable>;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary>
/// The provider services and their factory, without the web host: each provider's HTTP API is a stub, so every way it
/// can answer is a value the service returns, never an exception.
/// </summary>
public class OAuthProviderServiceTests
{
    private static readonly OAuthCodeDTO Code = new OAuthCodeDTO { Code = "code", RedirectUri = "https://app.example/callback" };

    private const string Tokens = """{"access_token":"access","token_type":"Bearer","expires_in":60,"refresh_token":"refresh","scope":"email"}""";

    [Theory(DisplayName = "OAuth providers: a 400, 401 or 403 to the code exchange is ProviderRejected")]
    [MemberData(nameof(EveryProviderWithRefusal))]
    public async Task ExchangeCode_Refused_IsRejected(OAuthProvider provider, HttpStatusCode status)
    {
        IOAuthProviderService service = Service(provider, _ => StubProviderHandler.Json(status, """{"error":"invalid_grant"}"""));

        (OAuthTokens _, OAuthProviderErrors? error) = await service.ExchangeCodeAsync(Code, CancellationToken.None);

        error!.Value.Value.Should().BeOfType<AuthErrors.ProviderRejected>().Which.Provider.Should().Be(provider);
    }

    [Theory(DisplayName = "OAuth providers: a 5xx or 429 to the code exchange is ProviderUnavailable, with the status in its cause")]
    [MemberData(nameof(EveryProviderWithOutage))]
    public async Task ExchangeCode_Failing_IsUnavailable(OAuthProvider provider, HttpStatusCode status)
    {
        IOAuthProviderService service = Service(provider, _ => StubProviderHandler.Json(status, "{}"));

        (OAuthTokens _, OAuthProviderErrors? error) = await service.ExchangeCodeAsync(Code, CancellationToken.None);

        AuthErrors.ProviderUnavailable unavailable = error!.Value.Value.Should().BeOfType<AuthErrors.ProviderUnavailable>().Subject;
        unavailable.Cause.Should().BeOfType<HttpRequestException>().Which.StatusCode.Should().Be(status);
    }

    [Theory(DisplayName = "OAuth providers: no connection, a timeout, unreadable JSON or no access_token is ProviderUnavailable")]
    [MemberData(nameof(EveryProviderWithFailure))]
    public async Task ExchangeCode_Unusable_IsUnavailable(OAuthProvider provider, string failure)
    {
        IOAuthProviderService service = Service(provider, _ => failure switch
        {
            "network" => throw new HttpRequestException("connection refused"),
            "timeout" => throw new TaskCanceledException("timeout", new TimeoutException()),
            "html" => StubProviderHandler.Json(HttpStatusCode.OK, "<html></html>"),
            _ => StubProviderHandler.Json(HttpStatusCode.OK, """{"token_type":"Bearer"}"""),
        });

        (OAuthTokens _, OAuthProviderErrors? error) = await service.ExchangeCodeAsync(Code, CancellationToken.None);

        error!.Value.Value.Should().BeOfType<AuthErrors.ProviderUnavailable>().Which.Cause.Should().NotBeNull();
    }

    [Fact(DisplayName = "OAuth providers: the caller cancelling isn't turned into an error; the request just ends")]
    public async Task ExchangeCode_CallerCancels_Throws()
    {
        using CancellationTokenSource cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        IOAuthProviderService service = Service(OAuthProvider.Google, _ => throw new TaskCanceledException());

        Func<Task> exchange = () => service.ExchangeCodeAsync(Code, cancelled.Token);

        await exchange.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory(DisplayName = "OAuth providers: a token response is read from the OAuth snake_case names")]
    [MemberData(nameof(EveryProvider))]
    public async Task ExchangeCode_Success_ReadsTokens(OAuthProvider provider)
    {
        IOAuthProviderService service = Service(provider, _ => StubProviderHandler.Json(HttpStatusCode.OK, Tokens));

        (OAuthTokens tokens, OAuthProviderErrors? error) = await service.ExchangeCodeAsync(Code, CancellationToken.None);

        error.Should().BeNull();
        tokens.AccessToken.Should().Be("access");
        tokens.AccessTokenExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddSeconds(60), TimeSpan.FromSeconds(10));
    }

    [Theory(DisplayName = "OAuth providers: each service uses the named HTTP client the app registers for it")]
    [MemberData(nameof(EveryProvider))]
    public void Service_UsesItsNamedClient(OAuthProvider provider)
    {
        StubHttpClientFactory clients = new StubHttpClientFactory(new StubProviderHandler(_ => StubProviderHandler.Json(HttpStatusCode.OK, "{}")));

        _ = Create(provider, clients, Configured(provider));

        clients.Names.Should().Equal($"{provider}OAuth");
    }

    [Theory(DisplayName = "OAuth providers: a profile is read from each provider's own field names")]
    [InlineData(OAuthProvider.Google, """{"id":"1","email":"a@example.com","given_name":"Ada","family_name":"Lovelace","verified_email":true}""", "a@example.com", "Ada", "Lovelace")]
    [InlineData(OAuthProvider.Facebook, """{"id":"1","email":"a@example.com","first_name":"Ada","last_name":"Lovelace","picture":{"data":{"url":"https://p"}}}""", "a@example.com", "Ada", "Lovelace")]
    [InlineData(OAuthProvider.Twitter, """{"data":{"id":"1","name":"Ada","profile_image_url":"https://p"}}""", null, null, null)]
    [InlineData(OAuthProvider.Instagram, """{"id":"1","username":"ada"}""", null, null, null)]
    public async Task GetProfile_ReadsFields(OAuthProvider provider, string profile, string? email, string? firstName, string? lastName)
    {
        IOAuthProviderService service = Service(provider, _ => StubProviderHandler.Json(HttpStatusCode.OK, profile));

        (OAuthUserInfo user, OAuthProviderErrors? error) = await service.GetProfileAsync("access", CancellationToken.None);

        error.Should().BeNull();
        user.ProviderUserId.Should().Be("1");
        user.Email.Should().Be(email);
        user.FirstName.Should().Be(firstName);
        user.LastName.Should().Be(lastName);
    }

    [Fact(DisplayName = "OAuth providers: LinkedIn's email comes from a second call, and its failing leaves the profile without one")]
    public async Task LinkedInProfile_EmailIsOptional()
    {
        const string profile = """{"id":"1","firstName":{"localized":{"en_US":"Ada"}},"lastName":{"localized":{"en_US":"Lovelace"}}}""";
        const string email = """{"elements":[{"handle~":{"emailAddress":"a@example.com"}}]}""";

        IOAuthProviderService withEmail = Service(OAuthProvider.LinkedIn, request => request.RequestUri!.AbsolutePath.Contains("emailAddress")
            ? StubProviderHandler.Json(HttpStatusCode.OK, email)
            : StubProviderHandler.Json(HttpStatusCode.OK, profile));
        IOAuthProviderService emailFails = Service(OAuthProvider.LinkedIn, request => request.RequestUri!.AbsolutePath.Contains("emailAddress")
            ? StubProviderHandler.Json(HttpStatusCode.ServiceUnavailable, "{}")
            : StubProviderHandler.Json(HttpStatusCode.OK, profile));

        (OAuthUserInfo found, OAuthProviderErrors? foundError) = await withEmail.GetProfileAsync("access", CancellationToken.None);
        (OAuthUserInfo missing, OAuthProviderErrors? missingError) = await emailFails.GetProfileAsync("access", CancellationToken.None);

        foundError.Should().BeNull();
        found.Email.Should().Be("a@example.com");
        found.FirstName.Should().Be("Ada");
        missingError.Should().BeNull();
        missing.Email.Should().BeNull();
        missing.LastName.Should().Be("Lovelace");
    }

    [Theory(DisplayName = "OAuth providers: a profile without an ID is ProviderUnavailable")]
    [MemberData(nameof(EveryProvider))]
    public async Task GetProfile_WithoutId_IsUnavailable(OAuthProvider provider)
    {
        IOAuthProviderService service = Service(provider, _ => StubProviderHandler.Json(HttpStatusCode.OK, "{}"));

        (OAuthUserInfo _, OAuthProviderErrors? error) = await service.GetProfileAsync("access", CancellationToken.None);

        error!.Value.Value.Should().BeOfType<AuthErrors.ProviderUnavailable>();
    }

    [Theory(DisplayName = "OAuth providers: Twitter and Instagram can't refresh: ProviderRejected, with no call made")]
    [InlineData(OAuthProvider.Twitter)]
    [InlineData(OAuthProvider.Instagram)]
    public async Task Refresh_Unsupported_IsRejected(OAuthProvider provider)
    {
        StubProviderHandler handler = new StubProviderHandler(_ => StubProviderHandler.Json(HttpStatusCode.OK, Tokens));
        IOAuthProviderService service = Create(provider, new StubHttpClientFactory(handler), Configured(provider));

        (OAuthTokens _, OAuthProviderErrors? error) = await service.RefreshAsync("refresh", CancellationToken.None);

        error!.Value.Value.Should().BeOfType<AuthErrors.ProviderRejected>();
        handler.Requests.Should().BeEmpty();
    }

    [Theory(DisplayName = "OAuth providers: Google and LinkedIn keep the refresh token when the provider doesn't send a new one")]
    [InlineData(OAuthProvider.Google)]
    [InlineData(OAuthProvider.LinkedIn)]
    public async Task Refresh_KeepsRefreshToken(OAuthProvider provider)
    {
        IOAuthProviderService service = Service(provider, _ => StubProviderHandler.Json(HttpStatusCode.OK, """{"access_token":"new-access","expires_in":60}"""));

        (OAuthTokens tokens, OAuthProviderErrors? error) = await service.RefreshAsync("old-refresh", CancellationToken.None);

        error.Should().BeNull();
        tokens.AccessToken.Should().Be("new-access");
        tokens.RefreshToken.Should().Be("old-refresh");
    }

    [Fact(DisplayName = "OAuth providers: Facebook's new long-lived access token stands in as the refresh token")]
    public async Task FacebookRefresh_UsesAccessTokenAsRefreshToken()
    {
        IOAuthProviderService service = Service(OAuthProvider.Facebook, _ => StubProviderHandler.Json(HttpStatusCode.OK, """{"access_token":"long-lived","expires_in":5184000}"""));

        (OAuthTokens tokens, OAuthProviderErrors? error) = await service.RefreshAsync("old", CancellationToken.None);

        error.Should().BeNull();
        tokens.RefreshToken.Should().Be("long-lived");
    }

    [Theory(DisplayName = "OAuth providers: without a client ID and secret, a call is ProviderUnavailable and nothing is sent")]
    [MemberData(nameof(EveryProvider))]
    public async Task Unconfigured_IsUnavailable(OAuthProvider provider)
    {
        StubProviderHandler handler = new StubProviderHandler(_ => StubProviderHandler.Json(HttpStatusCode.OK, Tokens));
        IOAuthProviderService service = Create(provider, new StubHttpClientFactory(handler), new ConfigurationBuilder().Build());

        (OAuthTokens _, OAuthProviderErrors? error) = await service.ExchangeCodeAsync(Code, CancellationToken.None);

        error!.Value.Value.Should().BeOfType<AuthErrors.ProviderUnavailable>().Which.Cause.Should().BeNull();
        handler.Requests.Should().BeEmpty();
    }

    [Fact(DisplayName = "OAuthProviderServiceFactory: Unknown, an unconfigured provider, or one with no service is ProviderNotSupported")]
    public void Factory_UnsupportedProviders_AreErrors()
    {
        ServiceCollection services = new ServiceCollection();
        services.AddKeyedSingleton<IOAuthProviderService>(OAuthProvider.Google, Service(OAuthProvider.Google, _ => StubProviderHandler.Json(HttpStatusCode.OK, "{}")));
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OAuth:Google:ClientId"] = "id",
                ["OAuth:Google:ClientSecret"] = "secret",
                ["OAuth:Facebook:ClientId"] = "id",
                ["OAuth:Facebook:ClientSecret"] = "secret",
                ["OAuth:Unknown:ClientId"] = "id",
                ["OAuth:Unknown:ClientSecret"] = "secret",
            })
            .Build();
        OAuthProviderServiceFactory factory = new OAuthProviderServiceFactory(services.BuildServiceProvider(), configuration);

        factory.GetProviderService(OAuthProvider.Google).TryGetValue(out IOAuthProviderService? google, out AuthErrors.ProviderNotSupported? _).Should().BeTrue();
        google!.Provider.Should().Be(OAuthProvider.Google);

        foreach (OAuthProvider provider in new[] { OAuthProvider.Unknown, OAuthProvider.Twitter, OAuthProvider.Facebook })
        {
            factory.GetProviderService(provider).TryGetValue(out IOAuthProviderService? _, out AuthErrors.ProviderNotSupported? error).Should().BeFalse();
            error!.Provider.Should().Be(provider);
            error.Field.Should().Be("provider");
        }
    }

    private static readonly OAuthProvider[] AllProviders =
        [OAuthProvider.Google, OAuthProvider.Facebook, OAuthProvider.Twitter, OAuthProvider.Instagram, OAuthProvider.LinkedIn];

    public static TheoryData<OAuthProvider> EveryProvider => new TheoryData<OAuthProvider>(AllProviders);

    public static TheoryData<OAuthProvider, HttpStatusCode> EveryProviderWithRefusal =>
        EveryProviderWithStatus(HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);

    public static TheoryData<OAuthProvider, HttpStatusCode> EveryProviderWithOutage =>
        EveryProviderWithStatus(HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable, HttpStatusCode.TooManyRequests);

    private static TheoryData<OAuthProvider, HttpStatusCode> EveryProviderWithStatus(params HttpStatusCode[] statuses)
    {
        TheoryData<OAuthProvider, HttpStatusCode> data = new TheoryData<OAuthProvider, HttpStatusCode>();

        foreach (OAuthProvider provider in AllProviders)
            foreach (HttpStatusCode status in statuses)
                data.Add(provider, status);

        return data;
    }

    public static TheoryData<OAuthProvider, string> EveryProviderWithFailure
    {
        get
        {
            TheoryData<OAuthProvider, string> data = new TheoryData<OAuthProvider, string>();

            foreach (OAuthProvider provider in AllProviders)
                foreach (string failure in new[] { "network", "timeout", "html", "no-access-token" })
                    data.Add(provider, failure);

            return data;
        }
    }

    private static IConfiguration Configured(OAuthProvider provider) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"OAuth:{provider}:ClientId"] = "client-id",
                [$"OAuth:{provider}:ClientSecret"] = "client-secret",
            })
            .Build();

    private static IOAuthProviderService Service(OAuthProvider provider, Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        Create(provider, new StubHttpClientFactory(new StubProviderHandler(answer)), Configured(provider));

    private static IOAuthProviderService Create(OAuthProvider provider, IHttpClientFactory clients, IConfiguration configuration) =>
        provider switch
        {
            OAuthProvider.Google => new GoogleOAuthService(clients, configuration, NullLogger<GoogleOAuthService>.Instance),
            OAuthProvider.Facebook => new FacebookOAuthService(clients, configuration, NullLogger<FacebookOAuthService>.Instance),
            OAuthProvider.Twitter => new TwitterOAuthService(clients, configuration, NullLogger<TwitterOAuthService>.Instance),
            OAuthProvider.Instagram => new InstagramOAuthService(clients, configuration, NullLogger<InstagramOAuthService>.Instance),
            OAuthProvider.LinkedIn => new LinkedInOAuthService(clients, configuration, NullLogger<LinkedInOAuthService>.Instance),
            _ => throw new ArgumentOutOfRangeException(nameof(provider)),
        };
}
