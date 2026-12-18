namespace VerticalSlice.Api.Features.UserManagement.Entities;

// What a refresh token promises. Checked by property-based tests (EntityPromisesTests); listed in its promise snapshot.
public sealed partial class ApplicationUserRefreshToken : IHasPromises<ApplicationUserRefreshToken>
{
    public static void Promises(Promises<ApplicationUserRefreshToken> promises)
    {
        promises.Once("it is revoked", token => token.RevokedAt is not null)
            .ThenAlways("it stays revoked", token => token.RevokedAt is not null);

        promises.When("a token is revoked", (ApplicationUserRefreshToken token, DateTime time) =>
        {
            token.Revoke(time);

            Promise("a revoked token is revoked", token.RevokedAt is not null);
        });

        promises.When("a token is replaced", (ApplicationUserRefreshToken token) =>
        {
            DateTime? revokedAt = token.RevokedAt;
            token.Replace(Create(token.User, tokenHash: "replacement", token.ExpiresAt));

            Promise("replacing a token leaves whether it's revoked as it was", token.RevokedAt == revokedAt);
        });
    }
}
