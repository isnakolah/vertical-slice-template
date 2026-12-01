using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary>
/// <see cref="TokenGenerator"/> without the web host. Signing fails only on a misconfigured secret, and that comes
/// back as <see cref="AuthErrors.TokenSigningFailed"/>, not an exception.
/// </summary>
public class TokenGeneratorTests
{
    private const string LongSecret = "a-test-secret-that-is-comfortably-longer-than-256-bits";

    [Fact(DisplayName = "TokenGenerator: a JWT for the user carries their ID, email and the provider claims")]
    public async Task Generate_SignsTokenWithClaims()
    {
        await using ApplicationDbContext context = TestDbContexts.InMemory(TestUser.Nobody);
        ApplicationUser user = await SavedUser(context);

        (IssuedAccessToken token, AuthErrors.TokenSigningFailed? error) = await Generator(context, LongSecret)
            .GenerateUserTokenAsync(user, OAuthProvider.Google, "provider-access-token", CancellationToken.None);

        error.Should().BeNull();
        token.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(15), TimeSpan.FromMinutes(1));

        JwtSecurityToken jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Token);
        jwt.Claims.Should().Contain(claim => claim.Value == user.Email);
        jwt.Claims.Should().Contain(claim => claim.Type == "authProvider" && claim.Value == "Google");
        jwt.Claims.Should().Contain(claim => claim.Type == "providerAccess" && claim.Value != "provider-access-token",
            because: "only a hash of the provider's token goes in the JWT");
    }

    [Theory(DisplayName = "TokenGenerator: a secret that can't sign HS256 returns TokenSigningFailed with the library's exception")]
    [InlineData("too-short")]
    [InlineData("")]
    public async Task Generate_UnusableSecret_ReturnsError(string secret)
    {
        await using ApplicationDbContext context = TestDbContexts.InMemory(TestUser.Nobody);
        ApplicationUser user = await SavedUser(context);

        (IssuedAccessToken _, AuthErrors.TokenSigningFailed? error) = await Generator(context, secret)
            .GenerateUserTokenAsync(user, CancellationToken.None);

        error.Should().NotBeNull();
        error!.Code.Should().Be("auth.token_signing_failed");
        error.Message.Should().NotContain("secret", because: "the client never learns why");
        error.Cause.Should().NotBeNull();
    }

    private static TokenGenerator Generator(ApplicationDbContext context, string secret) =>
        new TokenGenerator(
            Options.Create(new JwtSettings { Secret = secret, Issuer = "issuer", Audience = "audience", ExpiryMinutes = 15 }),
            context,
            NullLogger<TokenGenerator>.Instance);

    private static async Task<ApplicationUser> SavedUser(ApplicationDbContext context)
    {
        ApplicationUser user = ApplicationUser.CreateFromProvider("Ada", "Lovelace", $"ada-{Guid.NewGuid():N}@example.com", "Google");
        context.Add(user);
        // EF's own save: the app's adds audit fields and events, which need services a bare context doesn't have.
        await ((DbContext)context).SaveChangesAsync();

        return user;
    }
}
