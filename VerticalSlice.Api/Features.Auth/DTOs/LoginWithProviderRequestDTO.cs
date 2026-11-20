namespace VerticalSlice.Api.Features.Auth.DTOs;

public sealed record LoginWithProviderRequestDto : IValidatable
{
    public string Code { get; init; } = string.Empty;
    public string RedirectUri { get; init; } = string.Empty;
    public string? State { get; init; }
    public string? CodeVerifier { get; init; } // For Twitter PKCE
    public string? Scope { get; init; } // For Google
    public string[]? Permissions { get; init; } // For Facebook

    public void Validate(Rules rules)
    {
        rules.For(Code, label: "Authorization code").NotEmpty();
        rules.For(RedirectUri, label: "Redirect URI").NotEmpty().Url();
    }
}
