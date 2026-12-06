namespace VerticalSlice.Api.Features.Auth.DTOs;

public sealed record LoginWithProviderRequestDTO : IValidatable
{
    [Example("4/0AeanS0Zc")]
    public string Code { get; init; } = string.Empty;
    [Example("https://app.example.com/signed-in")]
    public string RedirectUri { get; init; } = string.Empty;
    [Example("f3a1c9")]
    public string? State { get; init; }
    [Example]
    public string? CodeVerifier { get; init; } // For Twitter PKCE
    [Example]
    public string? Scope { get; init; } // For Google
    [Example]
    public string[]? Permissions { get; init; } // For Facebook

    public void Validate(Rules rules)
    {
        rules.For(Code, label: "Authorization code").NotEmpty();
        rules.For(RedirectUri, label: "Redirect URI").NotEmpty().Url();
    }
}
