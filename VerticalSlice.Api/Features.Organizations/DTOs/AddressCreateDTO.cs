namespace VerticalSlice.Api.Features.Organizations.DTOs;

public sealed record AddressCreateDto
{
    public bool IsPrimary { get; init; }
    public string Type { get; init; } = string.Empty;
    public required string Street { get; init; } = string.Empty;
    public required string City { get; init; } = string.Empty;
    public required string State { get; init; } = string.Empty;
    public required string PostalCode { get; init; } = string.Empty;
    public required string Country { get; init; } = string.Empty;
}

public sealed class AddressCreateDtoValidator : AbstractValidator<AddressCreateDto>
{
    public AddressCreateDtoValidator()
    {
        RuleFor(dto => dto.Type)
            .NotEmpty().WithMessage("Address type is required");

        RuleFor(dto => dto.Street)
            .NotEmpty().WithMessage("Street is required");

        RuleFor(dto => dto.City)
            .NotEmpty().WithMessage("City is required");

        RuleFor(dto => dto.State)
            .NotEmpty().WithMessage("State is required");

        RuleFor(dto => dto.PostalCode)
            .NotEmpty().WithMessage("Postal code is required")
            .Matches(@"^\d{5}(-\d{4})?$").WithMessage("A valid postal code is required");

        RuleFor(dto => dto.Country)
            .NotEmpty().WithMessage("Country is required");
    }
}