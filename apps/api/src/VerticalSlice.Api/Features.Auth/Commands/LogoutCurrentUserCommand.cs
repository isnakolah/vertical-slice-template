using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

using LogoutCurrentUserOutcome = Outcome<
    Done,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

/// <summary>Sign out the current user</summary>
/// <remarks>
/// Revokes all of the current user's refresh tokens and answers 204, also when there was nothing left to revoke, so the call
/// is safe to retry. Access tokens already issued keep working until they expire.
/// </remarks>
[Authorize]
[PasswordRateLimited]
[ActionCommand(Routes.Auth.Logout)]
public sealed record LogoutCurrentUserCommand : IControlPlaneRequest, IHasRequestPromises<LogoutCurrentUserCommand>
{
    public static void Promises(RequestPromises<LogoutCurrentUserCommand> promises) => promises
        .Allows(Audience.SignedIn)
        .Answers();
}

public sealed class LogoutCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService,
        IDateTimeService dateTimeService,
        ILogger<LogoutCommandHandler> logger
    ) : IRequestHandler<LogoutCurrentUserCommand, LogoutCurrentUserOutcome>
{
    public async Task<LogoutCurrentUserOutcome> HandleAsync(
        LogoutCurrentUserCommand request, CancellationToken cancellationToken)
    {
        // TODO: logout provider tokens if applicable (e.g., OAuth)
        ApplicationUserRefreshToken[] activeRefreshTokens = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .Where(appRefreshToken =>
                appRefreshToken.UserId == currentUserService.UserId
                && appRefreshToken.RevokedAt == null
                && appRefreshToken.ExpiresAt > dateTimeService.UtcNow)
            .ToArrayAsync(cancellationToken);

        // Already signed out: the state the caller asked for holds.
        if (activeRefreshTokens.Length == 0)
            return Done.Value;

        foreach (ApplicationUserRefreshToken refreshToken in activeRefreshTokens)
            refreshToken.Revoke(dateTimeService.UtcNow);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                // Refresh tokens have no concurrency token, so a change since the read means they were deleted: signed out.
                .Replace((PersistenceErrors.Changed changed) => Done.Value)
                .PassOn<LogoutCurrentUserOutcome>();

        logger.LogInformation("User {UserId} logged out successfully at {Time}", currentUserService.UserId, dateTimeService.UtcNow);

        return Done.Value;
    }
}
