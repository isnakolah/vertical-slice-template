using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Todos.Entities;

[StrongId] public readonly partial record struct TodoId;

/// <summary>
/// Placeholder slice: replace Todos with your first real feature.
/// A todo belongs to an organization, which shows the tenancy pattern every slice should follow: implementing
/// <see cref="IOrganizationOwned"/> scopes it to the signed-in user's organizations on every query.
/// </summary>
public sealed record Todo : IAuditableEntity<TodoId>, IOrganizationOwned
{
    private Todo()
    {
    }

    #region AuditTrail

    public TodoId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public OrganizationId OrganizationId { get; private set; }
    public string Title { get; private set; } = "";
    public string? Notes { get; private set; }
    public bool IsCompleted { get; private set; }
    public DateTime? CompletedOn { get; private set; }

    public static Todo Create(OrganizationId organizationId, string title, string? notes)
    {
        return new Todo
        {
            OrganizationId = organizationId,
            Title = title.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
    }

    public void Update(string title, string? notes)
    {
        Title = title.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public void Complete(DateTime completedOn)
    {
        // TODO(human): decide what completing an already-completed todo means.
        // As written, a second PUT /complete silently moves CompletedOn forward.
        IsCompleted = true;
        CompletedOn = completedOn;
    }
}
