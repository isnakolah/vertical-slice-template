using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Todos.Entities;

[StrongId] public readonly partial record struct TodoID;

/// <summary>
/// Placeholder slice: replace Todos with your first real feature.
/// A todo belongs to an organization, which shows the tenancy pattern every slice should follow.
/// </summary>
public sealed record Todo : IAuditableEntity<TodoID>
{
    private Todo()
    {
    }

    #region AuditTrail

    public TodoID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public OrganizationID OrganizationID { get; private set; }
    public string Title { get; private set; } = "";
    public string? Notes { get; private set; }
    public bool IsCompleted { get; private set; }
    public DateTime? CompletedOn { get; private set; }

    public static Todo Create(OrganizationID organizationId, string title, string? notes)
    {
        return new Todo
        {
            OrganizationID = organizationId,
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
        IsCompleted = true;
        CompletedOn = completedOn;
    }
}
