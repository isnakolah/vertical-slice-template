namespace VerticalSlice.Api.Features.Auth.DTOs;

public sealed record LoginWithProviderRequestDTO
{
    public string Code { get; init; } = string.Empty;
    public string RedirectUri { get; init; } = string.Empty;
    public string? State { get; init; }
    public string? CodeVerifier { get; init; } // For Twitter PKCE
    public string? Scope { get; init; } // For Google
    public string[]? Permissions { get; init; } // For Facebook
}

public sealed class LoginWithProviderRequestDTOValidator : AbstractValidator<LoginWithProviderRequestDTO>
{
    public LoginWithProviderRequestDTOValidator()
    {
        RuleFor(dto => dto.Code)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Authorization code is required");

        RuleFor(dto => dto.RedirectUri)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Redirect URI is required")
            .Must(BeValidUri).WithMessage("Redirect URI must be a valid absolute URI");
    }

    private static bool BeValidUri(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return false;

        return Uri.TryCreate(uri, UriKind.Absolute, out var result) &&
               result.Scheme is "http" or "https";
    }
}
