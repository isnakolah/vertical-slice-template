using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

using LogoutCurrentUserOutcome = Outcome<
    Ok,
    AuthErrors.NoActiveSession,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

[Authorize]
[PasswordRateLimited]
[CreateCommand(
    route: Routes.Users.Logout,
    summary: "Log out the current user",
    description: "Revokes all of the current user's refresh tokens. Access tokens already issued keep working until they expire."
)]
public sealed record LogoutCurrentUserCommand;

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

        if (activeRefreshTokens.Length == 0)
            return new AuthErrors.NoActiveSession();

        foreach (ApplicationUserRefreshToken refreshToken in activeRefreshTokens)
            refreshToken.Revoke(dateTimeService.UtcNow);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Refresh tokens have no concurrency token, so a change since the read means they were deleted.
                PersistenceErrors.Changed => new AuthErrors.NoActiveSession(),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        logger.LogInformation("User {UserId} logged out successfully at {Time}", currentUserService.UserId, dateTimeService.UtcNow);

        return TypedResults.Ok();
    }
}
