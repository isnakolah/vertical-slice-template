using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace VerticalSlice.Api;

/// <inheritdoc/>
public sealed class TokenGenerator(
        IOptions<JwtSettings> jwtSettings,
        IApplicationDbContext dbContext,
        ILogger<TokenGenerator> logger
    ) : ITokenGeneratorService
{
    /// <inheritdoc />
    public Task<Outcome<IssuedAccessToken, AuthErrors.TokenSigningFailed>> GenerateUserTokenAsync(
        ApplicationUser user, CancellationToken cancellationToken) =>
        GenerateAsync(user, providerClaims: [], cancellationToken);

    /// <inheritdoc />
    public Task<Outcome<IssuedAccessToken, AuthErrors.TokenSigningFailed>> GenerateUserTokenAsync(
        ApplicationUser user, OAuthProvider provider, string providerAccessToken, CancellationToken cancellationToken)
    {
        // Only a hash of the provider's token goes in the JWT, for an audit trail: the JWT itself isn't encrypted.
        Claim[] providerClaims = string.IsNullOrEmpty(providerAccessToken)
            ? [new Claim("authProvider", provider.ToString())]
            : [new Claim("authProvider", provider.ToString()), new Claim("providerAccess", ComputeSha256Hash(providerAccessToken))];

        return GenerateAsync(user, providerClaims, cancellationToken);
    }

    /// <summary>
    /// An organization the user is an active member of that isn't suspended, or <see langword="default"/> for one who belongs to none yet:
    /// a first provider sign-in, or a user about to create their organization, still gets a token, as before.
    /// </summary>
    private async Task<OrganizationId> ActiveOrganizationOfAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        // Signing in, nobody is signed in yet, so the tenant filter has no user to scope to. This query does
        // the scoping itself: the organizations the user being signed in is an active member of.
        (OrganizationId organizationId, AuthErrors.NoActiveOrganization? membershipError) = await dbContext
            .GetQueryable<Organization>()
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(organization => organization.Status != OrganizationStatus.Suspended
                                   && organization.OrganizationUsers
                                       .Any(orgUser => orgUser.UserId == user.Id && orgUser.Status == OrganizationUserStatus.Active))
            .Select(organization => organization.Id)
            .FirstOrErrorAsync(
                onMissing: () => new AuthErrors.NoActiveOrganization(user.Id),
                cancellationToken: cancellationToken);

        if (membershipError is AuthErrors.NoActiveOrganization)
            return default;

        return organizationId;
    }

    private async Task<Outcome<IssuedAccessToken, AuthErrors.TokenSigningFailed>> GenerateAsync(
        ApplicationUser user, Claim[] providerClaims, CancellationToken cancellationToken)
    {
        RoleId[] roleIds = await dbContext
            .GetQueryable<UserRole>()
            .Where(userRole => userRole.ApplicationUserId == user.Id && userRole.Role.IsActive)
            .Select(userRole => userRole.Role.Id)
            .ToArrayAsync(cancellationToken);

        OrganizationId organizationId = await ActiveOrganizationOfAsync(user, cancellationToken);

        List<Claim> claims =
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim("organizationId", organizationId.ToString()),
            .. roleIds.Select(roleId => new Claim(ClaimTypes.Role, roleId.ToString())),
            .. providerClaims,
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(JwtRegisteredClaimNames.Iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
        ];

        TimeSpan lifetime = TimeSpan.FromMinutes(jwtSettings.Value.ExpiryMinutes);
        DateTime expiresAt = DateTime.UtcNow.Add(lifetime);

        (string token, AuthErrors.TokenSigningFailed? error) = Sign(claims, expiresAt);

        if (error is AuthErrors.TokenSigningFailed)
            return error;

        return new IssuedAccessToken(token, lifetime, expiresAt);
    }

    /// <summary>
    /// Signs the JWT with the configured secret. The token library throws when the secret can't sign with HS256,
    /// such as one shorter than 256 bits, which startup doesn't check; that comes back as
    /// <see cref="AuthErrors.TokenSigningFailed"/>.
    /// </summary>
    [ErrorAdapter]
    private Outcome<string, AuthErrors.TokenSigningFailed> Sign(IEnumerable<Claim> claims, DateTime expiresAt)
    {
        try
        {
            SymmetricSecurityKey key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Value.Secret));
            SigningCredentials credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            JwtSecurityToken token = new JwtSecurityToken(
                issuer: jwtSettings.Value.Issuer,
                audience: jwtSettings.Value.Audience,
                claims: claims,
                expires: expiresAt,
                signingCredentials: credentials);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or SecurityTokenException)
        {
            // Recorded with the request's trace; the error the client gets says nothing about the secret.
            logger.LogError(exception, "The access token couldn't be signed; check JwtSettings");
            Activity.Current?.AddException(exception);

            return new AuthErrors.TokenSigningFailed(exception);
        }
    }

    private static string ComputeSha256Hash(string rawData)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));

        return Convert.ToBase64String(bytes);
    }
}
