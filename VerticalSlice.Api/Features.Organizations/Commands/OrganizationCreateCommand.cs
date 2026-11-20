using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Queries;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Organizations.Commands;

[Authorize]
[CreateCommand(
    route: Routes.Organizations.Create,
    summary: "Create a new organization",
    description: "An optional brief summary describing the organization’s purpose or activities; trimmed and set to null if blank."
)]
public sealed record OrganizationCreateCommand(
        [FromBody] OrganizationCreateRequestDto NewOrganizationRequestDto
    ) : IHttpRequest;

public sealed class OrganizationCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : IHttpRequestHandler<OrganizationCreateCommand>
{
    public async Task<IResult> Handle(OrganizationCreateCommand request, CancellationToken cancellationToken)
    {
        var newOrganization = Organization.Create(
            name: request.NewOrganizationRequestDto.Name,
            slug: request.NewOrganizationRequestDto.Slug,
            description: request.NewOrganizationRequestDto.Description,
            status: request.NewOrganizationRequestDto.Status,
            websiteUrl: request.NewOrganizationRequestDto.WebsiteUrl,
            contactEmail: request.NewOrganizationRequestDto.ContactEmail,
            contactPhone: request.NewOrganizationRequestDto.ContactPhone
        );

        foreach (var address in request.NewOrganizationRequestDto.Addresses)
        {
            newOrganization.AddAddress(
                Address.Create(
                    type: address.Type,
                    city: address.City,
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
            value: mapper.Map<OrganizationGetDto>(newOrganization)
        );
    }
}

public sealed class OrganizationCreateCommandValidator : AbstractValidator<OrganizationCreateCommand>
{
    public OrganizationCreateCommandValidator(IApplicationDbContext dbContext)
    {
        RuleFor(command => command.NewOrganizationRequestDto)
            .SetValidator(new OrganizationCreateRequestDtoValidator(dbContext));
    }
}
