using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Events;

public sealed record UserActivatedEvent(in ApplicationUser User) 
    : INotification;