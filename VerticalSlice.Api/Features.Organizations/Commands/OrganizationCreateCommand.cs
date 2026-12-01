using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Queries;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Organizations.ViewModels;
namespace VerticalSlice.Api.Features.Organizations.Commands;

[Authorize]
[CreateCommand(
    route: Routes.Organizations.Create,
    summary: "Create a new organization",
    description: "An optional brief summary describing the organization’s purpose or activities; trimmed and set to null if blank."
)]
public sealed record OrganizationCreateCommand(
        [FromBody] OrganizationCreateRequestDTO NewOrganizationRequestDTO
    ) : IHttpRequest;

public sealed class OrganizationCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : IHttpRequestHandler<OrganizationCreateCommand>
{
    public async Task<IResult> HandleAsync(OrganizationCreateCommand request, CancellationToken cancellationToken)
    {
        var newOrganizationRequest = request.NewOrganizationRequestDTO;
        var slug = newOrganizationRequest.Slug.Trim().ToLower();
        var contactEmail = newOrganizationRequest.ContactEmail?.Trim().ToLower();
        var contactPhone = newOrganizationRequest.ContactPhone?.Trim();

        // One query for all three, and a 409 naming each one taken. Slugs and contact details are unique across
        // every organization, not just yours, so this one query reads across tenants.
        var taken = await dbContext
            .GetQueryable<Organization>()
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(existing => existing.Slug == slug
                               || (contactEmail != null && existing.ContactEmail == contactEmail)
                               || (contactPhone != null && existing.ContactPhone == contactPhone))
            .Select(existing => new
            {
                Slug = existing.Slug == slug,
                ContactEmail = contactEmail != null && existing.ContactEmail == contactEmail,
                ContactPhone = contactPhone != null && existing.ContactPhone == contactPhone,
            })
            .ToListAsync(cancellationToken);

        var clashes = new Rules();
        if (taken.Any(existing => existing.Slug)) 
            clashes.Add(nameof(OrganizationCreateRequestDTO.Slug), "Slug is already in use.");
        if (taken.Any(existing => existing.ContactEmail))
            clashes.Add(nameof(OrganizationCreateRequestDTO.ContactEmail), "Contact email is already in use.");
        if (taken.Any(existing => existing.ContactPhone))
            clashes.Add(nameof(OrganizationCreateRequestDTO.ContactPhone), "Contact phone is already in use.");
        if (!clashes.IsValid) 
            return ApiResult.Conflict<object>(clashes.Errors);

        var newOrganization = Organization.Create(
            name: request.NewOrganizationRequestDTO.Name,
            slug: request.NewOrganizationRequestDTO.Slug,
            description: request.NewOrganizationRequestDTO.Description,
            status: request.NewOrganizationRequestDTO.Status,
            websiteUrl: request.NewOrganizationRequestDTO.WebsiteUrl,
            contactEmail: request.NewOrganizationRequestDTO.ContactEmail,
            contactPhone: request.NewOrganizationRequestDTO.ContactPhone
        );

        foreach (var address in request.NewOrganizationRequestDTO.Addresses)
        {
            newOrganization.AddAddress(
                Address.Create(
                    type: address.Type,
                    city: address.City,
                    state: address.State,
                    postalCode: address.PostalCode,
                    country: address.Country,
                    isPrimary: address.IsPrimary,
                    street: address.Street
                )
            );
        }

        var creator = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.Id == currentUser.UserId, cancellationToken);

        // Without this, nobody could see the organization they had just created.
        newOrganization.AddAdminUser(
            user: creator,
            organizationEmail: creator.Email,
            organizationPhone: creator.PhoneNumber);

        dbContext.Add(newOrganization);

        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.CreatedAtRoute(
            routeName: nameof(GetOrganizationByIdQuery),
            routeValues: new { id = newOrganization.Id },
            value: newOrganization.ToOrganizationViewModel()
        );
    }
}
