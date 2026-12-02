using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Todos.Entities;

[StrongId] public readonly partial record struct TodoId;

/// <summary>
/// Placeholder slice: replace Todos with your first real feature.
/// A todo belongs to an organization, which shows the tenancy pattern every slice should follow: implementing
/// <see cref="IOrganizationOwned"/> scopes it to the signed-in user's organizations on every query.
/// </summary>
public sealed record Todo : IAuditableEntity<TodoId>, IVersioned, IOrganizationOwned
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

    /// <summary>Counts saves; the concurrency token, and the resource's ETag. Set by the database context.</summary>
    public long Version { get; init; }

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

    /// <summary>
    /// Marks the todo completed. Completing it again is refused rather than moving <see cref="CompletedOn"/>
    /// forward, so the completion time stays the first one and a client that sends it twice is told so.
    /// </summary>
    public Outcome<Todo, TodoErrors.AlreadyCompleted> Complete(DateTime completedOn)
    {
        if (CompletedOn is { } completedAt)
            return new TodoErrors.AlreadyCompleted(Id, completedAt);

        IsCompleted = true;
        CompletedOn = completedOn;

        return this;
    }
}
