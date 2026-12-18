namespace VerticalSlice.Api.Features.UserManagement.Entities;

// What an emailed token promises. Checked by property-based tests (EntityPromisesTests); listed in its promise snapshot.
public sealed partial class ApplicationUserEmailToken : IHasPromises<ApplicationUserEmailToken>
{
    public static void Promises(Promises<ApplicationUserEmailToken> promises)
    {
        promises.Once("it is used", token => token.UsedAt is not null)
            .ThenAlways("it can never be redeemed again, and when it was used never changes", (now, then) => now.UsedAt == then.UsedAt);

        promises.When("a token is redeemed", (ApplicationUserEmailToken token, DateTime time) =>
        {
            bool redeemable = token.IsRedeemable(time);
            token.Use(time);

            Promise("a used token can't be redeemed, at any time", !token.IsRedeemable(time) && !token.IsRedeemable(DateTime.MinValue));
            Promise("only a token that could be redeemed is used now", !redeemable || token.UsedAt == time);
        });
    }
}
