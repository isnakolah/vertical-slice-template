using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Entities;

[StrongId] public readonly partial record struct AddressId;

public sealed record Address : IAuditableEntity<AddressId>
{
    private Address()
    {
    }

    #region AuditTrail

    public AddressId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public string Type { get; private init; } = "";
    public bool IsPrimary { get; private init; }
    public string Street { get; private init; } = "";
    public string City { get; private init; } = "";
    public string State { get; private init; } = "";
    public string PostalCode { get; private init; } = "";
    public string Country { get; private init; } = "";

    public static Address Create(
        string type, 
        string city,
        string state,
        string postalCode,
        string country,
        bool isPrimary = false, 
        string street = "")
    {
        return new Address
        {
            Type = type,
            IsPrimary = isPrimary,
            Street = street,
            City = city,
            State = state,
            PostalCode = postalCode,
            Country = country
        };
    }
    
}
