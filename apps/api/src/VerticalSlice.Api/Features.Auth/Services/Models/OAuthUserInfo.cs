namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>The profile a provider shares about the signed-in person. Only the ID is always present.</summary>
/// <param name="ProviderUserId">The person's ID at the provider.</param>
/// <param name="Email">The email address.</param>
/// <param name="Name">The full name.</param>
/// <param name="FirstName">The first name.</param>
/// <param name="LastName">The last name.</param>
/// <param name="PictureUrl">The URL of the profile picture.</param>
/// <param name="Locale">The language and region, such as <c>en-GB</c>.</param>
/// <param name="EmailVerified">Whether the provider has verified the email, or null if it doesn't say.</param>
public sealed record OAuthUserInfo(
    string ProviderUserId,
    string? Email = null,
    string? Name = null,
    string? FirstName = null,
    string? LastName = null,
    string? PictureUrl = null,
    string? Locale = null,
    bool? EmailVerified = null);
