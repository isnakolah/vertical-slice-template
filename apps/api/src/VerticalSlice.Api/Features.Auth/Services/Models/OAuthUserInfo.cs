namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>The profile a provider shares about the signed-in person. Only the ID is always present.</summary>
public sealed record OAuthUserInfo(
    string ProviderUserId,
    string? Email = null,
    string? Name = null,
    string? FirstName = null,
    string? LastName = null,
    string? PictureUrl = null,
    string? Locale = null,
    bool? EmailVerified = null);
