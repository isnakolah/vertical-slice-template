using VerticalSlice.Api.Features.FeatureManagement.Events;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Entities;

[StrongId] public readonly partial record struct OrganizationId;

public sealed record Organization : IAuditableEntity<OrganizationId>, IVersioned, IHasDomainEvent
{
    private Organization()
    {
    }

    #region AuditTrail

    public OrganizationId Id { get; init; }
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

    public string Name { get; private set; } = "";
    public string Slug { get; private set; } = "";
    public string? Description { get; private set; }
    public OrganizationStatus Status { get; private set; }
    public string? WebsiteUrl { get; private set; }
    public string? ContactEmail { get; private set; }
    public string? ContactPhone { get; private set; }

    public ICollection<Address> Addresses { get; init; } = new List<Address>();
    public string? LogoUrl { get; init; }

    public ICollection<Role> Roles { get; init; } = new List<Role>();
    public ICollection<OrganizationUser> OrganizationUsers { get; init; } = new List<OrganizationUser>();

    public List<INotification> Events { get; init; } = [];
    
    public static Organization Create(
        string name,
        string slug,
        string? description = null,
        OrganizationStatus status = OrganizationStatus.Active,
        string? websiteUrl = null,
        string? contactEmail = null,
        string? contactPhone = null)
    {
        return new Organization
        {
            Name = !string.IsNullOrWhiteSpace(name)
                ? name.Trim()
                : throw new ArgumentException("Name cannot be null or whitespace.", nameof(name)),
            Slug = !string.IsNullOrWhiteSpace(slug)
                ? slug.Trim().ToLowerInvariant()
                : throw new ArgumentException("Slug cannot be null or whitespace.", nameof(slug)),
            Description = !string.IsNullOrWhiteSpace(description)
                ? description.Trim()
                : null,
            Status = status,
            WebsiteUrl = !string.IsNullOrWhiteSpace(websiteUrl)
                ? websiteUrl.Trim()
                : null,
            ContactEmail = !string.IsNullOrWhiteSpace(contactEmail)
                ? contactEmail.Trim().ToLowerInvariant()
                : null,
            ContactPhone = !string.IsNullOrWhiteSpace(contactPhone)
                ? contactPhone.Trim()
                : null
        };
    }

    public void Update(
        string? name = null,
        string? slug = null,
        string? description = null,
        OrganizationStatus? status = null,
        string? websiteUrl = null,
        string? contactEmail = null,
        string? contactPhone = null)
    {
        Name = !string.IsNullOrWhiteSpace(name)
            ? name.Trim()
            : Name;
        Slug = !string.IsNullOrWhiteSpace(slug)
            ? slug.Trim().ToLowerInvariant()
            : Slug;
        Description = description is not null
            ? !string.IsNullOrWhiteSpace(description) ? description.Trim() : null
            : Description;
        Status = status ?? Status;
        WebsiteUrl = !string.IsNullOrWhiteSpace(websiteUrl)
            ? websiteUrl.Trim()
            : WebsiteUrl;
        ContactEmail = !string.IsNullOrWhiteSpace(contactEmail)
            ? contactEmail.Trim().ToLowerInvariant()
            : ContactEmail;
        ContactPhone = !string.IsNullOrWhiteSpace(contactPhone)
            ? contactPhone.Trim()
            : ContactPhone;
    }

    public void AddAddress(Address address) => Addresses.Add(address);

    public bool RemoveAddress(Address address) => Addresses.Remove(address);
    
    public void Activate() => Status = OrganizationStatus.Active;

    public void Deactivate() => Status = OrganizationStatus.Inactive;

    public void Suspend() => Status = OrganizationStatus.Suspended;
    
    public void AddAdminUser(ApplicationUser user, string organizationEmail, string organizationPhone)
    {
        OrganizationUser orgUser = OrganizationUser.Create(
            user: user,
            organization: this, 
            organizationEmail: organizationEmail.Trim(), 
            organizationPhone: organizationPhone.Trim());

        orgUser.Activate();
        orgUser.IsAdmin = true;

        OrganizationUsers.Add(orgUser);
        
        Events.Add(new SetupOrganizationAdminFeatureOverridesEvent(this, user));
    }

    public bool RemoveUser(OrganizationUser user) => OrganizationUsers.Remove(user);
}