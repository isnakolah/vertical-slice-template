using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <inheritdoc/>
public sealed class EmailTokenService(
        IApplicationDbContext dbContext,
        IDateTimeService dateTimeService,
        IOptions<AccountEmailSettings> settings
    ) : IEmailTokenService
{
    private const int TokenBytes = 32;

    /// <inheritdoc />
    public async Task<IssuedEmailToken> IssueAsync(ApplicationUser user, EmailTokenPurpose purpose, CancellationToken cancellationToken)
    {
        DateTime now = dateTimeService.UtcNow;

        await SetAsideOpenTokensAsync(user.Id, purpose, now, cancellationToken);

        // URL-safe, because it travels in a link.
        string rawToken = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        DateTime expiresAt = now + LifetimeOf(purpose);

        dbContext.Add(ApplicationUserEmailToken.Create(
            user: user,
            purpose: purpose,
            tokenHash: RefreshTokenService.ComputeSha256Hash(rawToken),
            expiresAt: expiresAt));

        return new IssuedEmailToken(rawToken, expiresAt);
    }

    /// <inheritdoc />
    public async Task<Outcome<ApplicationUser, TError>> RedeemAsync<TError>(
        string token, EmailTokenPurpose purpose, Func<TError> onInvalid, CancellationToken cancellationToken)
        where TError : Error
    {
        string hash = RefreshTokenService.ComputeSha256Hash(token);
        DateTime now = dateTimeService.UtcNow;

        (ApplicationUserEmailToken redeemed, TError? error) = await dbContext
            .GetQueryable<ApplicationUserEmailToken>()
            .Include(emailToken => emailToken.User)
            .FirstOrErrorAsync(
                // A token for another purpose is no token at all here.
                predicate: emailToken => emailToken.TokenHash == hash && emailToken.Purpose == purpose && !emailToken.User.IsDeleted,
                onMissing: onInvalid,
                cancellationToken: cancellationToken);

        if (error is not null)
            return error;

        if (!redeemed.IsRedeemable(now))
            return onInvalid();

        // This one and any other still open: the purpose is served, so no older link may serve it again.
        await SetAsideOpenTokensAsync(redeemed.UserId, purpose, now, cancellationToken);
        redeemed.Use(now);

        return redeemed.User;
    }

    private async Task SetAsideOpenTokensAsync(
        ApplicationUserId userId, EmailTokenPurpose purpose, DateTime now, CancellationToken cancellationToken)
    {
        List<ApplicationUserEmailToken> open = await dbContext
            .GetQueryable<ApplicationUserEmailToken>()
            .Where(emailToken => emailToken.UserId == userId && emailToken.Purpose == purpose && emailToken.UsedAt == null)
            .ToListAsync(cancellationToken);

        foreach (ApplicationUserEmailToken emailToken in open)
            emailToken.Use(now);
    }

    private TimeSpan LifetimeOf(EmailTokenPurpose purpose) => purpose switch
    {
        EmailTokenPurpose.EmailConfirmation => settings.Value.EmailConfirmationLifetime,
        EmailTokenPurpose.PasswordReset => settings.Value.PasswordResetLifetime,
        _ => throw new System.Diagnostics.UnreachableException($"No lifetime for {purpose}."),
    };
}
