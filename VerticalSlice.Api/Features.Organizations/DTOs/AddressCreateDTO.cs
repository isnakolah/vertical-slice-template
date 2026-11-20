using System.Text.RegularExpressions;

namespace VerticalSlice.Api.Features.Organizations.DTOs;

public sealed partial record AddressCreateDto : IValidatable
{
    public bool IsPrimary { get; init; }
    public string Type { get; init; } = string.Empty;
    public required string Street { get; init; } = string.Empty;
    public required string City { get; init; } = string.Empty;
    public required string State { get; init; } = string.Empty;
    public required string PostalCode { get; init; } = string.Empty;
    public required string Country { get; init; } = string.Empty;

    public void Validate(Rules rules)
    {
        rules.For(Type, label: "Address type").NotEmpty();
        rules.For(Street).NotEmpty();
        rules.For(City).NotEmpty();
        rules.For(State).NotEmpty();
        rules.For(PostalCode).NotEmpty().Matches(UsPostalCode(), "must be a valid postal code, such as 12345 or 12345-6789");
        rules.For(Country).NotEmpty();
    }

    [GeneratedRegex(@"^\d{5}(-\d{4})?$")]
    private static partial Regex UsPostalCode();
}
