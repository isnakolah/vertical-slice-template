// What a call to an OAuth provider can return, named once so callers can state the type:
// `(OAuthTokens tokens, OAuthProviderErrors? error) = await provider.ExchangeCodeAsync(...)`.
global using OAuthProviderErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.Features.Auth.AuthErrors.ProviderRejected,
    VerticalSlice.Api.Features.Auth.AuthErrors.ProviderUnavailable>;

using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth;

/// <summary>
/// Every expected failure of an Auth operation, one sealed record each. An operation lists the ones it can return
/// in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status (see VerticalSlice.Kernel/Errors).
/// </summary>
public static class AuthErrors
{
    private const string Prefix = "auth.";

    /// <summary>
    /// The email has no account, or the password is wrong. One error for both, with one code and one message, so a
    /// response never says whether an account exists for an email.
    /// </summary>
    public sealed record InvalidCredentials()
        : UnauthorizedError(Prefix + "invalid_credentials", "Invalid email or password")
    {
        public override string Detail => "No account matches this email and password. Check both and try again.";
    }

    /// <summary>
    /// The account is deactivated, deleted, or waiting for an admin of its organization to activate it. Only reachable
    /// once the password or the provider has proven the caller owns it, so naming the state tells a stranger nothing.
    /// </summary>
    public sealed record AccountInactive()
        : UnauthorizedError(Prefix + "account_inactive", "Account not active")
    {
        public override string Detail => "This account isn't active. Ask an admin of your organization to activate it.";
    }

    /// <summary>
    /// Too many sign-ins for this email failed in a row, so sign-in with it is locked for <paramref name="RetryAfter"/>,
    /// whatever the password. Counted per email, whether or not an account has it, so it says nothing about which
    /// accounts exist; sent with <c>Retry-After</c>.
    /// </summary>
    public sealed record TooManyAttempts(TimeSpan RetryAfter)
        : TooManyRequestsError(Prefix + "too_many_attempts", "Too many sign-in attempts"), IHasRetryAfter
    {
        public override string Detail => "Too many failed sign-ins for this email. Wait for the number of seconds in Retry-After, or reset your password.";
    }

    /// <summary>
    /// The refresh token isn't one this server issued, or it's expired, revoked or already used, or its user is gone or
    /// inactive. One 401 for all of them, because the client does the same for each: sign in again.
    /// </summary>
    public sealed record RefreshTokenInvalid()
        : UnauthorizedError(Prefix + "invalid_refresh_token", "Invalid refresh token")
    {
        public override string Detail => "The refresh token is invalid, expired or already used. Sign in again to get a new one.";
    }

    /// <summary>
    /// A refresh token that was already rotated came back, so someone else may hold a copy: the tokens issued from it
    /// have been revoked in the context, not yet saved. Handled where it's found (saved, then answered as
    /// <see cref="RefreshTokenInvalid"/>): never sent to a client.
    /// </summary>
    public sealed record RefreshTokenReused()
        : UnauthorizedError(Prefix + "refresh_token_reused", "Refresh token reused")
    {
        public override string Detail => "This refresh token was already used, so its session has been ended. Sign in again.";
    }

    /// <summary>
    /// The email confirmation token isn't one this server sent, or it's expired, already used, replaced by a newer one,
    /// or for another purpose. A 400 on <c>token</c>.
    /// </summary>
    public sealed record EmailTokenInvalid()
        : ValidationError(Prefix + "email_token_invalid", "Invalid email confirmation token", "token")
    {
        public override string Detail => "This confirmation link is invalid, expired or already used. Ask for a new one.";
    }

    /// <summary>
    /// The password reset token isn't one this server sent, or it's expired, already used, replaced by a newer one, or
    /// for another purpose. A 400 on <c>token</c>.
    /// </summary>
    public sealed record ResetTokenInvalid()
        : ValidationError(Prefix + "reset_token_invalid", "Invalid password reset token", "token")
    {
        public override string Detail => "This reset link is invalid, expired or already used. Ask for a new one.";
    }

    /// <summary>
    /// The provider isn't one this server signs in with: it's <see cref="OAuthProvider.Unknown"/>, has no service
    /// registered, or has no client ID and secret configured. The client can pick another provider.
    /// </summary>
    public sealed record ProviderNotSupported(OAuthProvider Provider)
        : ValidationError(Prefix + "provider_not_supported", "Sign-in provider not supported", "provider")
    {
        public override string Detail => $"This server doesn't sign in with {Provider}. Use another provider, or an email and password.";
    }

    /// <summary>
    /// The provider refused the authorization code, access token or refresh token (a 400, 401 or 403 from it), or
    /// can't refresh tokens at all. The provider's answer is logged by status only, never sent.
    /// </summary>
    public sealed record ProviderRejected(OAuthProvider Provider)
        : UnauthorizedError(Prefix + "provider_rejected", "The sign-in provider refused the sign-in")
    {
        public override string Detail => $"{Provider} refused the authorization code or token. Start the sign-in with {Provider} again to get a new code.";
    }

    /// <summary>
    /// The provider couldn't be reached, timed out, failed, or answered in a shape the app can't read. The client can
    /// only try again later; <paramref name="Cause"/> is for logs and traces, and is never written to the response.
    /// </summary>
    public sealed record ProviderUnavailable(OAuthProvider Provider, Exception? Cause)
        : UnavailableError(Prefix + "provider_unavailable", "The sign-in provider isn't available", Cause)
    {
        public override string Detail => $"{Provider} couldn't be reached or didn't answer as expected. Wait for the number of seconds in Retry-After, then start the sign-in again, or sign in another way.";
    }

    /// <summary>
    /// The provider's profile has no email address, or, for a first sign-in that creates the account, no first or
    /// last name. Some providers (Twitter, Instagram) never share an email.
    /// </summary>
    public sealed record ProviderProfileIncomplete(OAuthProvider Provider)
        : ValidationError(Prefix + "provider_profile_incomplete", "The provider's profile is incomplete")
    {
        public override string Detail => $"{Provider} didn't share the email address and name an account needs. Allow it to share them, or register with an email and password.";
    }

    /// <summary>
    /// The access token couldn't be signed, such as a JWT secret too short for HS256. A misconfiguration the client
    /// can't fix; <paramref name="Cause"/> is for logs and traces only.
    /// </summary>
    public sealed record TokenSigningFailed(Exception Cause)
        : UnexpectedError(Prefix + "token_signing_failed", "The access token couldn't be signed", Cause)
    {
        public override string Detail => "Signing in couldn't be completed: check JwtSettings. The cause says why.";
    }

    /// <summary>
    /// The new session (its refresh token, and for a first provider sign-in the account) couldn't be saved. Stands in
    /// for the save's own errors on the sign-in endpoints, which have no other use for them. <paramref name="Cause"/>
    /// is the database's exception when there was one, for logs and traces only.
    /// </summary>
    public sealed record SessionNotSaved(Exception? Cause)
        : UnexpectedError(Prefix + "session_not_saved", "The session couldn't be saved", Cause)
    {
        public override string Detail => "Signing in couldn't be completed because the session wasn't saved. The cause says why.";
    }

    /// <summary>
    /// The user being signed in is an active member of no organization. Handled where it's found (their token carries
    /// no organization, so they can create one): never sent to a client.
    /// </summary>
    public sealed record NoActiveOrganization(ApplicationUserId UserId)
        : NotFoundError(Prefix + "no_active_organization", "No active organization")
    {
        public override string Detail => "You aren't an active member of any organization. Create one, or ask to be added to one.";
    }

    /// <summary>
    /// No account, deleted ones included, has the email a provider vouched for. Handled where it's found (a first
    /// provider sign-in creates the account): never sent to a client.
    /// </summary>
    public sealed record AccountNotFound(string Email)
        : NotFoundError(Prefix + "account_not_found", "Account not found")
    {
        public override string Detail => "No account has this email address.";
    }

    /// <summary>No permission has the ID.</summary>
    public sealed record PermissionNotFound(PermissionId Id)
        : NotFoundError(Prefix + "permission_not_found", "Permission not found")
    {
        public override string Detail => $"No permission with id '{Id}' exists.";
    }

    /// <summary>Another permission has the name, compared case-insensitively; the field is named.</summary>
    public sealed record PermissionNameTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "permission_name_taken", "The permission name is already in use"), IHasFieldErrors
    {
        public override string Detail => FieldErrors.Summary("already in use by another permission", "Change");
    }

    /// <summary>The role a new permission is to be added to doesn't exist. A 400 on <c>roleId</c>, as before.</summary>
    public sealed record RoleNotFound(RoleId Id)
        : ValidationError(Prefix + "role_not_found", "Role not found", "roleId")
    {
        public override string Detail => $"No role with id '{Id}' exists. Send the id of an existing role, or leave roleId out.";
    }

    /// <summary>No role in an organization the caller can see has the ID.</summary>
    public sealed record NoSuchRole(RoleId Id)
        : NotFoundError(Prefix + "no_such_role", "Role not found")
    {
        public override string Detail => $"No role with id '{Id}' exists in an organization you can see.";
    }

    /// <summary>The organization a role is for, named in the request or taken from the caller's token, doesn't exist. A 400 on <c>organizationId</c>.</summary>
    public sealed record OrganizationNotFound(OrganizationId Id)
        : ValidationError(Prefix + "organization_not_found", "Organization not found", "organizationId")
    {
        public override string Detail => $"No organization with id '{Id}' exists. Send the id of one you're a member of.";
    }

    /// <summary>The caller's organization already has a role with the name, compared case-insensitively; the field is named.</summary>
    public sealed record RoleNameTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "role_name_taken", "The role name is already in use"), IHasFieldErrors
    {
        public override string Detail => FieldErrors.Summary("already in use by another role in the organization", "Change");
    }
}
