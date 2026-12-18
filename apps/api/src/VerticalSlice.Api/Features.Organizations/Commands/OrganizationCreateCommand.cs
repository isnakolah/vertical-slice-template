using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.Queries;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Organizations.ViewModels;
namespace VerticalSlice.Api.Features.Organizations.Commands;

using OrganizationCreateOutcome = Outcome<
    OrganizationViewModel,
    OrganizationErrors.DetailsTaken,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    CurrentUserErrors.NotFound,
    RequestErrors.Invalid>;

/// <summary>Create an organization</summary>
/// <remarks>
/// Creates an organization with the caller as its admin, and returns it with its URL in Location. A
/// <see cref="OrganizationErrors.DetailsTaken">409</see> names each of the slug, contact email and contact phone that another
/// organization already uses.
/// </remarks>
[Authorize]
[CreateCommand(Routes.Organizations.Collection, location: Routes.Organizations.Item)]
public sealed record OrganizationCreateCommand(
        [FromBody] OrganizationCreateRequestDTO NewOrganizationRequestDTO
    ) : IHasRequestPromises<OrganizationCreateCommand>
{
    public static void Promises(RequestPromises<OrganizationCreateCommand> it) => it
        .IsSentBy(Audience.SignedIn)
        .Creates((request, caller) => Organization.Create(
            name: request.NewOrganizationRequestDTO.Name,
            slug: request.NewOrganizationRequestDTO.Slug,
            description: request.NewOrganizationRequestDTO.Description,
            status: request.NewOrganizationRequestDTO.Status,
            websiteUrl: request.NewOrganizationRequestDTO.WebsiteUrl,
            contactEmail: request.NewOrganizationRequestDTO.ContactEmail,
            contactPhone: request.NewOrganizationRequestDTO.ContactPhone,
            logoUrl: request.NewOrganizationRequestDTO.LogoUrl))
            .AndLeaves<OrganizationUser>(
                which: (membership, organization, request, caller) => membership.OrganizationId == organization.Id && membership.UserId == caller.Id,
                holds: membership => membership.IsAdmin && membership.Status == OrganizationUserStatus.Active);
}

public sealed class OrganizationCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : IRequestHandler<OrganizationCreateCommand, OrganizationCreateOutcome>
{
    public async Task<OrganizationCreateOutcome> HandleAsync(OrganizationCreateCommand request, CancellationToken cancellationToken)
    {
        OrganizationCreateRequestDTO newOrganizationRequest = request.NewOrganizationRequestDTO;
        string slug = newOrganizationRequest.Slug.Trim().ToLower();
        string? contactEmail = newOrganizationRequest.ContactEmail?.Trim().ToLower();
        string? contactPhone = newOrganizationRequest.ContactPhone?.Trim();

        // One query for all three, and a 409 naming each one taken. Slugs and contact details are unique across
        // every organization, not just yours, so this one query reads across tenants.
        var taken = await dbContext
            .GetQueryable<Organization>()
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(existing =>
                existing.Slug == slug
               || (contactEmail != null && existing.ContactEmail == contactEmail)
               || (contactPhone != null && existing.ContactPhone == contactPhone))
            .Select(existing => new
            {
                Slug = existing.Slug == slug,
                ContactEmail = contactEmail != null && existing.ContactEmail == contactEmail,
                ContactPhone = contactPhone != null && existing.ContactPhone == contactPhone,
            })
            .ToListAsync(cancellationToken);

        Rules clashes = new Rules();
        if (taken.Any(existing => existing.Slug)) 
            clashes.Add(nameof(OrganizationCreateRequestDTO.Slug), "Slug is already in use.");
        if (taken.Any(existing => existing.ContactEmail))
            clashes.Add(nameof(OrganizationCreateRequestDTO.ContactEmail), "Contact email is already in use.");
        if (taken.Any(existing => existing.ContactPhone))
            clashes.Add(nameof(OrganizationCreateRequestDTO.ContactPhone), "Contact phone is already in use.");
        if (!clashes.IsValid)
            return new OrganizationErrors.DetailsTaken(clashes.Errors);

        Organization newOrganization = Organization.Create(
            name: request.NewOrganizationRequestDTO.Name,
            slug: request.NewOrganizationRequestDTO.Slug,
            description: request.NewOrganizationRequestDTO.Description,
            status: request.NewOrganizationRequestDTO.Status,
            websiteUrl: request.NewOrganizationRequestDTO.WebsiteUrl,
            contactEmail: request.NewOrganizationRequestDTO.ContactEmail,
            contactPhone: request.NewOrganizationRequestDTO.ContactPhone,
            logoUrl: request.NewOrganizationRequestDTO.LogoUrl
        );

        foreach (AddressCreateDTO address in request.NewOrganizationRequestDTO.Addresses)
        {
            newOrganization.AddAddress(
                Address.Create(
                    type: address.Type,
                    city: address.City,
                    state: address.State,
                    postalCode: address.PostalCode,
                    country: address.Country,
                    isPrimary: address.Primary,
                    street: address.Street
                )
            );
        }

        (ApplicationUser creator, CurrentUserErrors.NotFound? creatorError) = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrErrorAsync(
                predicate: user => user.Id == currentUser.UserId,
                onMissing: () => new CurrentUserErrors.NotFound(currentUser.UserId.ToString()),
                cancellationToken: cancellationToken);

        if (creatorError is CurrentUserErrors.NotFound)
            return creatorError;

        // Without this, nobody could see the organization they had just created.
        newOrganization.AddAdminUser(
            user: creator,
            organizationEmail: creator.Email,
            organizationPhone: creator.PhoneNumber);

        dbContext.Add(newOrganization);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                // Another request took a slug or contact detail between the check above and this insert: the same 409.
                .Replace((PersistenceErrors.Duplicate duplicate) => new OrganizationErrors.DetailsTaken(duplicate.FieldErrors))
                .PassOn<OrganizationCreateOutcome>();

        return newOrganization.ToOrganizationViewModel();
    }
}
