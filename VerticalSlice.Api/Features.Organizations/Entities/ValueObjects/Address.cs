using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Entities;

[StrongId] public readonly partial record struct AddressID;

public sealed record Address : IAuditableEntity<AddressID>
{
    private Address()
    {
    }

    #region AuditTrail

    public AddressID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public string Type { get; private init; } = "";
    public bool IsPrimary { get; private init; }
    public string Street { get; private init; } = "";
    public string City { get; private init; } = "";
    public string PostalCode { get; private init; } = "";
    public string Country { get; private init; } = "";

    public static Address Create(
        string type, 
        string city,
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
            PostalCode = postalCode,
            Country = country
        };
    }
    
}
