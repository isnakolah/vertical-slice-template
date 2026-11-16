using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement;

public sealed record UserCreatedEvent(in ApplicationUser User) 
    : INotification;