using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Users.Update,
    summary: "Solo User Update",
    description: "Updates the specified user's profile information"
)]
public sealed record SoloUserUpdateCommand(
        [FromRoute] ApplicationUserId Id,
        [FromBody] UserUpdateRequestDto UserUpdateRequest
    ) : IHttpRequest<UserGetDto>;

public sealed class SoloUserUpdateCommandHandler(
        IApplicationDbContext dbContext,
        IMapper mapper,
        IEventPublisher publisher
    ) : IHttpRequestHandler<SoloUserUpdateCommand, UserGetDto>
{
    public async Task<ApiResponse<UserGetDto>> Handle(SoloUserUpdateCommand request, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(user => user.Id == request.Id)
            .FirstAsync(user => user.Id == request.Id, cancellationToken);
        
        if (PropertiesAreStillTheSame(request, user))
        {
            return ApiResult.Ok(mapper.Map<UserGetDto>(user), "User profile is already up to date");
        }

        user.Update(
            firstName: request.UserUpdateRequest.FirstName.Trim(),
            lastName: request.UserUpdateRequest.LastName.Trim(),
            email: request.UserUpdateRequest.Email.Trim().ToLower(),
            phoneNumber: request.UserUpdateRequest.PhoneNumber.Trim()
        );

        dbContext.Update(user);

        await dbContext.SaveChangesAsync(cancellationToken);

        await publisher.Publish(new InvalidateUserCacheEvent(user.Id), cancellationToken);

        return ApiResult.Ok(mapper.Map<UserGetDto>(user));
    }

    private static bool PropertiesAreStillTheSame(SoloUserUpdateCommand request, ApplicationUser user)
    {
        return 
            string.Equals(user.FirstName.Trim(), request.UserUpdateRequest.FirstName.Trim(), StringComparison.InvariantCultureIgnoreCase)
            && string.Equals(user.LastName.Trim(), request.UserUpdateRequest.LastName.Trim(), StringComparison.InvariantCultureIgnoreCase)
            && string.Equals(user.Email.Trim(), request.UserUpdateRequest.Email.Trim(), StringComparison.InvariantCultureIgnoreCase)
            && string.Equals(user.PhoneNumber.Trim(), request.UserUpdateRequest.PhoneNumber.Trim(), StringComparison.InvariantCultureIgnoreCase);
    }
}

public sealed class SoloUserUpdateCommandValidator : AbstractValidator<SoloUserUpdateCommand>
{
    public SoloUserUpdateCommandValidator(IApplicationDbContext dbContext)
    {
        RuleFor(command => command.Id)
            .NotEmpty().WithMessage("User ID is required")
            .MustAsync(async (id, cancellationToken) =>
                await dbContext
                    .GetQueryable<ApplicationUser>()
                    .AnyAsync(user => user.Id == id, cancellationToken)
            ).WithMessage("User with ID '{PropertyValue}' does not exist");

        RuleFor(command => command.UserUpdateRequest)
            .SetValidator(new UserUpdateRequestDtoValidator());

        RuleFor(command => command.UserUpdateRequest.Email)
            .MustAsync(async (command, email, cancellationToken) =>
                string.IsNullOrWhiteSpace(email)
                || !await dbContext
                    .GetQueryable<ApplicationUser>()
                    .AnyAsync(
                        user => user.Id != command.Id && user.Email == email.Trim().ToLower(),
                        cancellationToken))
            .WithMessage("Email '{PropertyValue}' is already in use");

        RuleFor(command => command.UserUpdateRequest.PhoneNumber)
            .MustAsync(async (command, phoneNumber, cancellationToken) =>
                string.IsNullOrWhiteSpace(phoneNumber)
                || !await dbContext
                    .GetQueryable<ApplicationUser>()
                    .AnyAsync(
                        user => user.Id != command.Id && user.PhoneNumber == phoneNumber.Trim(),
                        cancellationToken))
            .WithMessage("Phone number is already in use");
    }
}
