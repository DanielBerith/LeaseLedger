using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Portfolio;

/// <summary>A building or site that contains rentable units.</summary>
public sealed class Property : Entity
{
    public const int MaxNameLength = 200;
    public const int MaxAddressLineLength = 200;
    public const int MaxCityLength = 100;
    public const int MaxRegionLength = 100;
    public const int MaxPostalCodeLength = 20;

    private Property()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string AddressLine1 { get; private set; } = string.Empty;

    public string? AddressLine2 { get; private set; }

    public string City { get; private set; } = string.Empty;

    public string? Region { get; private set; }

    public string PostalCode { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Property Create(
        string name,
        string addressLine1,
        string? addressLine2,
        string city,
        string? region,
        string postalCode,
        DateTimeOffset now)
    {
        var property = new Property { Id = Guid.NewGuid(), CreatedAt = now };
        property.Update(name, addressLine1, addressLine2, city, region, postalCode, now);
        return property;
    }

    public void Update(
        string name,
        string addressLine1,
        string? addressLine2,
        string city,
        string? region,
        string postalCode,
        DateTimeOffset now)
    {
        Name = Guard.Required(name, "Property.Name", "Name", MaxNameLength);
        AddressLine1 = Guard.Required(addressLine1, "Property.AddressLine1", "Address line 1", MaxAddressLineLength);
        AddressLine2 = Guard.Optional(addressLine2, "Property.AddressLine2", "Address line 2", MaxAddressLineLength);
        City = Guard.Required(city, "Property.City", "City", MaxCityLength);
        Region = Guard.Optional(region, "Property.Region", "Region", MaxRegionLength);
        PostalCode = Guard.Required(postalCode, "Property.PostalCode", "Postal code", MaxPostalCodeLength);
        UpdatedAt = now;
    }
}
