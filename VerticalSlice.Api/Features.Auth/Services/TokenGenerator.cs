using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace VerticalSlice.Api;

public sealed class TokenGenerator(
        IOptions<JwtSettings> jwtSettings,
        IApplicationDbContext dbContext
    ) : ITokenGeneratorService
{
    /// <inheritdoc />
    public async Task<(string Token, DateTime ExpiresIn)> GenerateUserToken(int userId, CancellationToken cancellationToken)
    {
        return await GenerateUserToken(userId, provider: null, providerAccessToken: null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<(string Token, DateTime ExpiresIn)> GenerateUserToken(int userId, OAuthProvider? provider, string? providerAccessToken, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            throw new InvalidOperationException($"User with ID {userId} not found.");
        }

        var roleIds = await dbContext
            .GetQueryable<UserRole>()
            .Where(userRole => userRole.ApplicationUserId == userId)
            .Include(userRole => userRole.Role)
            .Where(userRole => userRole.Role.IsActive)
            .Select(userRole => userRole.Role.Id)
            .ToArrayAsync(cancellationToken);
        
        // Signing in, nobody is signed in yet, so the tenant filter has no user to scope to. This query does
        // the scoping itself: the organizations the user being signed in is an active member of.
        var organizationId = await dbContext
            .GetQueryable<Organization>()
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(
                organization => organization.OrganizationUsers
                    .Any(orgUser => 
                        orgUser.UserId == userId 
                        && orgUser.Status == OrganizationUserStatus.Active
                    )
                )
            .Select(organization => organization.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new("organizationId", organizationId.ToString())
        };

        claims.AddRange(roleIds.Select(roleId => new Claim(ClaimTypes.Role, roleId.ToString())));
        
        // Add OAuth provider claims if provider is specified
        if (provider.HasValue)
        {
            claims.Add(new Claim("authProvider", provider.Value.ToString()));
            
            // Optionally add hashed provider access token for additional security/audit trail
            if (!string.IsNullOrEmpty(providerAccessToken))
            {
                var hashedProviderToken = ComputeSha256Hash(providerAccessToken);
                claims.Add(new Claim("providerAccess", hashedProviderToken));
            }
        }
        
        var expiresAt = DateTime.UtcNow.AddMinutes(jwtSettings.Value.ExpiryMinutes);

        var authToken = GenerateToken(claims, expiresAt);

        return (authToken, expiresAt);
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method validates tokens generated with or without OAuth provider claims.
    /// OAuth provider-specific claims (authProvider and providerAccess) are preserved in the resulting ClaimsPrincipal.
    /// </remarks>
    public ClaimsPrincipal ValidateToken(string token)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(jwtSettings.Value.Secret);

        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Value.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Value.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(key),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };

        return tokenHandler.ValidateToken(token, validationParameters, out _);
    }

    private string GenerateToken(IEnumerable<Claim> claims, DateTime expiresAt)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Value.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claimsList = claims.ToList();

        claimsList.AddRange(
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(JwtRegisteredClaimNames.Iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64));

        var token = new JwtSecurityToken(
            issuer: jwtSettings.Value.Issuer,
            audience: jwtSettings.Value.Audience,
            claims: claimsList,
            expires: expiresAt,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string ComputeSha256Hash(string rawData)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));
        return Convert.ToBase64String(bytes);
    }
}
