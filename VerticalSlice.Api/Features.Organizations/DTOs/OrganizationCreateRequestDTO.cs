using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Organizations.DTOs;

public sealed record OrganizationCreateRequestDTO
{
    public string Name { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string? Description { get; init; }
    public OrganizationStatus Status { get; init; }
    public string? WebsiteUrl { get; init; }
    public string? ContactEmail { get; init; }
    public string? ContactPhone { get; init; }

    public AddressCreateDTO[] Addresses { get; init; } = [];

    // TODO: Upload logo file and store URL
}

public sealed class OrganizationCreateRequestDTOValidator : AbstractValidator<OrganizationCreateRequestDTO>
{
    public OrganizationCreateRequestDTOValidator(IApplicationDbContext dbContext)
    {
        RuleFor(dto => dto.Name)
            .NotEmpty().WithMessage("Name is required")
            .MaximumLength(100).WithMessage("Name cannot exceed 100 characters");

        RuleFor(dto => dto.Slug)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Slug is required")
            .MaximumLength(50).WithMessage("Slug cannot exceed 50 characters")
            .Matches("^[a-z0-9]+(?:-[a-z0-9]+)*$").WithMessage("Slug must contain only lowercase letters, numbers, and hyphens; cannot start or end with a hyphen or contain spaces.")
            .MustAsync(async (slug, cancellationToken) =>
            {
                return !await dbContext
                    .GetQueryable<Organization>()
                    .AnyAsync(org => org.Slug == slug.Trim().ToLower(), cancellationToken);
            }).WithMessage("Slug already exists");

        RuleFor(dto => dto.Description)
            .MaximumLength(500).WithMessage("Description cannot exceed 500 characters");

        RuleFor(dto => dto.Status)
            .IsInEnum().WithMessage("Invalid organization status");

        RuleFor(dto => dto.WebsiteUrl)
            .MaximumLength(200).WithMessage("Website URL cannot exceed 200 characters")
            .Must(BeAValidUrl!).WithMessage("Website URL is not valid")
            .When(dto => dto.WebsiteUrl is not null);

        RuleFor(dto => dto.ContactEmail)
            .Cascade(CascadeMode.Stop)
            .EmailAddress().WithMessage("Contact email is not valid")
            .MaximumLength(100).WithMessage("Contact email cannot exceed 100 characters")
            .MustAsync(async (email, cancellationToken) =>
            {
                return !await dbContext
                    .GetQueryable<Organization>()
                    .AnyAsync(org => org.ContactEmail == email.Trim().ToLower(), cancellationToken);
            }).WithMessage("Contact email already exists")
            .When(dto => dto.ContactEmail is not null);

        RuleFor(dto => dto.ContactPhone)
            .Cascade(CascadeMode.Stop)
            .MaximumLength(20).WithMessage("Contact phone cannot exceed 20 characters")
            .Matches(@"^\+?[0-9\s\-()]+$").WithMessage("Contact phone must be a valid phone number format")
            .MustAsync(async (phone, cancellationToken) =>
            {
                return !await dbContext
                    .GetQueryable<Organization>()
                    .AnyAsync(organization => organization.ContactPhone == phone.Trim(), cancellationToken);
            }).WithMessage("Contact phone already exists")
            .When(dto => dto.ContactPhone is not null);


        RuleFor(dto => dto.Addresses)
            .ForEach(address => address.SetValidator(new AddressCreateDTOValidator()))
            .Must(addresses =>  addresses.Count(address => address.IsPrimary) == 1).WithMessage("Exactly one address must be marked as primary");
    }

    private bool BeAValidUrl(string url) => Uri.TryCreate(url, UriKind.RelativeOrAbsolute, out _);
}