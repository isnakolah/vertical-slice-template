// What a call to an OAuth provider can return, named once so callers can state the type:
// `(OAuthTokens tokens, OAuthProviderErrors? error) = await provider.ExchangeCodeAsync(...)`.
global using OAuthProviderErrors = VerticalSlice.Api.Errors<
    VerticalSlice.Api.Features.Auth.AuthErrors.ProviderRejected,
    VerticalSlice.Api.Features.Auth.AuthErrors.ProviderUnavailable>;

using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth;

/// <summary>
/// Every expected failure of an Auth operation, one sealed record each. An operation lists the ones it can return
/// in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status (see Common/Errors).
/// </summary>
public static class AuthErrors
{
    private const string Prefix = "auth.";
    private const string ConflictMessage = "The request conflicts with existing data.";
    private const string SignInFailedMessage = "Signing in couldn't be completed. Try again later.";

    /// <summary>
    /// The email has no account, or the password is wrong. One error for both, with one code and one message, so a
    /// response never says whether an account exists for an email.
    /// </summary>
    public sealed record InvalidCredentials()
        : UnauthorizedError(Prefix + "invalid_credentials", "Invalid email or password");

    /// <summary>
    /// The account the provider's profile belongs to is deactivated or deleted. Only reachable after the provider has
    /// proven the caller owns the email, so naming the state reveals nothing to a stranger.
    /// </summary>
    public sealed record AccountInactive()
        : UnauthorizedError(Prefix + "account_inactive", "Invalid provider or user information");

    /// <summary>
    /// The refresh token isn't one this user was issued, or it's expired, revoked or already rotated: the client must
    /// sign in again. A 400 on the request's <c>refreshToken</c>, as before errors were values.
    /// </summary>
    // TODO(human): keep this a 400 ValidationError on `refreshToken`, or make it a 401 UnauthorizedError.
    public sealed record RefreshTokenInvalid()
        : ValidationError(Prefix + "refresh_token_invalid", "Invalid or expired refresh token.", "refreshToken");

    /// <summary>
    /// The provider isn't one this server signs in with: it's <see cref="OAuthProvider.Unknown"/>, has no service
    /// registered, or has no client ID and secret configured. The client can pick another provider.
    /// </summary>
    public sealed record ProviderNotSupported(OAuthProvider Provider)
        : ValidationError(Prefix + "provider_not_supported", "Invalid OAuth provider.", "provider");

    /// <summary>
    /// The provider refused the authorization code, access token or refresh token (a 400, 401 or 403 from it), or
    /// can't refresh tokens at all. The provider's answer is logged by status only, never sent.
    /// </summary>
    public sealed record ProviderRejected(OAuthProvider Provider)
        : UnauthorizedError(Prefix + "provider_rejected", "Failed to authenticate with the external provider.");

    /// <summary>
    /// The provider couldn't be reached, timed out, failed, or answered in a shape the app can't read. The client can't
    /// fix it; <paramref name="Cause"/> is for logs and traces, and is never written to the response.
    /// </summary>
    public sealed record ProviderUnavailable(OAuthProvider Provider, Exception? Cause)
        : UnexpectedError(Prefix + "provider_unavailable", "The sign-in provider couldn't be reached. Try again later.");

    /// <summary>
    /// The provider's profile has no email address, or, for a first sign-in that creates the account, no first or
    /// last name. Some providers (Twitter, Instagram) never share an email.
    /// </summary>
    public sealed record ProviderProfileIncomplete(OAuthProvider Provider)
        : ValidationError(Prefix + "provider_profile_incomplete", "Provider profile did not return a valid email address.");

    /// <summary>
    /// The access token couldn't be signed, such as a JWT secret too short for HS256. A misconfiguration the client
    /// can't fix; <paramref name="Cause"/> is for logs and traces only.
    /// </summary>
    public sealed record TokenSigningFailed(Exception Cause)
        : UnexpectedError(Prefix + "token_signing_failed", SignInFailedMessage);

    /// <summary>
    /// The new session (its refresh token, and for a first provider sign-in the account) couldn't be saved. Stands in
    /// for the save's own errors on the sign-in endpoints, which have no other use for them. <paramref name="Cause"/>
    /// is the database's exception when there was one, for logs and traces only.
    /// </summary>
    public sealed record SessionNotSaved(Exception? Cause)
        : UnexpectedError(Prefix + "session_not_saved", SignInFailedMessage);

    /// <summary>
    /// The user being signed in is an active member of no organization. Handled where it's found (their token carries
    /// no organization, so they can create one): never sent to a client.
    /// </summary>
    public sealed record NoActiveOrganization(ApplicationUserId UserId)
        : NotFoundError(Prefix + "no_active_organization", "You aren't an active member of any organization.");

    /// <summary>
    /// No account, deleted ones included, has the email a provider vouched for. Handled where it's found (a first
    /// provider sign-in creates the account): never sent to a client.
    /// </summary>
    public sealed record AccountNotFound(string Email)
        : NotFoundError(Prefix + "account_not_found", "Account not found.");

    /// <summary>No permission has the ID.</summary>
    public sealed record PermissionNotFound(PermissionId Id)
        : NotFoundError(Prefix + "permission_not_found", "Permission not found.");

    /// <summary>Another permission has the name, compared case-insensitively; the field is named.</summary>
    public sealed record PermissionNameTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "permission_name_taken", ConflictMessage), IHasFieldErrors;

    /// <summary>The role a new permission is to be added to doesn't exist. A 400 on <c>roleId</c>, as before.</summary>
    public sealed record RoleNotFound(RoleId Id)
        : ValidationError(Prefix + "role_not_found", "Role not found.", "roleId");

    /// <summary>No role in an organization the caller can see has the ID.</summary>
    public sealed record NoSuchRole(RoleId Id)
        : NotFoundError(Prefix + "no_such_role", "Role not found.");

    /// <summary>The organization a role is for, named in the request or taken from the caller's token, doesn't exist. A 400 on <c>organizationId</c>.</summary>
    public sealed record OrganizationNotFound(OrganizationId Id)
        : ValidationError(Prefix + "organization_not_found", "Organization not found.", "organizationId");

    /// <summary>The caller's organization already has a role with the name, compared case-insensitively; the field is named.</summary>
    public sealed record RoleNameTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "role_name_taken", ConflictMessage), IHasFieldErrors;
}
