using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Todos.Entities;

[StrongId] public readonly partial record struct TodoId;

/// <summary>
/// Placeholder slice: replace Todos with your first real feature.
/// A todo belongs to an organization, which shows the tenancy pattern every slice should follow: implementing
/// <see cref="IOrganizationOwned"/> scopes it to the signed-in user's organizations on every query.
/// </summary>
public sealed partial class Todo : IAuditableEntity<TodoId>, IVersioned, IOrganizationOwned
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
    public DateOnly? DueDate { get; private set; }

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
    /// Sets the day the todo is due, or clears it with <see langword="null"/>. Setting the day it already has changes
    /// nothing, so a save afterwards writes nothing.
    /// </summary>
    public void SetDueDate(DateOnly? dueDate) => DueDate = dueDate;

    /// <summary>
    /// Makes an open todo due the day after <paramref name="today"/> if it's overdue, due today or has no due date.
    /// Changes nothing if the todo is completed or already due later than <paramref name="today"/>.
    /// </summary>
    public void Snooze(DateOnly today)
    {
        if (IsCompleted || DueDate > today)
            return;

        DueDate = today.AddDays(1);
    }

    /// <summary>
    /// Marks the todo completed. Completing it again changes nothing, so <see cref="CompletedOn"/> stays the first
    /// completion time and a save afterwards writes nothing: the complete endpoint is safe to retry.
    /// </summary>
    public void Complete(DateTime completedOn)
    {
        if (IsCompleted)
            return;

        IsCompleted = true;
        CompletedOn = completedOn;
    }

    public void Reopen()
    {
        IsCompleted = false;
        CompletedOn = null;
    }
}
