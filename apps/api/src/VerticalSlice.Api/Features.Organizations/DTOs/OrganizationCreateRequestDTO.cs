using System.Text.RegularExpressions;
using VerticalSlice.Api.Features.Organizations.Enums;

namespace VerticalSlice.Api.Features.Organizations.DTOs;

/// <summary>
/// A new organization. Each address is checked by its own rules. Whether the slug, contact email or contact phone
/// is taken is checked by the handler, as a 409.
/// </summary>
public sealed partial record OrganizationCreateRequestDTO : IValidatable
{
    [Example("Acme")]
    public string Name { get; init; } = string.Empty;

    [Example("acme")]
    public string Slug { get; init; } = string.Empty;

    public string? Description { get; init; }

    public OrganizationStatus Status { get; init; }

    [Example("https://acme.example")]
    public string? WebsiteUrl { get; init; }

    [Example("hello@acme.example")]
    public string? ContactEmail { get; init; }

    [Example("+1 (555) 010-0300")]
    public string? ContactPhone { get; init; }

    [Example("https://www.example.com/logo.png")]
    public string? LogoUrl { get; init; }

    public AddressCreateDTO[] Addresses { get; init; } = [];


    public void Validate(Rules rules)
    {
        rules.For(Name).NotEmpty().MaxLength(100);

        rules.For(Slug).NotEmpty().MaxLength(50)
            .Matches(SlugPattern(), "must be lowercase letters, numbers and single hyphens, and not start or end with a hyphen");

        rules.For(Description).MaxLength(500);

        rules.For(Status).IsInEnum();

        rules.For(WebsiteUrl, label: "Website URL").MaxLength(200).Url();

        rules.For(ContactEmail).Email().MaxLength(100);

        rules.For(ContactPhone).MaxLength(20).Matches(ContactPhonePattern(), "must be a valid phone number");

        rules.For(LogoUrl, label: "Logo URL").MaxLength(200).Url();

        rules.For(Addresses).Must(
            Addresses.Count(address => address is { Primary: true }) == 1,
            "must have exactly one primary address",
            "Exactly one address must be marked as primary.");
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();

    // Digits with the spaces, dashes and brackets people write numbers with: "+1 (555) 010-0000".
    [GeneratedRegex(@"^\+?[0-9\s\-()]+$")]
    private static partial Regex ContactPhonePattern();
}
