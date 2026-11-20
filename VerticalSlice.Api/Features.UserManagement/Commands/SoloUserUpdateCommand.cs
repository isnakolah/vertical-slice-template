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
    ) : IHttpRequest<UserGetDto>, IValidatable
{
    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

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
            .FirstOrDefaultAsync(user => user.Id == request.Id, cancellationToken);

        if (user is null)
        {
            return ApiResult.NotFound<UserGetDto>("User not found.");
        }

        // Taken by someone else: the user's own email and phone number are theirs to keep.
        var email = request.UserUpdateRequest.Email.Trim().ToLower();
        var phoneNumber = request.UserUpdateRequest.PhoneNumber.Trim();

        var taken = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(other => other.Id != request.Id && (other.Email.ToLower() == email || other.PhoneNumber == phoneNumber))
            .Select(other => new { Email = other.Email.ToLower() == email, PhoneNumber = other.PhoneNumber == phoneNumber })
            .ToListAsync(cancellationToken);

        var clashes = new Rules();
        if (taken.Any(other => other.Email)) clashes.Add(nameof(UserUpdateRequestDto.Email), "Email is already in use.");
        if (taken.Any(other => other.PhoneNumber)) clashes.Add(nameof(UserUpdateRequestDto.PhoneNumber), "Phone number is already in use.");
        if (!clashes.IsValid) return ApiResult.Conflict<UserGetDto>(clashes.Errors);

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
